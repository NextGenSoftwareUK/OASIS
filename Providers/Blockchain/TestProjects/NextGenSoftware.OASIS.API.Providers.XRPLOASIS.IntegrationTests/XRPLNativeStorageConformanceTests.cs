using NextGenSoftware.OASIS.API.Core.Managers.Bridge.Enums;
using NextGenSoftware.OASIS.API.Core.Objects.Wallet.Requests;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Text.Json.Nodes;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using NextGenSoftware.OASIS.Providers.TestSupport;

namespace NextGenSoftware.OASIS.API.Providers.XRPLOASIS.IntegrationTests;

/// <summary>
/// Shared core storage suite against a disposable rippled in standalone mode and an offline Kubo node. The fixture
/// funds a fresh Ed25519 storage account from the standalone genesis account and closes ledgers in the background.
/// </summary>
[TestClass, DoNotParallelize]
public sealed class XRPLNativeStorageConformanceTests
{
    // Well-known standalone-mode genesis account (never valid on any public network).
    private const string GenesisSecret = "snoPBrXtMeMyMHUVTgbuqAfg1SUTb";
    private static string Env(string name) => Environment.GetEnvironmentVariable(name) ?? throw new InvalidOperationException(name + " is required.");

    [DataTestMethod, DataRow(false), DataRow(true)]
    public async Task CoreStorageSuiteAgainstXrplStandalone(bool synchronous)
    {
        var fixture = Environment.GetEnvironmentVariable("OASIS_NATIVE_STORAGE_FIXTURE");
        if (string.IsNullOrWhiteSpace(fixture))
            Assert.Inconclusive("Requires the disposable XRPL standalone CI fixture.");
        Assert.AreEqual("true", Environment.GetEnvironmentVariable("GITHUB_ACTIONS"));
        var directory = Path.GetFullPath(fixture!);
        Assert.AreEqual(Path.GetFullPath(Env("RUNNER_TEMP")), Path.GetDirectoryName(directory));
        StringAssert.StartsWith(Path.GetFileName(directory), "oasis-native.");
        var rpc = Env("OASIS_XRPL_RPC");
        Assert.IsTrue(new Uri(rpc).IsLoopback);

        using var http = new HttpClient { BaseAddress = new Uri(rpc) };
        var privateKey = Convert.ToHexString(RandomNumberGenerator.GetBytes(32));
        var address = XRPLOASIS.AddressForPrivateKey(privateKey);
        var funded = await RpcAsync(http, "submit", new JsonObject
        {
            ["secret"] = GenesisSecret,
            ["tx_json"] = new JsonObject { ["TransactionType"] = "Payment", ["Account"] = "rHb9CJAWyB4rj91VRWn96DkukG4bwdtyTh", ["Destination"] = address, ["Amount"] = "1000000000" }
        });
        Assert.AreEqual("tesSUCCESS", funded.GetProperty("engine_result").GetString(), funded.GetRawText());
        await RpcAsync(http, "ledger_accept", new JsonObject());

        using var closer = new CancellationTokenSource();
        var closing = Task.Run(async () =>
        {
            while (!closer.IsCancellationRequested)
            {
                await RpcAsync(http, "ledger_accept", new JsonObject());
                try { await Task.Delay(400, closer.Token); } catch (OperationCanceledException) { }
            }
        });

        var reportPath = Path.Combine(directory, synchronous ? "sync.json" : "async.json");
        Assert.IsFalse(File.Exists(reportPath) || File.Exists(reportPath + ".next"));
        var provider = new XRPLOASIS(rpc, privateKey, Env("OASIS_XRPL_KUBO"), RandomNumberGenerator.GetBytes(32));
        Assert.AreEqual(address, provider.StorageAddress);
        CoreStorageConformance.Report report;
        try
        {
            report = await CoreStorageConformance.RunAsync(provider, provider.ProviderName, "native", synchronous,
                async checkpoint =>
                {
                    await File.WriteAllTextAsync(reportPath + ".next", JsonSerializer.Serialize(checkpoint));
                    File.Move(reportPath + ".next", reportPath, overwrite: true);
                });
            if (!report.Succeeded)
            {
                var probes = new (string, Func<Task<string>>)[]
                {
                    ("avatar", async () => (await provider.LoadAvatarAsync(report.OwnerId)).Message),
                    ("holon", async () => (await provider.LoadHolonAsync(report.RootId, loadChildren: false)).Message),
                    ("all", async () => (await provider.LoadAllHolonsAsync(loadChildren: false)).Message),
                };
                foreach (var (name, probe) in probes)
                {
                    try { Console.WriteLine($"Diagnose({name}): {await probe()}"); }
                    catch (Exception error) { Console.WriteLine($"Diagnose({name}): {error.GetType().Name} {error.Message}"); }
                }
            }
        }
        finally
        {
            closer.Cancel();
            await closing;
        }

        Assert.IsTrue(report.Succeeded, $"{report.CurrentCase}: {report.FailureType} {report.FailureContract}; {report.Passed.Count} checks passed.");
        Assert.IsTrue(report.FixtureCleanupComplete);
        Assert.AreEqual(CoreStorageConformance.ChecksPerMode, report.Passed.Count);
        // HyperDrive end to end on this provider: replication, load balancing and failover against a SQLite peer.
        // Standalone rippled closes ledgers only on ledger_accept, so keep closing them while HyperDrive writes.
        using var featureCloser = new CancellationTokenSource();
        var featureClosing = Task.Run(async () => { while (!featureCloser.IsCancellationRequested) { await RpcAsync(http, "ledger_accept", new JsonObject()); try { await Task.Delay(400, featureCloser.Token); } catch (OperationCanceledException) { } } });
        NextGenSoftware.OASIS.Providers.TestSupport.HyperDriveFeatureConformance.Report hyperDrive;
        try { hyperDrive = await NextGenSoftware.OASIS.Providers.TestSupport.HyperDriveFeatureConformance.RunAsync(provider, provider.ProviderType.Value, "native"); }
        finally { featureCloser.Cancel(); await featureClosing; }
        if (!hyperDrive.Succeeded && System.Environment.GetEnvironmentVariable("OASIS_HYPERDRIVE_STRICT") == "1") throw new System.InvalidOperationException($"HyperDrive features: {hyperDrive.CurrentCase}: {hyperDrive.FailureType} {hyperDrive.FailureContract}; {hyperDrive.Passed.Count} checks passed.");
    }

    [TestMethod]
    public async Task WalletOperationsAgainstXrplStandalone()
    {
        if (string.IsNullOrWhiteSpace(Environment.GetEnvironmentVariable("OASIS_NATIVE_STORAGE_FIXTURE")))
            Assert.Inconclusive("Requires the disposable XRPL standalone CI fixture.");
        var rpc = Env("OASIS_XRPL_RPC");
        Assert.IsTrue(new Uri(rpc).IsLoopback);
        using var http = new HttpClient { BaseAddress = new Uri(rpc) };
        var storageKey = Convert.ToHexString(RandomNumberGenerator.GetBytes(32));
        var provider = new XRPLOASIS(rpc, storageKey, Env("OASIS_XRPL_KUBO"), RandomNumberGenerator.GetBytes(32));

        var account = await provider.CreateAccountAsync();
        Assert.IsFalse(account.IsError, account.Message);
        // rippled derives the same address from the family seed, and so does restoring it.
        var proposed = await RpcAsync(http, "wallet_propose", new JsonObject { ["seed"] = account.Result.SeedPhrase, ["key_type"] = "ed25519" });
        Assert.AreEqual(account.Result.PublicKey, proposed.GetProperty("account_id").GetString(), proposed.GetRawText());
        var restored = await provider.RestoreAccountAsync(account.Result.SeedPhrase);
        Assert.AreEqual(account.Result.PublicKey, restored.Result.PublicKey);
        var pair = provider.GenerateKeyPair();
        Assert.IsFalse(pair.IsError, pair.Message);
        Assert.AreEqual(pair.Result.WalletAddressLegacy, XRPLOASIS.AddressForPrivateKey(pair.Result.PrivateKey));

        var funded = await RpcAsync(http, "submit", new JsonObject
        {
            ["secret"] = GenesisSecret,
            ["tx_json"] = new JsonObject { ["TransactionType"] = "Payment", ["Account"] = "rHb9CJAWyB4rj91VRWn96DkukG4bwdtyTh", ["Destination"] = provider.StorageAddress, ["Amount"] = "1000000000" }
        });
        Assert.AreEqual("tesSUCCESS", funded.GetProperty("engine_result").GetString(), funded.GetRawText());

        using var closer = new CancellationTokenSource();
        var closing = Task.Run(async () => { while (!closer.IsCancellationRequested) { await RpcAsync(http, "ledger_accept", new JsonObject()); try { await Task.Delay(400, closer.Token); } catch (OperationCanceledException) { } } });
        try
        {
            await Task.Delay(1000);
            var deposit = await provider.DepositAsync(100m, account.Result.PublicKey);
            Assert.IsFalse(deposit.IsError, deposit.Message);
            var balance = await provider.GetBalanceAsync(new GetWeb3WalletBalanceRequest { WalletAddress = account.Result.PublicKey });
            Assert.AreEqual(100d, balance.Result, balance.Message);

            var sent = await provider.SendTokenAsync(new SendWeb3TokenRequest
            {
                FromWalletAddress = account.Result.PublicKey, ToWalletAddress = pair.Result.WalletAddressLegacy,
                Amount = 20m, MemoText = "oasis", OwnerSeedPhrase = account.Result.SeedPhrase
            });
            Assert.IsFalse(sent.IsError, sent.Message);
            Assert.AreEqual(20d, provider.GetBalance(new GetWeb3WalletBalanceRequest { WalletAddress = pair.Result.WalletAddressLegacy }).Result);

            var withdrawn = await provider.WithdrawAsync(5m, account.Result.PublicKey, account.Result.PrivateKey);
            Assert.IsFalse(withdrawn.IsError, withdrawn.Message);
            Assert.AreEqual(BridgeTransactionStatus.Completed, (await provider.GetTransactionStatusAsync(withdrawn.Result.TransactionId)).Result);
            Assert.AreEqual(BridgeTransactionStatus.NotFound, (await provider.GetTransactionStatusAsync(new string('0', 64))).Result);

            var history = await provider.GetTransactionsAsync(new GetWeb3TransactionsRequest { WalletAddress = account.Result.PublicKey });
            Assert.IsFalse(history.IsError, history.Message);
            CollectionAssert.AreEquivalent(new[] { 100d, 20d, 5d }, history.Result.Select(x => x.Amount).ToArray());
            Assert.IsTrue((await provider.SendTokenAsync(new SendWeb3TokenRequest { ToWalletAddress = pair.Result.WalletAddressLegacy, Amount = 1m, OwnerPrivateKey = pair.Result.PrivateKey, FromWalletAddress = account.Result.PublicKey })).IsError);
        }
        finally
        {
            closer.Cancel();
            await closing;
        }
    }

    [TestMethod]
    public async Task TokenMintBurnLockAndUnlockAgainstXrplStandalone()
    {
        if (string.IsNullOrWhiteSpace(Environment.GetEnvironmentVariable("OASIS_NATIVE_STORAGE_FIXTURE")))
            Assert.Inconclusive("Requires the disposable XRPL standalone CI fixture.");
        var rpc = Env("OASIS_XRPL_RPC");
        Assert.IsTrue(new Uri(rpc).IsLoopback);
        using var http = new HttpClient { BaseAddress = new Uri(rpc) };
        var provider = new XRPLOASIS(rpc, Convert.ToHexString(RandomNumberGenerator.GetBytes(32)), Env("OASIS_XRPL_KUBO"), RandomNumberGenerator.GetBytes(32));
        var holder = (await provider.CreateAccountAsync()).Result;
        foreach (var destination in new[] { provider.StorageAddress, holder.PublicKey })
        {
            var funded = await RpcAsync(http, "submit", new JsonObject
            {
                ["secret"] = GenesisSecret,
                ["tx_json"] = new JsonObject { ["TransactionType"] = "Payment", ["Account"] = "rHb9CJAWyB4rj91VRWn96DkukG4bwdtyTh", ["Destination"] = destination, ["Amount"] = "1000000000" }
            });
            Assert.AreEqual("tesSUCCESS", funded.GetProperty("engine_result").GetString(), funded.GetRawText());
            await RpcAsync(http, "ledger_accept", new JsonObject());
        }
        var trusted = await RpcAsync(http, "submit", new JsonObject
        {
            ["seed"] = holder.SeedPhrase, ["key_type"] = "ed25519",
            ["tx_json"] = new JsonObject
            {
                ["TransactionType"] = "TrustSet", ["Account"] = holder.PublicKey,
                ["LimitAmount"] = new JsonObject { ["currency"] = "OAS", ["issuer"] = provider.StorageAddress, ["value"] = "1000000" }
            }
        });
        Assert.AreEqual("tesSUCCESS", trusted.GetProperty("engine_result").GetString(), trusted.GetRawText());

        using var closer = new CancellationTokenSource();
        var closing = Task.Run(async () => { while (!closer.IsCancellationRequested) { await RpcAsync(http, "ledger_accept", new JsonObject()); try { await Task.Delay(400, closer.Token); } catch (OperationCanceledException) { } } });
        try
        {
            await Task.Delay(1000);
            async Task<string> TokenBalanceAsync() => (await RpcAsync(http, "account_lines", new JsonObject { ["account"] = holder.PublicKey, ["ledger_index"] = "validated" }))
                .GetProperty("lines")[0].GetProperty("balance").GetString()!;

            var minted = await provider.MintTokenAsync(new MintWeb3TokenRequest { Symbol = "OAS", Amount = 250.5m, ToWalletAddress = holder.PublicKey });
            Assert.IsFalse(minted.IsError, minted.Message);
            Assert.AreEqual("250.5", await TokenBalanceAsync());
            var burned = await provider.BurnTokenAsync(new BurnWeb3TokenRequest { TokenAddress = "OAS." + provider.StorageAddress, Amount = 50.25m, OwnerPrivateKey = holder.PrivateKey, OwnerPublicKey = null!, OwnerSeedPhrase = null! });
            Assert.IsFalse(burned.IsError, burned.Message);
            Assert.AreEqual("200.25", await TokenBalanceAsync());
            Assert.IsTrue((await provider.BurnTokenAsync(new BurnWeb3TokenRequest { TokenAddress = "OAS." + provider.StorageAddress, Amount = 1000m, OwnerPrivateKey = holder.PrivateKey, OwnerPublicKey = null!, OwnerSeedPhrase = null! })).IsError);

            async Task<double> XrpAsync() => (await provider.GetBalanceAsync(new GetWeb3WalletBalanceRequest { WalletAddress = holder.PublicKey })).Result;
            var before = await XrpAsync();
            var lockId = Guid.NewGuid();
            var locked = await provider.LockTokenAsync(new LockWeb3TokenRequest { LockId = lockId, Amount = 100m, FromWalletPrivateKey = holder.PrivateKey, FromWalletAddress = holder.PublicKey });
            Assert.IsFalse(locked.IsError, locked.Message);
            var held = await XrpAsync();
            Assert.IsTrue(held <= before - 100d && held > before - 101d, $"{before} -> {held}");
            Assert.IsTrue((await provider.LockTokenAsync(new LockWeb3TokenRequest { LockId = lockId, Amount = 1m, FromWalletPrivateKey = holder.PrivateKey })).IsError);

            var unlocked = await provider.UnlockTokenAsync(new UnlockWeb3TokenRequest { LockId = lockId });
            Assert.IsFalse(unlocked.IsError, unlocked.Message);
            Assert.AreEqual(held + 100d, await XrpAsync(), 0.000001d);
            Assert.IsTrue((await provider.UnlockTokenAsync(new UnlockWeb3TokenRequest { LockId = lockId })).IsError);
            Assert.IsTrue((await provider.UnlockTokenAsync(new UnlockWeb3TokenRequest { LockId = Guid.NewGuid() })).IsError);
        }
        finally
        {
            closer.Cancel();
            await closing;
        }
    }

    private static async Task<JsonElement> RpcAsync(HttpClient http, string method, JsonObject parameters)
    {
        var body = new JsonObject { ["method"] = method, ["params"] = new JsonArray(parameters) }.ToJsonString();
        using var response = await http.PostAsync("", new StringContent(body, Encoding.UTF8, "application/json"));
        response.EnsureSuccessStatusCode();
        using var document = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
        return document.RootElement.GetProperty("result").Clone();
    }
}
