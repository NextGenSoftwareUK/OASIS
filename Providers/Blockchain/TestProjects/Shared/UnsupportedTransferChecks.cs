#nullable enable
using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Threading.Tasks;
using NextGenSoftware.OASIS.API.Core.Interfaces;
using NextGenSoftware.OASIS.API.Core.Managers.Bridge.DTOs;
using NextGenSoftware.OASIS.API.Core.Managers.Bridge.Enums;
using NextGenSoftware.OASIS.API.Core.Managers.Bridge.Interfaces;
using NextGenSoftware.OASIS.API.Core.Objects.NFT.Requests;
using NextGenSoftware.OASIS.API.Core.Objects.Wallet.Requests;
using NextGenSoftware.OASIS.Common;

namespace NextGenSoftware.OASIS.API.Providers.TestSupport;

/// <summary>What a caller sees after one transfer call.</summary>
internal sealed record TransferOutcome(string Operation, bool IsError, string? ErrorCode, string? Message, object? Result);

/// <summary>
/// Calls every transfer method of a chain that OASIS cannot sign for, and lists each one that did anything other than refuse:
/// an error with the stable not-supported code, naming the chain, with no transaction and without repeating a key.
/// </summary>
internal static class UnsupportedTransferChecks
{
    internal const string ErrorCode = "PROVIDER_OPERATION_NOT_SUPPORTED";
    internal const string OwnerKey = "test-only-owner-key-0123456789";

    internal static async Task<List<TransferOutcome>> TokenCalls(IOASISBlockchainStorageProvider provider)
    {
        var outcomes = new List<TransferOutcome>();
        foreach (var key in new[] { null, "", OwnerKey })
        {
            var send = new SendWeb3TokenRequest { FromWalletAddress = "sender", ToWalletAddress = "receiver", FromTokenAddress = "token", Amount = 1m, OwnerPrivateKey = key, FromWalletPrivateKey = key };
            var burn = new BurnWeb3TokenRequest { TokenAddress = "token", Amount = 1m, OwnerPrivateKey = key!, OwnerPublicKey = "public", OwnerSeedPhrase = "" };
            var @lock = new LockWeb3TokenRequest { TokenAddress = "token", Amount = 1m, FromWalletAddress = "sender", FromWalletPrivateKey = key, LockId = Guid.NewGuid() };
            outcomes.Add(Read("SendToken", await provider.SendTokenAsync(send)));
            outcomes.Add(Read("BurnToken", await provider.BurnTokenAsync(burn)));
            outcomes.Add(Read("LockToken", await provider.LockTokenAsync(@lock)));
            outcomes.Add(Read("SendToken (sync)", provider.SendToken(send)));
        }

        var mint = new MintWeb3TokenRequest
        {
            TokenAddress = "token", ToWalletAddress = "receiver", Amount = 1m,
            MetaData = new Dictionary<string, string> { ["TokenAddress"] = "token", ["MintToWalletAddress"] = "receiver", ["Amount"] = "1" }
        };
        outcomes.Add(Read("MintToken", await provider.MintTokenAsync(mint)));
        outcomes.Add(Read("UnlockToken", await provider.UnlockTokenAsync(new UnlockWeb3TokenRequest { TokenAddress = "token", LockId = Guid.NewGuid() })));
        return outcomes;
    }

    internal static async Task<List<TransferOutcome>> KeyPairCalls(IOASISBlockchainStorageProvider provider) => new()
    {
        Read("GenerateKeyPair", await provider.GenerateKeyPairAsync()),
        Read("GenerateKeyPair (sync)", provider.GenerateKeyPair())
    };

    internal static async Task<List<TransferOutcome>> BridgeCalls(IOASISBlockchainStorageProvider provider) => new()
    {
        Read("Withdraw", await provider.WithdrawAsync(1m, "sender", OwnerKey)),
        Read("Withdraw without a key", await provider.WithdrawAsync(1m, "sender", "")),
        Read("Deposit", await provider.DepositAsync(1m, "receiver"))
    };

    internal static async Task<List<TransferOutcome>> BridgeCalls(IOASISBridge bridge) => new()
    {
        Read("Bridge withdraw", await bridge.WithdrawAsync(1m, "sender", OwnerKey)),
        Read("Bridge withdraw without a key", await bridge.WithdrawAsync(1m, "sender", "")),
        Read("Bridge deposit", await bridge.DepositAsync(1m, "receiver"))
    };

    internal static async Task<List<TransferOutcome>> NftCalls(IOASISNFTProvider provider)
    {
        var send = new SendWeb3NFTRequest { FromWalletAddress = "sender", ToWalletAddress = "receiver", TokenAddress = "nft", TokenId = "1" };
        var mint = new MintWeb3NFTRequest { Title = "test", SendToAddressAfterMinting = "receiver", MetaData = new Dictionary<string, string> { ["PolicyId"] = "policy" } };
        return new()
        {
            Read("SendNFT", await provider.SendNFTAsync(send)),
            Read("SendNFT (sync)", provider.SendNFT(send)),
            Read("MintNFT", await provider.MintNFTAsync(mint)),
            Read("MintNFT (sync)", provider.MintNFT(mint)),
            Read("BurnNFT", await provider.BurnNFTAsync(new BurnWeb3NFTRequest { NFTTokenAddress = "nft", TokenId = "1", OwnerPrivateKey = OwnerKey, OwnerPublicKey = "public", OwnerSeedPhrase = "" })),
            Read("LockNFT", await provider.LockNFTAsync(new LockWeb3NFTRequest { NFTTokenAddress = "nft", Web3NFTId = Guid.NewGuid() })),
            Read("UnlockNFT", await provider.UnlockNFTAsync(new UnlockWeb3NFTRequest { NFTTokenAddress = "nft", Web3NFTId = Guid.NewGuid() })),
            Read("WithdrawNFT", await provider.WithdrawNFTAsync("nft", Guid.NewGuid().ToString(), "sender", OwnerKey)),
            Read("DepositNFT", await provider.DepositNFTAsync("nft", Guid.NewGuid().ToString(), "receiver", "source-transaction"))
        };
    }

    internal static TransferOutcome Read<T>(string operation, OASISResult<T> result)
        => new(operation, result.IsError, result.ErrorCode, result.Message, result.Result);

    /// <summary>Empty when every call was refused as it should be and nothing was sent to the chain.</summary>
    internal static string Problems(string provider, IEnumerable<TransferOutcome> outcomes, int requests = 0)
    {
        var problems = new List<string>();
        foreach (var outcome in outcomes)
        {
            if (!outcome.IsError) problems.Add($"{outcome.Operation} reported success: {outcome.Message}");
            if (outcome.ErrorCode != ErrorCode) problems.Add($"{outcome.Operation} returned error code '{outcome.ErrorCode}'");
            if (outcome.Message?.Contains(provider, StringComparison.Ordinal) != true) problems.Add($"{outcome.Operation} does not name {provider}");
            if (outcome.Message?.Contains(OwnerKey, StringComparison.Ordinal) == true) problems.Add($"{outcome.Operation} repeats the key");
            if (outcome.Result is BridgeTransactionResponse bridge)
            {
                if (bridge.IsSuccessful || bridge.Status != BridgeTransactionStatus.Canceled || !string.IsNullOrEmpty(bridge.TransactionId))
                    problems.Add($"{outcome.Operation} returned a transaction: {bridge.Status} '{bridge.TransactionId}'");
            }
            else if (outcome.Result is string text ? text.Length > 0 : outcome.Result != null)
                problems.Add($"{outcome.Operation} returned a result");
        }
        if (requests != 0) problems.Add($"{requests} request(s) reached the chain");
        return string.Join(Environment.NewLine, problems.Distinct());
    }
}

/// <summary>A loopback endpoint that records every request and answers with plausible JSON, so a call that only looks refused is caught.</summary>
internal sealed class RecordingEndpoint : IDisposable
{
    private readonly HttpListener _listener = new();
    private readonly Func<string, string, string> _respond;
    private readonly Task _loop;

    internal RecordingEndpoint(Func<string, string, string> respond)
    {
        _respond = respond;
        var probe = new TcpListener(IPAddress.Loopback, 0);
        probe.Start();
        var port = ((IPEndPoint)probe.LocalEndpoint).Port;
        probe.Stop();
        Url = $"http://127.0.0.1:{port}";
        _listener.Prefixes.Add(Url + "/");
        _listener.Start();
        _loop = Task.Run(Serve);
    }

    internal RecordingEndpoint(string response) : this((_, _) => response) { }

    internal string Url { get; }
    internal ConcurrentQueue<(string Path, string Body)> Requests { get; } = new();

    private async Task Serve()
    {
        while (true)
        {
            HttpListenerContext context;
            try { context = await _listener.GetContextAsync(); }
            catch (Exception stopped) when (stopped is HttpListenerException or ObjectDisposedException or InvalidOperationException) { return; }
            using var reader = new StreamReader(context.Request.InputStream, Encoding.UTF8);
            var body = await reader.ReadToEndAsync();
            var path = context.Request.Url!.AbsolutePath;
            Requests.Enqueue((path, body));
            var bytes = Encoding.UTF8.GetBytes(_respond(path, body));
            context.Response.ContentType = "application/json";
            await context.Response.OutputStream.WriteAsync(bytes);
            context.Response.Close();
        }
    }

    public void Dispose()
    {
        _listener.Close();
        _loop.GetAwaiter().GetResult();
    }
}
