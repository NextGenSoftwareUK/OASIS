using System.Collections.Concurrent;
using System.Net;
using System.Net.Sockets;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using EosSharp.Core.Helpers;
using EosSharp.Core.Providers;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using NextGenSoftware.OASIS.API.Core.Objects.Wallet.Requests;

namespace NextGenSoftware.OASIS.API.Providers.EOSIOOASIS.UnitTests;

/// <summary>
/// P2-02: EOSIO (and Telos, which runs on this implementation) sends and burns sign only with the caller's key,
/// with the caller's account as the actor. The server account and key from the EOSIO DNA block never sign a
/// transfer. The chain is a stub on 127.0.0.1 and every key is a throwaway generated for the test. These tests
/// fail against the pre-fix code, which signed every transfer with the server key as the server account.
/// </summary>
[TestClass]
public sealed class EosioCallerKeySigningTests
{
    private const string ServerAccount = "srvacct";

    private static async Task<string> PublicKeyOf(string privateKey)
        => (await new DefaultSignProvider(privateKey).GetAvailableKeys()).Single();

    [TestMethod]
    public async Task SendNamingTheServerAccountWithoutAKeyIsNeverSignedByTheServer()
    {
        using var chain = new LocalEosioStub();
        var server = CryptoHelper.GenerateKeyPair();
        var provider = new EOSIOOASIS(chain.Url, ServerAccount, chain.ChainId, server.PrivateKey);
        Assert.IsFalse(provider.ActivateProvider().IsError, "the provider must activate against the local stub");

        var result = await provider.SendTokenAsync(new SendWeb3TokenRequest
        {
            FromWalletAddress = ServerAccount, ToWalletAddress = "attacker1", Amount = 1,
            OwnerPrivateKey = null!, OwnerPublicKey = null!, OwnerSeedPhrase = null!
        });

        Assert.IsTrue(result.IsError);
        Assert.AreEqual(0, chain.Pushes, "no transaction may be pushed without the sender's own key");
        CollectionAssert.DoesNotContain(chain.OfferedKeys.ToList(), await PublicKeyOf(server.PrivateKey));
    }

    [TestMethod]
    public async Task SendIsSignedOnlyByTheCallersKeyWithTheCallerAsActor()
    {
        using var chain = new LocalEosioStub();
        var server = CryptoHelper.GenerateKeyPair();
        var caller = CryptoHelper.GenerateKeyPair();
        var provider = new EOSIOOASIS(chain.Url, ServerAccount, chain.ChainId, server.PrivateKey);
        Assert.IsFalse(provider.ActivateProvider().IsError, "the provider must activate against the local stub");

        var result = await provider.SendTokenAsync(new SendWeb3TokenRequest
        {
            FromWalletAddress = "aliceaccount", ToWalletAddress = "bobaccount11", Amount = 1.5m,
            OwnerPrivateKey = caller.PrivateKey, OwnerPublicKey = null!, OwnerSeedPhrase = null!
        });

        Assert.IsFalse(result.IsError, result.Message);
        Assert.AreEqual(LocalEosioStub.TransactionId, result.Result.TransactionResult);
        Assert.AreEqual(1, chain.Pushes);
        CollectionAssert.AreEqual(new[] { await PublicKeyOf(caller.PrivateKey) }, chain.OfferedKeys.ToList());
        CollectionAssert.AreEqual(new[] { "aliceaccount" }, chain.Actors.ToList());
    }

    [TestMethod]
    public async Task BurnIsSignedByTheBurnersOwnKeyAndNeverByTheServer()
    {
        using var chain = new LocalEosioStub();
        var server = CryptoHelper.GenerateKeyPair();
        var burner = CryptoHelper.GenerateKeyPair();
        var provider = new EOSIOOASIS(chain.Url, ServerAccount, chain.ChainId, server.PrivateKey);
        Assert.IsFalse(provider.ActivateProvider().IsError, "the provider must activate against the local stub");

        // Without the burner's account and key (which WalletManager takes from the proven wallet) nothing is signed.
        var unsigned = await provider.BurnTokenAsync(new BurnWeb3TokenRequest
        {
            BurntByAvatarId = Guid.NewGuid(), Amount = 1, TokenAddress = "eosio.token",
            OwnerPrivateKey = null!, OwnerPublicKey = null!, OwnerSeedPhrase = null!
        });
        Assert.IsTrue(unsigned.IsError);
        Assert.AreEqual(0, chain.Pushes);

        var burnt = await provider.BurnTokenAsync(new BurnWeb3TokenRequest
        {
            BurntByAvatarId = Guid.NewGuid(), Amount = 2, TokenAddress = "eosio.token", FromWalletAddress = "aliceaccount",
            OwnerPrivateKey = burner.PrivateKey, OwnerPublicKey = null!, OwnerSeedPhrase = null!
        });

        Assert.IsFalse(burnt.IsError, burnt.Message);
        Assert.AreEqual(1, chain.Pushes);
        CollectionAssert.AreEqual(new[] { await PublicKeyOf(burner.PrivateKey) }, chain.OfferedKeys.ToList());
        CollectionAssert.AreEqual(new[] { "aliceaccount" }, chain.Actors.ToList());
        CollectionAssert.AreEqual(new[] { LocalEosioStub.EosName("eosio.null") }, chain.Recipients.ToList());
    }
}

/// <summary>A minimal EOSIO chain API on 127.0.0.1: enough of get_info, get_block, get_raw_abi (eosio.token
/// transfer), get_required_keys and push_transaction for EosSharp to build, sign and push a transfer. It records
/// the keys the signer offers, the action actors and the pushes.</summary>
internal sealed class LocalEosioStub : IDisposable
{
    public const string TransactionId = "7f1e2d3c4b5a69788796a5b4c3d2e1f00f1e2d3c4b5a69788796a5b4c3d2e1f0";
    private readonly TcpListener _listener = new(IPAddress.Loopback, 0);
    private readonly CancellationTokenSource _stop = new();
    private int _pushes;

    public string Url { get; }
    public string ChainId { get; } = Convert.ToHexString(RandomNumberGenerator.GetBytes(32)).ToLowerInvariant();
    public ConcurrentQueue<string> OfferedKeys { get; } = new();
    public ConcurrentQueue<string> Actors { get; } = new();
    public ConcurrentQueue<ulong> Recipients { get; } = new();
    public ConcurrentQueue<string> UnexpectedPaths { get; } = new();
    public int Pushes => Volatile.Read(ref _pushes);

    public LocalEosioStub()
    {
        _listener.Start();
        Url = $"http://127.0.0.1:{((IPEndPoint)_listener.LocalEndpoint).Port}";
        _ = Task.Run(AcceptAsync);
    }

    private async Task AcceptAsync()
    {
        while (!_stop.IsCancellationRequested)
        {
            TcpClient client;
            try { client = await _listener.AcceptTcpClientAsync(_stop.Token); }
            catch (OperationCanceledException) { return; }
            catch (ObjectDisposedException) { return; }
            _ = Task.Run(() => ServeAsync(client));
        }
    }

    private async Task ServeAsync(TcpClient client)
    {
        using (client)
        {
            NetworkStream stream = client.GetStream();
            var buffer = new List<byte>();
            var chunk = new byte[8192];
            int headerEnd;
            while ((headerEnd = IndexOfHeaderEnd(buffer)) < 0)
            {
                int read = await stream.ReadAsync(chunk);
                if (read == 0) return;
                buffer.AddRange(chunk.AsSpan(0, read).ToArray());
            }
            string head = Encoding.ASCII.GetString(buffer.GetRange(0, headerEnd).ToArray());
            string path = head.Split("\r\n")[0].Split(' ')[1];
            int length = head.Split("\r\n").Where(line => line.StartsWith("Content-Length:", StringComparison.OrdinalIgnoreCase))
                .Select(line => int.Parse(line.Substring(15).Trim())).FirstOrDefault();
            while (buffer.Count < headerEnd + 4 + length)
            {
                int read = await stream.ReadAsync(chunk);
                if (read == 0) break;
                buffer.AddRange(chunk.AsSpan(0, read).ToArray());
            }
            string body = Encoding.UTF8.GetString(buffer.Skip(headerEnd + 4).Take(length).ToArray());
            (int status, string json) = Route(path, body);
            byte[] payload = Encoding.UTF8.GetBytes(json);
            string response = $"HTTP/1.1 {status} {(status == 200 ? "OK" : "Not Found")}\r\nContent-Type: application/json\r\nContent-Length: {payload.Length}\r\nConnection: close\r\n\r\n";
            await stream.WriteAsync(Encoding.ASCII.GetBytes(response));
            await stream.WriteAsync(payload);
        }
    }

    private static int IndexOfHeaderEnd(List<byte> buffer)
    {
        for (int i = 0; i + 3 < buffer.Count; i++)
            if (buffer[i] == '\r' && buffer[i + 1] == '\n' && buffer[i + 2] == '\r' && buffer[i + 3] == '\n')
                return i;
        return -1;
    }

    private (int, string) Route(string path, string body)
    {
        string headId = new string('a', 64);
        switch (path.TrimEnd('/'))
        {
            case "/v1/chain/get_info":
                return (200, JsonSerializer.Serialize(new
                {
                    server_version = "stub", chain_id = ChainId, head_block_num = 100, last_irreversible_block_num = 100,
                    last_irreversible_block_id = headId, head_block_id = headId, head_block_time = "2026-12-09T00:00:00.000",
                    head_block_producer = "stubproducer", virtual_block_cpu_limit = 1, virtual_block_net_limit = 1,
                    block_cpu_limit = 1, block_net_limit = 1, server_version_string = "stub", fork_db_head_block_num = 100,
                    fork_db_head_block_id = headId
                }));
            case "/v1/chain/get_block":
                return (200, JsonSerializer.Serialize(new
                {
                    timestamp = "2026-12-09T00:00:00.000", producer = "stubproducer", confirmed = 0, previous = headId,
                    transaction_mroot = headId, action_mroot = headId, schedule_version = 0, id = headId,
                    block_num = 97, ref_block_prefix = 12345
                }));
            case "/v1/chain/get_raw_abi":
                return (200, JsonSerializer.Serialize(new
                {
                    account_name = "eosio.token", code_hash = headId, abi_hash = headId, abi = Convert.ToBase64String(TokenTransferAbi())
                }));
            case "/v1/chain/get_required_keys":
                using (JsonDocument request = JsonDocument.Parse(body))
                {
                    var keys = request.RootElement.GetProperty("available_keys").EnumerateArray().Select(k => k.GetString()!).ToArray();
                    foreach (string key in keys) OfferedKeys.Enqueue(key);
                    foreach (JsonElement action in request.RootElement.GetProperty("transaction").GetProperty("actions").EnumerateArray())
                    {
                        foreach (JsonElement permission in action.GetProperty("authorization").EnumerateArray())
                            Actors.Enqueue(permission.GetProperty("actor").GetString()!);
                        // EosSharp sends the action data as packed hex: from (8 bytes), to (8 bytes), quantity, memo.
                        if (action.TryGetProperty("data", out JsonElement data) && data.ValueKind == JsonValueKind.String)
                            Recipients.Enqueue(BitConverter.ToUInt64(Convert.FromHexString(data.GetString()!), 8));
                        else if (data.ValueKind == JsonValueKind.Object && data.TryGetProperty("to", out JsonElement to))
                            Recipients.Enqueue(EosName(to.GetString()!));
                    }
                    return (200, JsonSerializer.Serialize(new { required_keys = keys }));
                }
            case "/v1/chain/push_transaction":
                Interlocked.Increment(ref _pushes);
                return (200, JsonSerializer.Serialize(new { transaction_id = TransactionId, processed = new { id = TransactionId } }));
            default:
                UnexpectedPaths.Enqueue(path);
                return (404, JsonSerializer.Serialize(new { code = 404, message = "Not Found", error = new { code = 0, name = "stub", what = path, details = Array.Empty<object>() } }));
        }
    }

    /// <summary>The binary ABI of an eosio.token contract that only has the transfer action.</summary>
    private static byte[] TokenTransferAbi()
    {
        var bytes = new List<byte>();
        void VarUint(uint value) { do { byte b = (byte)(value & 0x7f); value >>= 7; if (value != 0) b |= 0x80; bytes.Add(b); } while (value != 0); }
        void Str(string value) { byte[] s = Encoding.UTF8.GetBytes(value); VarUint((uint)s.Length); bytes.AddRange(s); }
        Str("eosio::abi/1.1");
        VarUint(0);                                                    // types
        VarUint(1); Str("transfer"); Str(""); VarUint(4);              // structs
        Str("from"); Str("name"); Str("to"); Str("name"); Str("quantity"); Str("asset"); Str("memo"); Str("string");
        VarUint(1); bytes.AddRange(BitConverter.GetBytes(EosName("transfer"))); Str("transfer"); Str(""); // actions
        VarUint(0); VarUint(0); VarUint(0); VarUint(0); VarUint(0);   // tables, clauses, errors, extensions, variants
        return bytes.ToArray();
    }

    internal static ulong EosName(string name)
    {
        static ulong Symbol(char c) => c is >= 'a' and <= 'z' ? (ulong)(c - 'a') + 6 : c is >= '1' and <= '5' ? (ulong)(c - '1') + 1 : 0;
        ulong value = 0;
        for (int i = 0; i <= 12; i++)
        {
            ulong c = i < name.Length ? Symbol(name[i]) : 0;
            value |= i < 12 ? (c & 0x1f) << (64 - 5 * (i + 1)) : c & 0x0f;
        }
        return value;
    }

    public void Dispose()
    {
        _stop.Cancel();
        _listener.Stop();
        _stop.Dispose();
    }
}
