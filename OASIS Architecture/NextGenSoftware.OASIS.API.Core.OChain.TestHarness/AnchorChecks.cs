using System.Globalization;
using System.Numerics;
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
        if (args[0] == "evm" && args.Length == 4)
            chain = new EthereumOASIS_Web3Core(args[1], Required("OCHAIN_TEST_PRIVATE_KEY"), args[3], BigInteger.Parse(args[2], CultureInfo.InvariantCulture));
        else if (args[0] == "solana" && args.Length == 2)
        {
            var secret = JsonSerializer.Deserialize<int[]>(await File.ReadAllTextAsync(Required("OASIS_SOLANA_FRESH_KEYPAIR")))!.Select(value => checked((byte)value)).ToArray();
            chain = new SolanaOASIS(args[1], Encoders.Base58.EncodeData(secret), Encoders.Base58.EncodeData(secret[32..]));
        }
        else return 2;

        var folder = Directory.CreateTempSubdirectory("oasis-ochain-anchor-");
        string Database(string name) => $"Data Source={Path.Combine(folder.FullName, name)};Pooling=False";
        var store = new SQLLiteDBOASIS(Database("main.db")) { IsVersionControlEnabled = true }; // Earlier versions are proved below.
        try
        {
            Console.WriteLine("Connecting to the local " + args[0] + " chain...");
            foreach (var provider in new[] { store, chain })
            {
                var activated = await provider.ActivateProviderAsync();
                if (activated.IsError) { Console.Error.WriteLine(activated.Message); return 1; }
            }
            var name = chain.ProviderType.Value.ToString();
            var anchors = (IOChainAnchorProvider)chain;
            var network = await anchors.ReadAnchorNetworkAsync();
            Check("the node reports a test network", network.Result?.IsTestNetwork == true, network.Message);

            var dna = new OASISDNA { OASIS = new NextGenSoftware.OASIS.API.DNA.OASIS { HyperDriveMode = HyperDriveModes.V2, StorageProviders = new StorageProviderSettings(),
                OChain = new OChainSettings { Enabled = true, CoverAllHolons = true, Anchoring = new OChainAnchoringSettings { Enabled = true, Providers = { name }, LookBackHours = 2 } } } };
            HolonManager Node()
            {
                var providers = new ProviderManager(store, dna) { IsAutoFailOverEnabled = false, IsAutoLoadBalanceEnabled = false, IsAutoReplicationEnabled = false };
                providers.RegisterProvider(store);
                providers.RegisterProvider(chain);
                return new HolonManager(store, dna, providers);
            }
            var (first, second) = (Node(), Node());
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

            // As if run just after the hour ended.
            var later = DateTime.UtcNow.AddHours(1).AddMinutes(6);
            Console.WriteLine("Anchoring the hour on two nodes at once...");
            var runs = await Task.WhenAll(first.AnchorFinishedWindowsAsync(avatar, later), second.AnchorFinishedWindowsAsync(avatar, later));
            // The node that loses the race may leave work to the next run, but never sends the batch again.
            var again = await first.AnchorFinishedWindowsAsync(avatar, later);
            Check("the job ran", runs.All(run => !run.IsError) && !again.IsError && again.Result.Failed == 0, string.Join(" ", runs.Append(again).Select(run => run.Message)));

            OChainStamp.TryRead(child.MetaData, out var stamp);
            var listed = await first.GetOChainAnchorsAsync(stamp.Window);
            var anchor = listed.Result?.FirstOrDefault();
            Check("the hour has its anchor", anchor?.Chains.Single().Status == nameof(OChainAnchorStatus.Anchored), listed.Message + " " + anchor?.Chains.Single().Error);
            if (anchor == null) return 1;
            Check("two nodes sent it once", anchor.Chains.Single().Attempts == 1, anchor.Chains.Single().Attempts + " attempts");
            var onChain = await anchors.ReadAnchorAsync(anchor.Chains.Single().TransactionId);
            Check("the chain holds exactly the root", onChain.Result == "oasis-ochain:1:" + anchor.Root, onChain.Message + " " + onChain.Result);
            var absent = await first.GetOChainAnchorAsync(anchor.Id, checkChains: true);
            Check("the anchor is confirmed by the chain", !absent.IsError, absent.Message);

            foreach (var version in new[] { 0, 1 })
            {
                var proof = await first.GetHolonAnchorProofAsync(child.Id, version);
                Check("version " + version + " is proved up to the chain", !proof.IsError && OChainProofs.Verify(proof.Result.Proof)
                    && onChain.Result == OChainAnchor.TextPrefix + proof.Result.Proof.Root, proof.Message);
            }
            var verified = await first.VerifyOChainAsync(child.Id, includeAnchors: true);
            Check("verification counts the anchored version", verified.Result?.Status == OChainStatus.Verified && verified.Result.AnchoredVersions >= 1 && verified.Result.NotAnchoredVersions == 0,
                verified.Message + " " + verified.Result?.Status + " " + verified.Result?.AnchoredVersions + "/" + verified.Result?.NotAnchoredVersions);

            Console.WriteLine("Anchoring one tree on demand...");
            var now = await first.AnchorHolonAsync(root.Id, avatar);
            Check("a tree is anchored on demand", !now.IsError && now.Result.Chains.Single().Status == nameof(OChainAnchorStatus.Anchored), now.Message);
            if (!now.IsError)
            {
                var proof = await first.GetHolonAnchorProofAsync(child.Id, 0, now.Result.Id, root.Id);
                Check("a child is proved up to that anchor", !proof.IsError && proof.Result.Proof.Root == now.Result.Root, proof.Message);
            }

            Console.WriteLine("Forging a holon with a freshly calculated stamp...");
            using (var forger = new SQLLiteDBOASIS(Database("forger.db"))) await ForgeAsync(forger, child, Database("forger.db"), Database("main.db"), avatar);
            var forged = await first.VerifyOChainAsync(child.Id, includeSubtree: false, includeHistory: false, includeAnchors: true);
            Check("the forged stamp is not in the anchor", forged.Result?.Status == OChainStatus.Suspect, forged.Message + " " + forged.Result?.Status);
        }
        finally
        {
            await chain.DeActivateProviderAsync();
            await store.DeActivateProviderAsync();
            store.Dispose();
            folder.Delete(true);
        }
        Console.WriteLine(_failures == 0 ? "All anchor checks passed." : _failures + " check(s) failed.");
        return _failures == 0 ? 0 : 1;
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
