using Microsoft.VisualStudio.TestTools.UnitTesting;
using MongoDB.Bson;
using MongoDB.Driver;
using NextGenSoftware.OASIS.API.Core.Holons;

namespace NextGenSoftware.OASIS.API.Providers.MongoDBOASIS.IntegrationTests;

/// <summary>Revision history lives in "Holon_versions" records, never inside the holon document (real MongoDB, no mocks).</summary>
[TestClass]
public class MongoVersionRecordsIntegrationTests
{
    private MongoDBOASIS _provider = null!;
    private IMongoDatabase _database = null!;

    [TestInitialize]
    public void Setup()
    {
        var connection = Require("MONGODBOASIS_CONNECTIONSTRING");
        var name = Require("MONGODBOASIS_DBNAME");
        _provider = new MongoDBOASIS(connection, name);
        var activated = _provider.ActivateProvider();
        Assert.IsFalse(activated.IsError, activated.Message);
        _database = new MongoClient(connection).GetDatabase(name);
    }

    [TestCleanup]
    public void Cleanup()
    {
        if (_provider?.IsProviderActivated == true) _provider.DeActivateProvider();
    }

    [TestMethod]
    public async Task HolonSavedManyTimes_DocumentStaysBounded_AndEveryVersionStaysReadable()
    {
        const int saves = 1000;
        var id = Guid.NewGuid();
        var holon = new Holon { Id = id, Name = $"OASIS version records {Guid.NewGuid():N}", Description = "v1", Version = 1 };
        Assert.IsFalse((await _provider.SaveHolonAsync(holon)).IsError);
        var baseline = await DocumentBytes(id);
        for (var version = 2; version <= saves; version++)
        {
            var next = new Holon { Id = id, Name = holon.Name, Description = $"v{version}", Version = version };
            var result = await _provider.SaveHolonAsync(next);
            Assert.IsFalse(result.IsError, $"save {version}: {result.Message}");
        }
        var size = await DocumentBytes(id);
        Assert.IsTrue(size < baseline + 8192, $"holon document grew from {baseline} to {size} bytes over {saves} saves");
        var key = (await Raw("Holon").Find(HolonFilter(id)).SingleAsync())["_id"];
        Assert.IsFalse((await Raw("Holon").Find(HolonFilter(id)).SingleAsync()).Contains("OasisHolonRevisionArchive"));
        Assert.AreEqual(saves - 1, await Raw("Holon_versions").CountDocumentsAsync(new BsonDocument("Key", key)));
        foreach (var version in new[] { 1, 2, 137, saves - 1, saves })
        {
            var loaded = await _provider.LoadHolonAsync(id, loadChildren: false, version: version);
            Assert.IsFalse(loaded.IsError, $"version {version}: {loaded.Message}");
            Assert.AreEqual($"v{version}", loaded.Result.Description);
        }
        await _provider.DeleteHolonAsync(id);
    }

    [TestMethod]
    public async Task LegacyEmbeddedArchive_StillReads_AndANewSaveDoesNotGrowIt()
    {
        var id = Guid.NewGuid();
        var name = $"OASIS legacy archive {Guid.NewGuid():N}";
        for (var version = 1; version <= 3; version++)
            Assert.IsFalse((await _provider.SaveHolonAsync(new Holon { Id = id, Name = name, Description = $"v{version}", Version = version })).IsError);
        // Emulate a record written by an earlier build: move its version records into the embedded archive.
        var holons = Raw("Holon");
        var document = await holons.Find(HolonFilter(id)).SingleAsync();
        var versions = Raw("Holon_versions");
        var rows = await versions.Find(new BsonDocument("Key", document["_id"])).ToListAsync();
        Assert.AreEqual(2, rows.Count);
        var embedded = new BsonDocument
        {
            { "schema", 2 },
            { "records", new BsonArray(rows.OrderBy(row => row["Version"].ToInt32()).Select(row => new BsonDocument { { "bson", row["bson"] }, { "sha256", row["sha256"] } })) }
        };
        await holons.UpdateOneAsync(new BsonDocument("_id", document["_id"]), new BsonDocument("$set", new BsonDocument("OasisHolonRevisionArchive", embedded)));
        await versions.DeleteManyAsync(new BsonDocument("Key", document["_id"]));

        Assert.IsFalse((await _provider.SaveHolonAsync(new Holon { Id = id, Name = name, Description = "v4", Version = 4 })).IsError);

        var after = await holons.Find(HolonFilter(id)).SingleAsync();
        Assert.AreEqual(2, after["OasisHolonRevisionArchive"]["records"].AsBsonArray.Count, "the embedded archive must not grow");
        Assert.AreEqual(1, await versions.CountDocumentsAsync(new BsonDocument("Key", document["_id"])), "the new revision goes to a version record");
        foreach (var version in new[] { 1, 2, 3, 4 })
        {
            var loaded = await _provider.LoadHolonAsync(id, loadChildren: false, version: version);
            Assert.IsFalse(loaded.IsError, $"version {version}: {loaded.Message}");
            Assert.AreEqual($"v{version}", loaded.Result.Description);
        }
        await _provider.DeleteHolonAsync(id);
    }

    [TestMethod]
    public async Task HolonSavedAThousandTimes_LoadsTheSameNumberOfBytesAsOneSavedOnce()
    {
        var id = Guid.NewGuid();
        var name = $"OASIS load bytes {Guid.NewGuid():N}";
        Assert.IsFalse((await _provider.SaveHolonAsync(new Holon { Id = id, Name = name, Description = "v0001", Version = 1 })).IsError);
        var once = await LoadReplyBytes(id);
        for (var version = 2; version <= 1000; version++)
            Assert.IsFalse((await _provider.SaveHolonAsync(new Holon { Id = id, Name = name, Description = $"v{version:D4}", Version = version })).IsError);
        var thousand = await LoadReplyBytes(id);
        Assert.IsTrue(Math.Abs(thousand - once) < 512, $"a load returned {once} bytes after 1 save and {thousand} after 1000");

        // A record written by an earlier build still carries its history inside; a load must not transfer it.
        var holons = Raw("Holon");
        var document = await holons.Find(HolonFilter(id)).SingleAsync();
        var rows = await Raw("Holon_versions").Find(new BsonDocument("Key", document["_id"])).ToListAsync();
        var embedded = new BsonDocument
        {
            { "schema", 2 },
            { "records", new BsonArray(rows.OrderBy(row => row["Version"].ToInt32()).Select(row => new BsonDocument { { "bson", row["bson"] }, { "sha256", row["sha256"] } })) }
        };
        await holons.UpdateOneAsync(new BsonDocument("_id", document["_id"]), new BsonDocument("$set", new BsonDocument("OasisHolonRevisionArchive", embedded)));
        var legacy = await LoadReplyBytes(id);
        Assert.IsTrue(Math.Abs(legacy - once) < 512, $"a load returned {once} bytes without an archive and {legacy} with 999 archived versions inside the record");
        await _provider.DeleteHolonAsync(id);
    }

    [TestMethod]
    public async Task CurrentOnlyHolon_WritesNoVersionRecords_AndKeepsTheOnesItAlreadyHad()
    {
        var id = Guid.NewGuid();
        var name = $"OASIS current only {Guid.NewGuid():N}";
        for (var version = 1; version <= 2; version++)
            Assert.IsFalse((await _provider.SaveHolonAsync(new Holon { Id = id, Name = name, Description = $"v{version}", Version = version })).IsError);
        var key = (await Raw("Holon").Find(HolonFilter(id)).SingleAsync())["_id"];
        for (var version = 3; version <= 6; version++)
        {
            var next = new Holon { Id = id, Name = name, Description = $"v{version}", Version = version };
            next.MetaData[HolonRevisionHistory.MetadataKey] = HolonRevisionHistory.CurrentOnly;
            Assert.IsFalse((await _provider.SaveHolonAsync(next)).IsError);
        }
        Assert.AreEqual(1, await Raw("Holon_versions").CountDocumentsAsync(new BsonDocument("Key", key)), "only the version from before the switch");
        Assert.AreEqual("v6", (await _provider.LoadHolonAsync(id, loadChildren: false)).Result.Description);
        await _provider.DeleteHolonAsync(id);
    }

    // Server-measured bytes returned to the provider by the reads of one load.
    private async Task<long> LoadReplyBytes(Guid id)
    {
        var profile = _database.GetCollection<BsonDocument>("system.profile");
        await _database.RunCommandAsync<BsonDocument>(new BsonDocument("profile", 0));
        await _database.DropCollectionAsync("system.profile");
        await _database.RunCommandAsync<BsonDocument>(new BsonDocument("profile", 2));
        try
        {
            var loaded = await _provider.LoadHolonAsync(id, loadChildren: false);
            Assert.IsFalse(loaded.IsError, loaded.Message);
        }
        finally { await _database.RunCommandAsync<BsonDocument>(new BsonDocument("profile", 0)); }
        var reads = await profile.Find(new BsonDocument("ns", _database.DatabaseNamespace.DatabaseName + ".Holon")).ToListAsync();
        Assert.IsTrue(reads.Count > 0, "the profiler recorded no read of the Holon collection");
        return reads.Sum(row => row["responseLength"].ToInt64());
    }

    private IMongoCollection<BsonDocument> Raw(string name) => _database.GetCollection<BsonDocument>(name);

    private static FilterDefinition<BsonDocument> HolonFilter(Guid id) => new BsonDocument("HolonId", id.ToString("D"));

    private async Task<int> DocumentBytes(Guid id) => (await Raw("Holon").Find(HolonFilter(id)).SingleAsync()).ToBson().Length;

    private static string Require(string name)
    {
        var value = Environment.GetEnvironmentVariable(name);
        Assert.IsFalse(string.IsNullOrWhiteSpace(value), $"{name} must identify a disposable loopback MongoDB instance.");
        return value!;
    }
}
