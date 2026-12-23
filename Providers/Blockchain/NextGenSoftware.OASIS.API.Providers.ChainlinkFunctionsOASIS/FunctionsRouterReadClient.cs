#nullable enable
using System;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Net.Http;
using System.Net.Http.Json;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using NextGenSoftware.OASIS.API.Core.Objects.NativeData;

namespace NextGenSoftware.OASIS.API.Providers.ChainlinkFunctionsOASIS;

internal sealed class FunctionsRouterReadClient : IDisposable
{
    internal const string Endpoint = "https://ethereum-rpc.publicnode.com/";
    // The reviewed endpoint serves Ethereum from block 15,500,000. Bind its
    // identity with a fixed historical block it can supply and the chain ID.
    private const string CheckpointHeight = "0x1036640";
    private const string CheckpointHash = "0x96cfa0fb5e50b0a3f6cc76f3299cfbf48f17e8b41798d1394474e67ec8a97e9f";
    private readonly HttpClient client = new(NativeConnectionGuard.CreateGuardedHttpHandler())
    {
        MaxResponseContentBufferSize = 256 * 1024,
        Timeout = TimeSpan.FromSeconds(15)
    };

    internal sealed record Observation(string Id, string FinalizedBlockHash, int ConsumerCount);

    private async Task<JsonElement> RpcAsync(string method, object[] parameters, CancellationToken token)
    {
        using var content = JsonContent.Create(new { jsonrpc = "2.0", id = 1, method, @params = parameters });
        using var response = await client.PostAsync(Endpoint, content, token);
        response.EnsureSuccessStatusCode();
        using var document = JsonDocument.Parse(await response.Content.ReadAsStreamAsync(token));
        var root = document.RootElement;
        if (root.GetProperty("jsonrpc").GetString() != "2.0" || root.GetProperty("id").GetInt32() != 1 ||
            root.TryGetProperty("error", out _))
            throw new InvalidDataException("The Functions Router RPC envelope differs from the expected response.");
        return root.GetProperty("result").Clone();
    }

    internal async Task VerifyChainAsync(CancellationToken cancellationToken)
    {
        var chain = await RpcAsync("eth_chainId", Array.Empty<object>(), cancellationToken);
        var checkpoint = await RpcAsync("eth_getBlockByNumber", new object[] { CheckpointHeight, false }, cancellationToken);
        if (chain.GetString() != "0x1" || checkpoint.GetProperty("number").GetString() != CheckpointHeight ||
            checkpoint.GetProperty("hash").GetString() != CheckpointHash)
            throw new InvalidDataException("The Ethereum chain identity differs from the reviewed Functions Router source.");
    }

    internal async Task<Observation?> ReadAsync(ulong id, CancellationToken cancellationToken)
    {
        var head = await RpcAsync("eth_getBlockByNumber", new object[] { "finalized", false }, cancellationToken);
        var hash = head.GetProperty("hash").GetString();
        if (hash is not { Length: 66 } || !hash.StartsWith("0x", StringComparison.Ordinal) ||
            hash[2..].Any(character => !char.IsAsciiHexDigitLower(character)))
            throw new InvalidDataException("The Functions Router read requires a finalized block hash.");
        var data = ChainlinkFunctionsOASIS.GetSubscriptionSelector + id.ToString("x64", CultureInfo.InvariantCulture);
        var result = await RpcAsync("eth_call", new object[] {
            new { to = ChainlinkFunctionsOASIS.MainnetRouter.ToLowerInvariant(), data },
            new { blockHash = hash, requireCanonical = true } }, cancellationToken);
        var encoded = result.GetString();
        if (encoded is not { Length: > 2 and <= 65538 } || !encoded.StartsWith("0x", StringComparison.Ordinal) ||
            (encoded.Length - 2) % 64 != 0 || encoded.AsSpan(2).ContainsAnyExcept("0123456789abcdefABCDEF"))
            throw new InvalidDataException("The Functions Router returned an invalid ABI reply.");
        var subscriptionId = id.ToString(CultureInfo.InvariantCulture);
        var subscription = ChainlinkFunctionsOASIS.Decode(subscriptionId, encoded[2..]);
        if (subscription.Owner == "0x0000000000000000000000000000000000000000") return null;
        return new Observation(subscriptionId, hash, subscription.Consumers.Count);
    }

    public void Dispose() => client.Dispose();
}
