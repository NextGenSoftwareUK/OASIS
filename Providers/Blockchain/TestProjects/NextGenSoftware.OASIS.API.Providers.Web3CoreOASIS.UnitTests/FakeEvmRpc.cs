using System.Collections.Concurrent;
using System.Net;
using System.Numerics;
using System.Text;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Hosting.Server;
using Microsoft.AspNetCore.Hosting.Server.Features;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Nethereum.Hex.HexConvertors.Extensions;
using Nethereum.Model;
using Nethereum.RLP;
using Nethereum.Signer;
using Nethereum.Util;
using Newtonsoft.Json.Linq;

namespace NextGenSoftware.OASIS.API.Providers.Web3CoreOASIS.UnitTests;

/// <summary>
/// A loopback JSON-RPC endpoint owned by one test. It answers the calls an EVM provider makes, records every method and
/// every signed raw transaction, and never forwards anything: no node or chain is involved. Tests use it to prove which
/// key signed a transaction (recovered from the raw transaction) or that no transaction was submitted at all.
/// </summary>
internal sealed class FakeEvmRpc : IAsyncDisposable
{
    private readonly WebApplication server;
    private int stopping;

    internal string Url { get; }
    internal BigInteger ChainId { get; }
    internal ConcurrentQueue<string> Methods { get; } = new();
    internal ConcurrentQueue<SubmittedTransaction> Submitted { get; } = new();

    /// <summary>Answers eth_call: (to, data) to a hex result. Null falls back to a zero word.</summary>
    internal Func<string, string, string?>? Call { get; set; }

    /// <summary>Receipt status for every submitted transaction: true is success (0x1), false is a revert (0x0).</summary>
    internal bool ReceiptSucceeds { get; set; } = true;

    // The endpoint binds port 0 on the loopback address and reads back the port the operating system assigned, so no
    // port is chosen before it is bound and two tests can never race for the same one.
    internal FakeEvmRpc(BigInteger chainId)
    {
        ChainId = chainId;
        var builder = WebApplication.CreateSlimBuilder();
        builder.Logging.ClearProviders();
        builder.WebHost.UseKestrel(options => options.Listen(IPAddress.Loopback, 0));
        server = builder.Build();
        server.Run(AnswerAsync);
        server.StartAsync().GetAwaiter().GetResult();
        var bound = server.Services.GetRequiredService<IServer>().Features.Get<IServerAddressesFeature>()!.Addresses.Single();
        var port = new Uri(bound).Port;
        if (port <= 0) throw new InvalidOperationException("The test RPC did not report the port it was given.");
        Url = $"http://127.0.0.1:{port}/";
    }

    internal int Count(string method) => Methods.Count(m => m == method);

    /// <summary>A submitted transaction as recovered from its signed raw bytes. <c>ChainId</c> is the chain id the
    /// signature commits to, or null for a legacy transaction signed without one.</summary>
    internal sealed record SubmittedTransaction(string Raw, string Hash, string Sender, string? To, BigInteger Value, string Data, BigInteger? ChainId);

    private async Task AnswerAsync(HttpContext context)
    {
        // A plain GET is a reachability probe (some providers make one at activation); it is answered and recorded.
        if (!HttpMethods.IsPost(context.Request.Method))
        {
            Methods.Enqueue("HTTP " + context.Request.Method);
            context.Response.StatusCode = 200;
            return;
        }
        using var reader = new StreamReader(context.Request.Body, Encoding.UTF8);
        var token = JToken.Parse(await reader.ReadToEndAsync());
        JToken reply = token is JArray batch ? new JArray(batch.Select(r => Answer((JObject)r))) : Answer((JObject)token);
        var content = Encoding.UTF8.GetBytes(reply.ToString(Newtonsoft.Json.Formatting.None));
        context.Response.StatusCode = 200;
        context.Response.ContentType = "application/json";
        context.Response.ContentLength = content.Length;
        await context.Response.Body.WriteAsync(content);
    }

    private JObject Answer(JObject request)
    {
        var method = (string)request["method"]!;
        var parameters = request["params"] as JArray ?? new JArray();
        Methods.Enqueue(method);
        JToken? result = method switch
        {
            "eth_chainId" => Hex(ChainId),
            "net_version" => ChainId.ToString(),
            "eth_blockNumber" => "0x10",
            "eth_gasPrice" or "eth_maxPriorityFeePerGas" => "0x1",
            "eth_estimateGas" => "0x30d40",
            "eth_getTransactionCount" => "0x0",
            "eth_getBalance" => "0xde0b6b3a7640000",
            "eth_getCode" => "0x6080",
            "eth_feeHistory" => new JObject { ["oldestBlock"] = "0xf", ["baseFeePerGas"] = new JArray("0x1", "0x1"), ["gasUsedRatio"] = new JArray(0.5), ["reward"] = new JArray { new JArray("0x1") } },
            "eth_getBlockByNumber" or "eth_getBlockByHash" => Block(),
            "eth_call" => EthCall((string?)parameters[0]?["to"] ?? "", (string?)parameters[0]?["data"] ?? (string?)parameters[0]?["input"] ?? ""),
            "eth_sendRawTransaction" => Submit((string)parameters[0]!),
            "eth_getTransactionReceipt" => Receipt((string)parameters[0]!),
            "eth_getTransactionByHash" => Transaction((string)parameters[0]!),
            _ => null
        };
        var response = new JObject { ["jsonrpc"] = "2.0", ["id"] = request["id"]?.DeepClone() };
        if (result == null)
            response["error"] = new JObject { ["code"] = -32601, ["message"] = $"The test RPC does not answer {method}." };
        else
            response["result"] = result;
        return response;
    }

    // EthereumOASIS checks at activation that its storage contract is owned by its configured signer and speaks protocol 3.
    private static readonly string StorageOwnerSelector = "0x" + Sha3Keccack.Current.CalculateHash("storageOwner()").Substring(0, 8);
    private static readonly string StorageProtocolVersionSelector = "0x" + Sha3Keccack.Current.CalculateHash("storageProtocolVersion()").Substring(0, 8);

    /// <summary>The address the Ethereum storage contract reports as its owner (the configured signer of the provider under test).</summary>
    internal string? StorageOwner { get; set; }

    private string EthCall(string to, string data)
    {
        var answer = Call?.Invoke(to, data);
        if (answer != null) return answer;
        if (StorageOwner != null && data.StartsWith(StorageOwnerSelector, StringComparison.OrdinalIgnoreCase))
            return "0x" + StorageOwner.Substring(2).ToLowerInvariant().PadLeft(64, '0');
        if (data.StartsWith(StorageProtocolVersionSelector, StringComparison.OrdinalIgnoreCase))
            return "0x" + "3".PadLeft(64, '0');
        return "0x" + new string('0', 64);
    }

    private string Submit(string raw)
    {
        var signed = TransactionFactory.CreateTransaction(raw);
        var hash = Sha3Keccack.Current.CalculateHash(raw.HexToByteArray()).ToHex(true);
        var sender = new TransactionVerificationAndRecoveryImp().GetSenderAddress(raw);
        string? to; BigInteger value; byte[]? data; BigInteger? chainId;
        switch (signed)
        {
            case Transaction1559 eip1559: to = eip1559.ReceiverAddress; value = eip1559.Amount ?? 0; data = eip1559.Data?.HexToByteArray(); chainId = eip1559.ChainId; break;
            case LegacyTransactionChainId legacyChain: to = legacyChain.ReceiveAddress?.ToHex(true); value = legacyChain.Value.ToBigIntegerFromRLPDecoded(); data = legacyChain.Data; chainId = legacyChain.GetChainIdAsBigInteger(); break;
            case LegacyTransaction legacy: to = legacy.ReceiveAddress?.ToHex(true); value = legacy.Value.ToBigIntegerFromRLPDecoded(); data = legacy.Data; chainId = null; break;
            default: throw new InvalidOperationException($"The test RPC cannot decode a {signed.GetType().Name}.");
        }
        Submitted.Enqueue(new SubmittedTransaction(raw, hash, sender, to, value, data == null ? "0x" : data.ToHex(true), chainId));
        return hash;
    }

    private JToken? Receipt(string hash)
    {
        var sent = Submitted.FirstOrDefault(t => string.Equals(t.Hash, hash, StringComparison.OrdinalIgnoreCase));
        if (sent == null) return JValue.CreateNull();
        return new JObject
        {
            ["transactionHash"] = hash, ["transactionIndex"] = "0x0", ["blockHash"] = "0x" + new string('b', 64), ["blockNumber"] = "0x10",
            ["from"] = sent.Sender, ["to"] = sent.To, ["cumulativeGasUsed"] = "0x5208", ["gasUsed"] = "0x5208", ["effectiveGasPrice"] = "0x1",
            ["contractAddress"] = null, ["logs"] = new JArray(), ["logsBloom"] = "0x" + new string('0', 512), ["type"] = "0x2",
            ["status"] = ReceiptSucceeds ? "0x1" : "0x0"
        };
    }

    private JToken Transaction(string hash)
    {
        var sent = Submitted.FirstOrDefault(t => string.Equals(t.Hash, hash, StringComparison.OrdinalIgnoreCase));
        if (sent == null) return JValue.CreateNull();
        return new JObject
        {
            ["hash"] = hash, ["nonce"] = "0x0", ["blockHash"] = "0x" + new string('b', 64), ["blockNumber"] = "0x10", ["transactionIndex"] = "0x0",
            ["from"] = sent.Sender, ["to"] = sent.To, ["value"] = Hex(sent.Value), ["gas"] = "0x30d40", ["gasPrice"] = "0x1", ["input"] = sent.Data
        };
    }

    private static JObject Block() => new()
    {
        ["number"] = "0x10", ["hash"] = "0x" + new string('b', 64), ["parentHash"] = "0x" + new string('a', 64), ["nonce"] = "0x0000000000000000",
        ["sha3Uncles"] = "0x" + new string('0', 64), ["logsBloom"] = "0x" + new string('0', 512), ["transactionsRoot"] = "0x" + new string('0', 64),
        ["stateRoot"] = "0x" + new string('0', 64), ["receiptsRoot"] = "0x" + new string('0', 64), ["miner"] = "0x" + new string('0', 40),
        ["difficulty"] = "0x0", ["totalDifficulty"] = "0x0", ["extraData"] = "0x", ["size"] = "0x0", ["gasLimit"] = "0x1c9c380",
        ["gasUsed"] = "0x0", ["timestamp"] = "0x1", ["baseFeePerGas"] = "0x1", ["transactions"] = new JArray(), ["uncles"] = new JArray()
    };

    private static string Hex(BigInteger value) => "0x" + (value.IsZero ? "0" : value.ToString("x").TrimStart('0'));

    /// <summary>ABI-encodes an address as one 32-byte word (the result of ownerOf).</summary>
    internal static string Word(string address) => "0x" + new string('0', 24) + address[2..].ToLowerInvariant();

    /// <summary>ABI-encodes an unsigned number as one 32-byte word (the result of decimals or balanceOf).</summary>
    internal static string Word(BigInteger value) => "0x" + value.ToString("x").TrimStart('0').PadLeft(64, '0');

    /// <summary>The 4-byte selector of a function signature, for matching eth_call data.</summary>
    internal static string Selector(string signature) => Sha3Keccack.Current.CalculateHash(signature)[..8];

    public async ValueTask DisposeAsync()
    {
        if (Interlocked.Exchange(ref stopping, 1) != 0) return;
        using var stop = new CancellationTokenSource(TimeSpan.FromSeconds(15));
        await server.StopAsync(stop.Token);
        await server.DisposeAsync();
    }
}
