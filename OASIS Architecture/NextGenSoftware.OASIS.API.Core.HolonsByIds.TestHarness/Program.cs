using System.Diagnostics;
using NextGenSoftware.OASIS.API.Core.Enums;
using NextGenSoftware.OASIS.API.Core.Holons;
using NextGenSoftware.OASIS.API.Core.Interfaces;
using NextGenSoftware.OASIS.API.Core.Managers;
using NextGenSoftware.OASIS.API.DNA;
using LocalFileStore = NextGenSoftware.OASIS.API.Providers.LocalFileOASIS.LocalFileOASIS;
using MongoStore = NextGenSoftware.OASIS.API.Providers.MongoDBOASIS.MongoDBOASIS;
using Neo4jStore = NextGenSoftware.OASIS.API.Providers.Neo4jOASIS.Neo4jOASIS;
using SqliteStore = NextGenSoftware.OASIS.API.Providers.SQLLiteDBOASIS.SQLLiteDBOASIS;

// Loads several holons by id end to end on a real provider, and times one call against a read for each holon.
//   dotnet run -- sqlite | localfile          a temporary folder
//   dotnet run -- mongo mongodb://127.0.0.1:PORT/...   an owned MongoDB; the test database is dropped afterwards
//   dotnet run -- neo4j bolt://127.0.0.1:PORT          an owned, throwaway Neo4j (user neo4j, password in NEO4J_TEST_PASSWORD)
// Exits 1 when any check fails.
var store = args.Length > 0 ? args[0] : "";
var uri = args.Length == 2 ? args[1] : "";
var valid = store switch
{
    "sqlite" or "localfile" => args.Length == 1,
    "mongo" => uri.StartsWith("mongodb://127.0.0.1:", StringComparison.Ordinal),
    "neo4j" => uri.StartsWith("bolt://127.0.0.1:", StringComparison.Ordinal),
    _ => false
};
if (!valid) { Console.Error.WriteLine("Usage: sqlite | localfile | mongo <loopback uri> | neo4j <loopback uri>"); return 2; }

var failures = 0;
void Check(string name, bool passed, string? detail = null)
{
    if (!passed) failures++;
    Console.WriteLine($"{(passed ? "PASS" : "FAIL")}  {name}{(passed || detail == null ? "" : ": " + detail)}");
}

var directory = Directory.CreateTempSubdirectory("oasis-holons-by-ids-harness-");
var database = "holons_by_ids_harness_" + Guid.NewGuid().ToString("N");
IOASISStorageProvider provider = store switch
{
    "sqlite" => new SqliteStore($"Data Source={Path.Combine(directory.FullName, "holons.db")};Pooling=False"),
    "localfile" => new LocalFileStore(storageDirectory: Path.Combine(directory.FullName, "files")),
    "mongo" => new MongoStore(uri, database),
    _ => new Neo4jStore(uri, "neo4j", Environment.GetEnvironmentVariable("NEO4J_TEST_PASSWORD") ?? "")
};
try
{
    Console.WriteLine($"Starting {provider.ProviderType.Value}...");
    var activated = await provider.ActivateProviderAsync();
    if (activated.IsError) { Console.Error.WriteLine(activated.Message); return 1; }
    var dna = new OASISDNA { OASIS = new NextGenSoftware.OASIS.API.DNA.OASIS { HyperDriveMode = HyperDriveModes.V2, StorageProviders = new StorageProviderSettings() } };
    dna.OASIS.SubscriptionConfig.PlanType = "Gold";
    var providers = new ProviderManager(provider, dna) { IsAutoFailOverEnabled = false, IsAutoLoadBalanceEnabled = false, IsAutoReplicationEnabled = false };
    providers.RegisterProvider(provider);
    var manager = new HolonManager(provider, dna, providers);
    Check("batch reads are " + (store == "localfile" ? "not offered, so the default is used" : "native"), (provider is IOASISBatchHolonReader) == (store != "localfile"));

    const int count = 75; // About what one count of a day's records reads.
    Guid reader = Guid.NewGuid(), owner = Guid.NewGuid();
    Console.WriteLine($"Saving {count} holons for the reader and 1 for someone else...");
    var ids = new List<Guid>();
    for (var index = 0; index <= count; index++)
    {
        var holon = new Holon { Id = Guid.NewGuid(), Name = "holon " + index, CreatedByAvatarId = index < count ? reader : owner, IsActive = true };
        var saved = await provider.SaveHolonAsync(holon, saveChildren: false);
        if (saved.IsError) Check("save " + holon.Name, false, saved.Message);
        ids.Add(holon.Id);
    }
    var absent = Guid.NewGuid();
    Console.WriteLine("Loading them in one call...");
    var loaded = await manager.LoadHolonsByIdsAsync(ids.Append(absent), reader);
    Check("the call succeeds", !loaded.IsError, loaded.Message);
    if (loaded.IsError) return 1;
    Check("the reader's holons come back in the order asked", loaded.Result.Holons.Select(holon => holon.Id).SequenceEqual(ids.Take(count)));
    Check("the other person's holon is refused", loaded.Result.RefusedIds.SequenceEqual(ids.Skip(count)));
    Check("the unknown id is missing", loaded.Result.MissingIds.SequenceEqual(new[] { absent }));

    Console.WriteLine("Checking who may save a graph of them...");
    IHolon Graph(IEnumerable<Guid> children) => new Holon { Id = Guid.NewGuid(), Children = children.Select(id => (IHolon)new Holon { Id = id }).ToList() };
    Task<NextGenSoftware.OASIS.Common.OASISResult<bool>> OwnerCheck(IHolon graph) => CallerHolonWrites.ValidateAsync(manager, new[] { graph }, reader, false, true, true, 0);
    var allowed = await OwnerCheck(Graph(ids.Take(count).Append(absent)));
    Check("the owner may save their own holons and a new one", !allowed.IsError, allowed.Message);
    Check("a graph with someone else's holon is refused", (await OwnerCheck(Graph(ids))).ErrorCode == CallerHolonWrites.ForbiddenCode);
    Console.WriteLine("Deleting one holon...");
    var removed = new Holon { Id = Guid.NewGuid(), Name = "removed", CreatedByAvatarId = reader, IsActive = true };
    Check("save the holon to delete", !(await provider.SaveHolonAsync(removed, saveChildren: false)).IsError);
    var deletion = await manager.DeleteHolonAsync(removed.Id, reader);
    Check("delete it", !deletion.IsError, deletion.Message);
    Check("a load no longer returns it", (await manager.LoadHolonAsync(removed.Id)) is { Result: null, ErrorCode: DeletedRecords.ErrorCode });
    Check("a load that asks for deleted records does", (await DeletedRecords.ReadAsync(() => manager.LoadHolonAsync(removed.Id))).Result?.IsDeleted == true);
    var mixed = await manager.LoadHolonsByIdsAsync(new[] { removed.Id, ids[0] }, reader);
    Check("a load of several names it as deleted", mixed.Result?.DeletedIds.SequenceEqual(new[] { removed.Id }) == true && mixed.Result.Holons.Count == 1, mixed.Message);

    const int rounds = 9;
    Console.WriteLine($"Timing {rounds} rounds of {count} holons, one by one and in one call...");
    List<double> singles = new(), batches = new(), checks = new();
    var wanted = ids.Take(count).ToList();
    for (var round = -1; round < rounds; round++) // Round -1 warms up and is not counted.
    {
        var watch = Stopwatch.StartNew();
        foreach (var id in wanted) if ((await manager.LoadHolonAsync(id, loadChildren: false)).IsError) Check("timed single read", false);
        var single = watch.Elapsed.TotalMilliseconds;
        watch.Restart();
        if ((await manager.LoadHolonsByIdsAsync(wanted, Guid.Empty, systemRead: true)).Result?.Holons.Count != count) Check("timed batch read", false);
        var batch = watch.Elapsed.TotalMilliseconds;
        watch.Restart();
        if ((await OwnerCheck(Graph(wanted))).IsError) Check("timed owner check", false);
        var check = watch.Elapsed.TotalMilliseconds;
        if (round >= 0) { singles.Add(single); batches.Add(batch); checks.Add(check); }
    }
    double Median(List<double> values) => values.OrderBy(value => value).ElementAt(values.Count / 2);
    Console.WriteLine($"BENCH {provider.ProviderType.Value} {count} holons: one by one {Median(singles):F1} ms, in one call {Median(batches):F1} ms, owner check of a save {Median(checks):F1} ms (median of {rounds})");
}
finally
{
    await provider.DeActivateProviderAsync();
    (provider as IDisposable)?.Dispose();
    if (store == "mongo") await new MongoDB.Driver.MongoClient(uri).DropDatabaseAsync(database);
    directory.Delete(true);
}
Console.WriteLine(failures == 0 ? "ALL CHECKS PASSED" : failures + " CHECKS FAILED");
return failures == 0 ? 0 : 1;
