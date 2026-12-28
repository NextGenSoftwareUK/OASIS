using System.Diagnostics;
using Microsoft.Data.Sqlite;
using NextGenSoftware.OASIS.API.Core.Enums;
using NextGenSoftware.OASIS.API.Core.Holons;
using NextGenSoftware.OASIS.API.Core.Holons.OChain;
using NextGenSoftware.OASIS.API.Core.Interfaces;
using NextGenSoftware.OASIS.API.Core.Managers;
using NextGenSoftware.OASIS.API.DNA;
using NextGenSoftware.OASIS.API.Providers.MongoDBOASIS;
using NextGenSoftware.OASIS.API.Providers.SQLLiteDBOASIS;

// OCHAIN end to end on a real provider, with the cost of a holon save measured with OCHAIN off and on.
//   dotnet run                 SQLite in a temporary folder
//   dotnet run -- mongo URI    an owned local MongoDB (loopback only); the test database is dropped afterwards
//   dotnet run -- anchor evm URI CHAINID CONTRACT    a local EVM chain; key in OCHAIN_TEST_PRIVATE_KEY
//   dotnet run -- anchor solana URI                  a local validator; key file in OASIS_SOLANA_FRESH_KEYPAIR
// Exits 1 when any check fails.
if (args.Length > 0 && args[0] == "anchor") return await AnchorChecks.RunAsync(args[1..]);
var useMongo = args.Length == 2 && args[0] == "mongo";
if (args.Length != 0 && !useMongo) { Console.Error.WriteLine("Usage: [mongo <loopback uri>]"); return 2; }
if (useMongo && !args[1].StartsWith("mongodb://127.0.0.1:", StringComparison.Ordinal))
{ Console.Error.WriteLine("Only an owned MongoDB on 127.0.0.1 is accepted."); return 2; }

var failures = 0;
void Check(string name, bool passed, string? detail = null)
{
    if (!passed) failures++;
    Console.WriteLine($"{(passed ? "PASS" : "FAIL")}  {name}{(passed || detail == null ? "" : ": " + detail)}");
}

var directory = Directory.CreateTempSubdirectory("oasis-ochain-harness-");
var connection = $"Data Source={Path.Combine(directory.FullName, "ochain.db")};Pooling=False";
var database = "ochain_harness_" + Guid.NewGuid().ToString("N");
IOASISStorageProvider provider = useMongo ? new MongoDBOASIS(args[1], database) : new SQLLiteDBOASIS(connection);
var avatar = Guid.NewGuid();

HolonManager Manager(bool enabled)
{
    var dna = new OASISDNA { OASIS = new NextGenSoftware.OASIS.API.DNA.OASIS { HyperDriveMode = HyperDriveModes.V2,
        StorageProviders = new StorageProviderSettings(), OChain = new OChainSettings { Enabled = enabled, CoverAllHolons = true } } };
    var providers = new ProviderManager(provider, dna) { IsAutoFailOverEnabled = false, IsAutoLoadBalanceEnabled = false, IsAutoReplicationEnabled = false };
    providers.RegisterProvider(provider);
    return new HolonManager(provider, dna, providers);
}

Holon New(string name, Guid parent = default) => new()
{
    Id = Guid.NewGuid(), Name = name, ParentHolonId = parent, CreatedByAvatarId = avatar, IsActive = true,
    MetaData = Enumerable.Range(0, 20).ToDictionary(index => "field" + index, index => (object)("value " + index))
};

try
{
    Console.WriteLine("Starting " + provider.ProviderType.Value + "...");
    var activated = await provider.ActivateProviderAsync();
    if (activated.IsError) { Console.Error.WriteLine(activated.Message); return 1; }

    var on = Manager(true);
    Console.WriteLine("Saving a tree of 13 holons...");
    var root = New("root");
    var tree = new List<Holon> { root };
    for (var branch = 0; branch < 3; branch++)
    {
        var parent = New("branch " + branch, root.Id);
        tree.Add(parent);
        for (var leaf = 0; leaf < 3; leaf++) tree.Add(New($"leaf {branch}.{leaf}", parent.Id));
    }
    foreach (var holon in tree)
    {
        var saved = await on.SaveHolonAsync(holon, avatar, saveChildren: false);
        if (saved.IsError) Check("save " + holon.Name, false, saved.Message);
    }
    var verified = await on.VerifyOChainAsync(root.Id);
    Check("the whole tree verifies", verified.Result?.Status == OChainStatus.Consistent && verified.Result.CheckedHolons == 13, verified.Message);
    var target = tree[^1];
    var proof = await on.GetHolonProofAsync(target.Id, rootHolonId: root.Id);
    Check("a leaf is proved against the root", !proof.IsError && OChainProofs.Verify(proof.Result) && proof.Result.Root == verified.Result?.Root, proof.Message);

    if (!useMongo)
    {
        Console.WriteLine("Changing one leaf directly in the database...");
        await using (var raw = new SqliteConnection(connection))
        {
            await raw.OpenAsync();
            await using var command = raw.CreateCommand();
            command.CommandText = "UPDATE Holon SET Name='forged' WHERE upper(Id)=upper($id)";
            command.Parameters.AddWithValue("$id", target.Id.ToString());
            Check("one row was changed", await command.ExecuteNonQueryAsync() == 1);
        }
        var broken = await on.VerifyOChainAsync(root.Id);
        Check("the changed leaf is found and named", broken.Result?.Status == OChainStatus.Broken && broken.Result.FirstMismatch.HolonId == target.Id, broken.Message);
    }

    const int saves = 100, rounds = 5; // About a minute on SQLite.
    Console.WriteLine($"Timing {rounds} rounds of {saves} new and {saves} changed holons, off and on in turn...");
    var times = new Dictionary<(bool On, bool Update), List<double>>();
    long[] bytes = new long[2];
    for (var round = -1; round < rounds; round++) // Round -1 warms up and is not counted.
        foreach (var enabled in round % 2 == 0 ? new[] { false, true } : new[] { true, false })
        {
            var manager = Manager(enabled);
            var holons = Enumerable.Range(0, saves).Select(index => New("timed " + index)).ToArray();
            foreach (var update in new[] { false, true })
            {
                var batch = new List<IHolon>();
                foreach (var holon in holons)
                    batch.Add(update ? (await manager.LoadHolonAsync(holon.Id, loadChildren: false)).Result : holon);
                foreach (var holon in batch) if (update) holon.Description = "changed";
                var watch = Stopwatch.StartNew();
                foreach (var holon in batch)
                {
                    var saved = await manager.SaveHolonAsync(holon, avatar, saveChildren: false);
                    if (saved.IsError) Check("timed save", false, saved.Message);
                }
                watch.Stop();
                if (round < 0) continue;
                if (!times.TryGetValue((enabled, update), out var list)) times[(enabled, update)] = list = new List<double>();
                list.Add(watch.Elapsed.TotalMilliseconds / saves);
            }
            var stored = (await provider.LoadHolonAsync(holons[0].Id, loadChildren: false)).Result;
            bytes[enabled ? 1 : 0] = stored.MetaData.Sum(pair => (long)pair.Key.Length + (pair.Value?.ToString()?.Length ?? 0));
        }
    double Median(bool enabled, bool update) { var sorted = times[(enabled, update)].OrderBy(value => value).ToArray(); return sorted[sorted.Length / 2]; }
    foreach (var update in new[] { false, true })
        Console.WriteLine($"BENCH {provider.ProviderType.Value} {(update ? "update" : "insert")}: off {Median(false, update):F3} ms, on {Median(true, update):F3} ms, "
            + $"difference {Median(true, update) - Median(false, update):F3} ms per save (median of {rounds})");
    Console.WriteLine($"BENCH {provider.ProviderType.Value} metadata text: off {bytes[0]} characters, on {bytes[1]} characters");

    if (!useMongo)
    {
        // Apart from the timing: OCHAIN may hash more on a save, but it must not add a database round trip to one.
        using var commands = new SqlCommandCounter();
        await Task.Delay(1100); // Entity Framework remembers for one second that nobody was listening.
        var counted = new Dictionary<(bool On, bool Update), int>();
        foreach (var enabled in new[] { false, true })
        {
            var manager = Manager(enabled);
            IHolon holon = New("counted");
            foreach (var update in new[] { false, true })
            {
                if (update) { holon = (await manager.LoadHolonAsync(holon.Id, loadChildren: false)).Result; holon.Description = "changed"; }
                commands.Reset();
                var saved = await manager.SaveHolonAsync(holon, avatar, saveChildren: false);
                counted[(enabled, update)] = commands.Count;
                if (saved.IsError) Check("counted save", false, saved.Message);
            }
        }
        foreach (var update in new[] { false, true })
            Check((update ? "an update" : "an insert") + " runs no extra SQL command with OCHAIN on", counted[(false, update)] > 0 && counted[(true, update)] <= counted[(false, update)],
                $"off {counted[(false, update)]}, on {counted[(true, update)]}");

        Console.WriteLine("Repairing a changed holon, then saving it again...");
        ((SQLLiteDBOASIS)provider).IsVersionControlEnabled = true;
        var kept = New("kept");
        await on.SaveHolonAsync(kept, avatar, saveChildren: false);
        var good = (await provider.LoadHolonAsync(kept.Id, loadChildren: false)).Result;
        await using (var raw = new SqliteConnection(connection))
        {
            await raw.OpenAsync();
            await using var command = raw.CreateCommand();
            command.CommandText = "UPDATE Holon SET Name='forged' WHERE upper(Id)=upper($id)";
            command.Parameters.AddWithValue("$id", kept.Id.ToString());
            await command.ExecuteNonQueryAsync();
        }
        Check("the change is found", (await on.VerifyOChainAsync(kept.Id)).Result?.Status == OChainStatus.Broken);
        var repaired = await provider.SaveHolonAsync(good, saveChildren: false, recursive: false);
        var read = (await provider.LoadHolonAsync(kept.Id, loadChildren: false)).Result;
        Check("the good record replaces the changed one", !repaired.IsError && read?.Name == good.Name, repaired.Message + " " + read?.Name);
        read!.Description = "after the repair";
        var saved2 = await on.SaveHolonAsync(read, avatar, saveChildren: false);
        var after = await on.VerifyOChainAsync(kept.Id);
        Check("the history continues after the repair", !saved2.IsError && after.Result?.Status == OChainStatus.Consistent && after.Result.Sequence == 2, saved2.Message + " " + after.Message);
        var first = await on.GetHolonProofAsync(kept.Id, good.Version);
        Check("the repaired version is proved", !first.IsError && OChainProofs.Verify(first.Result) && first.Result.Root == after.Result?.Root, first.Message);
    }
}
finally
{
    if (useMongo) await new MongoDB.Driver.MongoClient(args[1]).DropDatabaseAsync(database);
    await provider.DeActivateProviderAsync();
    (provider as IDisposable)?.Dispose();
    directory.Delete(true);
}
Console.WriteLine(failures == 0 ? "All OCHAIN checks passed." : failures + " check(s) failed.");
return failures == 0 ? 0 : 1;

/// <summary>Counts the SQL commands Entity Framework runs in this process.</summary>
sealed class SqlCommandCounter : IObserver<DiagnosticListener>, IObserver<KeyValuePair<string, object?>>, IDisposable
{
    private readonly List<IDisposable> _subscriptions = new();
    private int _count;
    public SqlCommandCounter() => _subscriptions.Add(DiagnosticListener.AllListeners.Subscribe(this));
    public int Count => Volatile.Read(ref _count);
    public void Reset() => Interlocked.Exchange(ref _count, 0);
    public void OnNext(DiagnosticListener listener)
    { if (listener.Name == "Microsoft.EntityFrameworkCore") _subscriptions.Add(listener.Subscribe(this)); }
    public void OnNext(KeyValuePair<string, object?> entry)
    { if (entry.Key == "Microsoft.EntityFrameworkCore.Database.Command.CommandExecuted") Interlocked.Increment(ref _count); }
    public void OnCompleted() { }
    public void OnError(Exception error) { }
    public void Dispose() { foreach (var subscription in _subscriptions) subscription.Dispose(); }
}
