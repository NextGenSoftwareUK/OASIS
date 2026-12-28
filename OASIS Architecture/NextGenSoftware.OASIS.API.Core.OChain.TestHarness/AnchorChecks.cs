using System.Globalization;
using System.Numerics;
using System.Text;
using System.Text.Json;
using Microsoft.Data.Sqlite;
using NextGenSoftware.OASIS.API.Core.Enums;
using NextGenSoftware.OASIS.API.Core.Holons;
using NextGenSoftware.OASIS.API.Core.Holons.OChain;
using NextGenSoftware.OASIS.API.Core.Interfaces;
using NextGenSoftware.OASIS.API.Core.Managers;
using NextGenSoftware.OASIS.API.DNA;
using NextGenSoftware.OASIS.API.Providers.EthereumOASIS;
using NextGenSoftware.OASIS.API.Providers.SOLANAOASIS;
using NextGenSoftware.OASIS.API.Providers.SQLLiteDBOASIS;
using Solnet.Wallet.Utilities;

/// <summary>Anchors real holons in SQLite to a real chain on this machine, and proves them back from it.</summary>
internal static class AnchorChecks
{
    private static int _failures;

    private static void Check(string name, bool passed, string? detail = null)
    {
        if (!passed) _failures++;
        Console.WriteLine($"{(passed ? "PASS" : "FAIL")}  {name}{(passed || detail == null ? "" : ": " + detail)}");
    }

    public static async Task<int> RunAsync(string[] args)
    {
        if (args.Length < 2 || !Uri.TryCreate(args[1], UriKind.Absolute, out var endpoint) || !endpoint.IsLoopback)
        { Console.Error.WriteLine("Usage: anchor evm <loopback uri> <chain id> <contract> | anchor solana <loopback uri>"); return 2; }
        IOASISStorageProvider chain;
        using var relay = args[0] == "evm" ? new RpcRelay(endpoint) : null;
        if (args[0] == "evm" && args.Length == 4)
            chain = new EthereumOASIS_Web3Core(relay!.Endpoint.ToString(), Required("OCHAIN_TEST_PRIVATE_KEY"), args[3], BigInteger.Parse(args[2], CultureInfo.InvariantCulture));
        else if (args[0] == "solana" && args.Length == 2)
        {
            var secret = JsonSerializer.Deserialize<int[]>(await File.ReadAllTextAsync(Required("OASIS_SOLANA_FRESH_KEYPAIR")))!.Select(value => checked((byte)value)).ToArray();
            chain = new SolanaOASIS(args[1], Encoders.Base58.EncodeData(secret), Encoders.Base58.EncodeData(secret[32..]));
        }
        else return 2;

        var folder = Directory.CreateTempSubdirectory("oasis-ochain-anchor-");
        string Database(string name) => $"Data Source={Path.Combine(folder.FullName, name)};Pooling=False";
        var store = new SQLLiteDBOASIS(Database("main.db")) { IsVersionControlEnabled = true }; // Earlier versions are proved below.
        var secondStore = new SQLLiteDBOASIS(Database("main.db")) { IsVersionControlEnabled = true }; // Each node has its own connection to the shared store.
        try
        {
            Console.WriteLine("Connecting to the local " + args[0] + " chain...");
            foreach (var provider in new[] { store, secondStore, chain })
            {
                var activated = await provider.ActivateProviderAsync();
                if (activated.IsError) { Console.Error.WriteLine(activated.Message); return 1; }
            }
            var name = chain.ProviderType.Value.ToString();
            var anchors = (IOChainAnchorProvider)chain;
            var network = await anchors.ReadAnchorNetworkAsync();
            if (args is ["evm", _, "1", _]) return await MainnetLimitsAsync(store, chain, endpoint);
            Check("the node reports a test network", network.Result?.IsTestNetwork == true, network.Message);

            var dna = new OASISDNA { OASIS = new NextGenSoftware.OASIS.API.DNA.OASIS { HyperDriveMode = HyperDriveModes.V2, StorageProviders = new StorageProviderSettings(),
                OChain = new OChainSettings { Enabled = true, CoverAllHolons = true, Anchoring = new OChainAnchoringSettings { Enabled = true, Providers = { name }, LookBackHours = 2 } } } };
            HolonManager Node(SQLLiteDBOASIS own)
            {
                // Without a store here: the constructor would register it process-wide, where only one SQLite store fits.
                var providers = new ProviderManager(null, dna) { IsAutoFailOverEnabled = false, IsAutoLoadBalanceEnabled = false, IsAutoReplicationEnabled = false };
                providers.RegisterProvider(own);
                providers.RegisterProvider(chain);
                return new HolonManager(own, dna, providers);
            }
            var (first, second) = (Node(store), Node(secondStore));
            var evm = args[0] == "evm";
            using var rpc = new HttpClient { BaseAddress = endpoint };
            async Task<string?> RpcAsync(string method, params object[] values)
            {
                using var answer = await rpc.PostAsync("", new StringContent(JsonSerializer.Serialize(new { jsonrpc = "2.0", id = 1, method, @params = values }), Encoding.UTF8, "application/json"));
                using var body = JsonDocument.Parse(await answer.Content.ReadAsStringAsync());
                if (body.RootElement.TryGetProperty("error", out var error)) throw new InvalidOperationException(method + ": " + error);
                return body.RootElement.GetProperty("result").ToString();
            }
            async Task MineAsync() { for (var block = 0; block < 3; block++) await RpcAsync("evm_mine"); }
            var avatar = Guid.NewGuid();
            async Task<IHolon> Save(IHolon holon)
            {
                var saved = await first.SaveHolonAsync(holon, avatar, saveChildren: false);
                if (saved.IsError) Check("save", false, saved.Message);
                return (await first.LoadHolonAsync(holon.Id, loadChildren: false)).Result;
            }
            Console.WriteLine("Saving holons...");
            var root = await Save(new Holon { Id = Guid.NewGuid(), Name = "root", IsActive = true });
            var child = await Save(new Holon { Id = Guid.NewGuid(), Name = "child", ParentHolonId = root.Id, IsActive = true });
            child.Description = "changed";
            child = await Save(child);

            Console.WriteLine("Taking the ids of the coming anchors with ordinary holons...");
            OChainStamp.TryRead(child.MetaData, out var coming);
            foreach (var id in new[] { OChainAnchor.IdFor(coming.Window, 0), OChainAnchor.IdForDemand(DateTime.UtcNow, 0) })
            {
                var squatted = await first.SaveHolonAsync(new Holon { Id = id, Name = "in the way" }, avatar, saveChildren: false);
                Check("an ordinary holon cannot take the id of a coming anchor", squatted.IsError, squatted.Message);
            }

            // As if run just after the hour ended.
            var later = DateTime.UtcNow.AddHours(1).AddMinutes(6);
            Console.WriteLine("Anchoring the hour on two nodes at once...");
            var runs = await Task.WhenAll(first.AnchorFinishedWindowsAsync(avatar, later), second.AnchorFinishedWindowsAsync(avatar, later));
            if (evm)
            {
                OChainStamp.TryRead(child.MetaData, out var sentStamp);
                var sent = (await first.GetOChainAnchorsAsync(sentStamp.Window)).Result?.FirstOrDefault();
                Check("an EVM anchor waits as Sent until its block is final", sent?.Chains.Single().Status == nameof(OChainAnchorStatus.Sent), sent?.Chains.Single().Status);
                var early = await first.VerifyOChainAsync(child.Id, includeAnchors: true);
                Check("an anchor that is not final is not Verified", early.Result?.Status == OChainStatus.Partial, early.Message);
                await MineAsync();
            }
            // The node that loses the race may leave work to the next run, but never sends the batch again.
            var again = await first.AnchorFinishedWindowsAsync(avatar, later);
            // One of the two may report that it lost the race for the shared store; the run after it must finish the work.
            foreach (var run in runs.Append(again)) Console.WriteLine($"      created {run.Result?.Created}, anchored {run.Result?.Anchored}, waiting {run.Result?.Waiting}, failed {run.Result?.Failed} {run.Message}");
            Check("the job ran", runs.All(run => !run.IsError) && !again.IsError && again.Result.Failed == 0, string.Join(" ", runs.Append(again).Select(run => run.Message)));

            OChainStamp.TryRead(child.MetaData, out var stamp);
            var listed = await first.GetOChainAnchorsAsync(stamp.Window);
            var anchor = listed.Result?.FirstOrDefault();
            Check("the hour has its anchor", anchor?.Chains.Single().Status == nameof(OChainAnchorStatus.Anchored), listed.Message + " " + anchor?.Chains.Single().Error);
            if (anchor == null) return 1;
            Check("two nodes sent it once", anchor.Chains.Single().Attempts == 1, anchor.Chains.Single().Attempts + " attempts");
            var onChain = await anchors.ReadAnchorAsync(anchor.Chains.Single().TransactionId);
            Check("the chain holds exactly the root", onChain.Result?.Text == "oasis-ochain:1:" + anchor.Root && onChain.Result.IsFinal, onChain.Message + " " + onChain.Result?.Text);
            var absent = await first.GetOChainAnchorAsync(anchor.Id, checkChains: true);
            Check("the anchor is confirmed by the chain", !absent.IsError, absent.Message);

            foreach (var version in new[] { 0, 1 })
            {
                var proof = await first.GetHolonAnchorProofAsync(child.Id, version);
                Check("version " + version + " is proved up to the chain", !proof.IsError && OChainProofs.Verify(proof.Result.Proof)
                    && onChain.Result?.Text == OChainAnchor.TextPrefix + proof.Result.Proof.Root, proof.Message);
            }
            var verified = await first.VerifyOChainAsync(child.Id, includeAnchors: true);
            Check("verification counts the anchored version", verified.Result?.Status == OChainStatus.Consistent && verified.Result.AnchoredVersions >= 1 && verified.Result.NotAnchoredVersions == 0,
                verified.Message + " " + verified.Result?.Status + " " + verified.Result?.AnchoredVersions + "/" + verified.Result?.NotAnchoredVersions);

            Console.WriteLine("Anchoring one tree on demand...");
            var beforeSend = evm ? await RpcAsync("evm_snapshot") : null;
            var now = await first.AnchorHolonAsync(root.Id, avatar);
            if (evm && !now.IsError)
            {
                Check("an on-demand EVM anchor is Sent first", now.Result.Chains.Single().Status == nameof(OChainAnchorStatus.Sent), now.Message);
                await RpcAsync("evm_revert", beforeSend!); // The chain replaces the block and drops the transaction.
                now = await first.RetryOChainAnchorAsync(now.Result.Id, avatar);
                Check("a transaction the node does not know stays Sent at first", now.Result?.Chains.Single() is { Attempts: 1, Status: nameof(OChainAnchorStatus.Sent) }, now.Message);
                now = await first.RetryOChainAnchorAsync(now.Result!.Id, avatar, DateTime.UtcNow.AddMinutes(11));
                Check("a transaction the chain dropped is sent again", !now.IsError && now.Result.Chains.Single() is { Attempts: 2, TransactionId.Length: > 0 }, now.Message);
                await MineAsync();
                now = await first.RetryOChainAnchorAsync(now.Result.Id, avatar);
                Check("a retry looks a sent transaction up and does not send it again", now.Result?.Chains.Single().Attempts == 2, now.Message);
            }
            Check("a tree is anchored on demand", !now.IsError && now.Result!.Chains.Single().Status == nameof(OChainAnchorStatus.Anchored), now.Message);
            if (!now.IsError)
            {
                var proof = await first.GetHolonAnchorProofAsync(child.Id, 0, now.Result!.Id, root.Id);
                Check("a child is proved up to that anchor", !proof.IsError && proof.Result.Proof.Root == now.Result.Root, proof.Message);
            }

            var limits = dna.OASIS.OChain.Anchoring;
            var usual = limits.MaxTransactionsPerDay;
            limits.MaxTransactionsPerDay = evm ? 3 : 2; // As many as were sent above.
            var refused = await first.AnchorHolonAsync(root.Id, avatar);
            Check("the daily limit refuses another transaction", refused.ErrorCode == OChainException.LimitCode, refused.ErrorCode + " " + refused.Message);
            limits.MaxTransactionsPerDay = usual;

            if (relay != null)
            {
                Console.WriteLine("Failing the node's answer straight after a send...");
                relay.FailFinalityAfterSend(true);
                var sent = await first.AnchorHolonAsync(root.Id, avatar);
                relay.FailFinalityAfterSend(false);
                Check("the node failed once after the send", relay.Failed == 1, relay.Failed + " failed calls");
                Check("a sent transaction keeps its id when the node then fails", sent.Result?.Chains.Single() is { Attempts: 1, Status: nameof(OChainAnchorStatus.Sent), TransactionId.Length: > 0 }, sent.Message);
                await MineAsync();
                if (sent.Result != null) sent = await first.RetryOChainAnchorAsync(sent.Result.Id, avatar);
                Check("it is found again and not paid for twice", sent.Result?.Chains.Single() is { Attempts: 1, Status: nameof(OChainAnchorStatus.Anchored) }, sent.Message);
            }

            Console.WriteLine("Blocking every change to a stored record...");
            await ExecuteAsync(Database("main.db"), "CREATE TRIGGER ochain_block BEFORE UPDATE ON Holon BEGIN SELECT RAISE(ABORT, 'blocked by the harness'); END");
            var blocked = await first.AnchorHolonAsync(root.Id, avatar);
            Check("a record that cannot be saved is an error and nothing is sent", blocked.IsError && blocked.Message.Contains("could not be saved"), blocked.IsError + " " + blocked.Message);
            await ExecuteAsync(Database("main.db"), "DROP TRIGGER ochain_block");

            Console.WriteLine("Forging a holon with a freshly calculated stamp...");
            using (var forger = new SQLLiteDBOASIS(Database("forger.db"))) await ForgeAsync(forger, child, Database("forger.db"), Database("main.db"), avatar);
            var forged = await first.VerifyOChainAsync(child.Id, includeSubtree: false, includeHistory: false, includeAnchors: true);
            Check("the forged stamp is not in the anchor", forged.Result?.Status == OChainStatus.Suspect, forged.Message + " " + forged.Result?.Status);

            Console.WriteLine("Removing the anchor record...");
            Check("the anchor record was removed", await DeleteAsync(Database("main.db"), anchor.Id) == 1);
            var removed = await Node(store).VerifyOChainAsync(root.Id, includeSubtree: false, includeAnchors: true);
            Check("a holon whose anchor record is gone is not Verified", removed.Result?.Status == OChainStatus.Partial && removed.Result.NotAnchoredVersions == 1, removed.Message + " " + removed.Result?.Status);
        }
        finally
        {
            await chain.DeActivateProviderAsync();
            await store.DeActivateProviderAsync();
            store.Dispose();
            await secondStore.DeActivateProviderAsync();
            secondStore.Dispose();
            folder.Delete(true);
        }
        Console.WriteLine(_failures == 0 ? "All anchor checks passed." : _failures + " check(s) failed.");
        return _failures == 0 ? 0 : 1;
    }

    // The local chain says that it is Ethereum mainnet. Every transaction makes one block, so the block number shows whether one was sent.
    private static async Task<int> MainnetLimitsAsync(SQLLiteDBOASIS store, IOASISStorageProvider chain, Uri endpoint)
    {
        using var rpc = new HttpClient { BaseAddress = endpoint };
        async Task<JsonElement> RpcAsync(string method, params object[] values)
        {
            using var answer = await rpc.PostAsync("", new StringContent(JsonSerializer.Serialize(new { jsonrpc = "2.0", id = 1, method, @params = values }), Encoding.UTF8, "application/json"));
            using var body = JsonDocument.Parse(await answer.Content.ReadAsStringAsync());
            return body.RootElement.GetProperty("result").Clone();
        }
        static BigInteger Number(JsonElement value) => BigInteger.Parse("0" + value.GetString()![2..], NumberStyles.HexNumber, CultureInfo.InvariantCulture);
        var limits = new OChainAnchoringSettings { Enabled = true, Providers = { chain.ProviderType.Value.ToString() }, LookBackHours = 2 };
        var dna = new OASISDNA { OASIS = new NextGenSoftware.OASIS.API.DNA.OASIS { HyperDriveMode = HyperDriveModes.V2, StorageProviders = new StorageProviderSettings(),
            OChain = new OChainSettings { Enabled = true, CoverAllHolons = true, Anchoring = limits } } };
        var providers = new ProviderManager(store, dna) { IsAutoFailOverEnabled = false, IsAutoLoadBalanceEnabled = false, IsAutoReplicationEnabled = false };
        providers.RegisterProvider(store);
        providers.RegisterProvider(chain);
        var manager = new HolonManager(store, dna, providers);
        var avatar = Guid.NewGuid();
        var saved = await manager.SaveHolonAsync(new Holon { Id = Guid.NewGuid(), Name = "root", IsActive = true }, avatar, saveChildren: false);
        Check("save", !saved.IsError, saved.Message);
        async Task<OChainAnchorChain?> AnchorAsync(string name, bool sent)
        {
            var before = Number(await RpcAsync("eth_blockNumber"));
            var answer = await manager.AnchorHolonAsync(saved.Result.Id, avatar);
            var made = Number(await RpcAsync("eth_blockNumber")) - before;
            Check(name, made == (sent ? 1 : 0) && answer.Result?.Chains.Single().Sends.Count == (sent ? 1 : 0), made + " sent. " + answer.Message);
            return answer.Result?.Chains.Single();
        }
        await AnchorAsync("nothing is sent to a main network by default", false);
        limits.AllowMainnet = true;
        await AnchorAsync("AllowMainnet alone still sends nothing", false);
        limits.MainnetMaxFeePerTransaction = 0.01m;
        await AnchorAsync("a transaction limit without a daily limit sends nothing", false);
        (limits.MainnetMaxFeePerTransaction, limits.MainnetMaxFeePerDay) = (0.000000001m, 0.01m);
        await AnchorAsync("a transaction that could cost more than its limit is not sent", false);
        limits.MainnetMaxFeePerTransaction = 0.01m;
        var paid = await AnchorAsync("a transaction within both limits is sent", true);
        if (paid?.TransactionId != null)
        {
            var receipt = await RpcAsync("eth_getTransactionReceipt", paid.TransactionId);
            var wei = Number(receipt.GetProperty("gasUsed")) * Number(receipt.GetProperty("effectiveGasPrice"));
            Check("the fee that was paid is recorded", paid.Sends.Single().Fee == (decimal)wei / 1_000_000_000_000_000_000m, paid.Sends.Single().Fee + " recorded, " + wei + " wei paid");
            limits.MainnetMaxFeePerDay = paid.Sends.Single().Fee;
            await AnchorAsync("the daily fee limit refuses the next one", false);
        }
        Console.WriteLine(_failures == 0 ? "All main network limit checks passed." : _failures + " check(s) failed.");
        return _failures == 0 ? 0 : 1;
    }

    private static async Task<int> DeleteAsync(string database, Guid id)
    {
        await using var connection = new SqliteConnection(database);
        await connection.OpenAsync();
        await using var command = connection.CreateCommand();
        command.CommandText = "DELETE FROM Holon WHERE upper(Id)=upper($id)";
        command.Parameters.AddWithValue("$id", id.ToString());
        return await command.ExecuteNonQueryAsync();
    }

    private static async Task ExecuteAsync(string database, string sql)
    {
        await using var connection = new SqliteConnection(database);
        await connection.OpenAsync();
        await using var command = connection.CreateCommand();
        command.CommandText = sql;
        await command.ExecuteNonQueryAsync();
    }

    private static string Required(string name) => Environment.GetEnvironmentVariable(name) is { Length: > 0 } value ? value : throw new InvalidOperationException(name + " is required.");

    // Someone with database access and the OASIS source could save other content elsewhere and copy the valid record over the original.
    private static async Task ForgeAsync(SQLLiteDBOASIS forger, IHolon original, string from, string to, Guid avatar)
    {
        await forger.ActivateProviderAsync();
        var dna = new OASISDNA { OASIS = new NextGenSoftware.OASIS.API.DNA.OASIS { StorageProviders = new StorageProviderSettings(), OChain = new OChainSettings { Enabled = true, CoverAllHolons = true } } };
        var providers = new ProviderManager(forger, dna) { IsAutoFailOverEnabled = false, IsAutoLoadBalanceEnabled = false, IsAutoReplicationEnabled = false };
        var saved = await new HolonManager(forger, dna, providers).SaveHolonAsync(new Holon { Id = original.Id, Name = "forged", ParentHolonId = original.ParentHolonId, IsActive = true }, avatar, saveChildren: false);
        Check("the forger saved a valid record", !saved.IsError, saved.Message);
        await forger.DeActivateProviderAsync();
        await using var connection = new SqliteConnection(to);
        await connection.OpenAsync();
        async Task<int> Run(string sql)
        {
            await using var command = connection.CreateCommand();
            command.CommandText = sql;
            command.Parameters.AddWithValue("$id", original.Id.ToString());
            command.Parameters.AddWithValue("$from", new SqliteConnectionStringBuilder(from).DataSource);
            return await command.ExecuteNonQueryAsync();
        }
        await Run("ATTACH DATABASE $from AS forger");
        await Run("DELETE FROM main.Holon WHERE upper(Id)=upper($id)");
        Check("the record was replaced", await Run("INSERT INTO main.Holon SELECT * FROM forger.Holon WHERE upper(Id)=upper($id)") == 1);
        await Run("DETACH DATABASE forger");
    }
}
