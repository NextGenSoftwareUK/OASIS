using Microsoft.Data.Sqlite;
using MongoDB.Bson;
using MongoDB.Driver;
using NextGenSoftware.OASIS.API.Core.Enums;
using NextGenSoftware.OASIS.API.Core.Holons;
using NextGenSoftware.OASIS.API.Core.Interfaces;
using NextGenSoftware.OASIS.API.Core.Managers;
using NextGenSoftware.OASIS.API.DNA;
using NextGenSoftware.OASIS.API.Providers.LocalFileOASIS;
using NextGenSoftware.OASIS.API.Providers.MongoDBOASIS;
using NextGenSoftware.OASIS.API.Providers.SQLLiteDBOASIS;
using NextGenSoftware.OASIS.Common;
using NextGenSoftware.Utilities;
using Xunit;

namespace NextGenSoftware.OASIS.API.Core.HyperDrive.IntegrationTests;

/// <summary>One owned MongoDB, one temporary SQLite file and one temporary folder. LocalFile has no batch read, so it proves the default.</summary>
public sealed class HolonsByIdsStores : IAsyncLifetime
{
    private const string Uri = "mongodb://127.0.0.1:27029/?replicaSet=oasisRecoveryRs&serverSelectionTimeoutMS=3000";
    private readonly string _database = "holons_by_ids_" + Guid.NewGuid().ToString("N");
    private readonly DirectoryInfo _directory = Directory.CreateTempSubdirectory("oasis-holons-by-ids-");
    private readonly Dictionary<ProviderType, IOASISStorageProvider> _providers = new();
    private string SqliteConnectionString => $"Data Source={Path.Combine(_directory.FullName, "holons.db")};Pooling=False";

    public async Task InitializeAsync()
    {
        if (Environment.GetEnvironmentVariable("SUBSCRIPTION_TEST_MONGODB_URI") != Uri)
            throw new InvalidOperationException("The owned loopback MongoDB runner is required.");
        _providers[ProviderType.MongoDBOASIS] = new MongoDBOASIS(Uri, _database);
        _providers[ProviderType.SQLLiteDBOASIS] = new SQLLiteDBOASIS(SqliteConnectionString);
        _providers[ProviderType.LocalFileOASIS] = new LocalFileOASIS(storageDirectory: Path.Combine(_directory.FullName, "files"));
        foreach (var provider in _providers.Values)
        {
            var activated = await provider.ActivateProviderAsync();
            Assert.False(activated.IsError, activated.Message);
        }
    }

    public async Task DisposeAsync()
    {
        foreach (var provider in _providers.Values) await provider.DeActivateProviderAsync();
        (_providers[ProviderType.SQLLiteDBOASIS] as IDisposable)?.Dispose();
        await new MongoClient(Uri).DropDatabaseAsync(_database);
        _directory.Delete(true);
    }

    public async Task ExecuteSqliteAsync(string sql)
    {
        await using var connection = new SqliteConnection(SqliteConnectionString);
        await connection.OpenAsync();
        await using var command = connection.CreateCommand();
        command.CommandText = sql;
        await command.ExecuteNonQueryAsync();
    }

    public IMongoCollection<BsonDocument> MongoHolons => new MongoClient(Uri).GetDatabase(_database).GetCollection<BsonDocument>("Holon");

    /// <summary>Runs an action on a second, empty database of the same MongoDB, which is dropped afterwards.</summary>
    public async Task WithEmptyMongoAsync(Func<IMongoCollection<BsonDocument>, MongoDBOASIS, Task> action)
    {
        var client = new MongoClient(Uri); var name = _database + "_other";
        var provider = new MongoDBOASIS(Uri, name);
        try { await action(client.GetDatabase(name).GetCollection<BsonDocument>("Holon"), provider); }
        finally { await provider.DeActivateProviderAsync(); await client.DropDatabaseAsync(name); }
    }

    public IOASISStorageProvider Provider(ProviderType type) => _providers[type];

    /// <summary>A manager on <paramref name="primary"/>, failing over to <paramref name="backup"/> when one is given.</summary>
    public HolonManager Manager(ProviderType primary, ProviderType? backup = null)
    {
        var dna = new OASISDNA { OASIS = new NextGenSoftware.OASIS.API.DNA.OASIS { HyperDriveMode = HyperDriveModes.V2, StorageProviders = new StorageProviderSettings() } };
        dna.OASIS.SubscriptionConfig.PlanType = "Gold";
        var providers = new ProviderManager(null, dna) { IsAutoFailOverEnabled = backup != null, IsAutoReplicationEnabled = false, IsAutoLoadBalanceEnabled = false };
        providers.RegisterProvider(Provider(primary));
        if (backup is { } second)
        {
            providers.RegisterProvider(Provider(second));
            Assert.False(providers.SetAndReplaceAutoFailOverListForProviders(new[] { new EnumValue<ProviderType>(primary), new EnumValue<ProviderType>(second) }).IsError);
        }
        return new HolonManager(Provider(primary), dna, providers);
    }

    public async Task<Holon> SaveAsync(ProviderType type, Guid creator, bool isPublic = false, Guid parent = default)
    {
        var id = Guid.NewGuid();
        var holon = new Holon { Id = id, Name = "holon " + id.ToString("N"), CreatedByAvatarId = creator, ParentHolonId = parent, IsActive = true };
        holon.MetaData["colour"] = "blue";
        if (isPublic)
            holon.MetaData[HolonPermissions.MetadataKey] = HolonPermissionSet.Empty.With(set => set.SetGrant(HolonPermissionSet.Public, HolonPermission.Read)).Encode().Result;
        var saved = await Provider(type).SaveHolonAsync(holon, saveChildren: false);
        Assert.False(saved.IsError, saved.Message);
        return holon;
    }
}

public sealed class HolonsByIdsRealProviderTests(HolonsByIdsStores stores) : IClassFixture<HolonsByIdsStores>
{
    [Theory]
    [InlineData(ProviderType.MongoDBOASIS, true)]
    [InlineData(ProviderType.SQLLiteDBOASIS, true)]
    [InlineData(ProviderType.LocalFileOASIS, false)]
    public async Task EveryIdIsReturnedMissingOrRefused(ProviderType type, bool batches)
    {
        Assert.Equal(batches, stores.Provider(type) is IOASISBatchHolonReader);
        Guid reader = Guid.NewGuid(), owner = Guid.NewGuid(), absent = Guid.NewGuid();
        var own = await stores.SaveAsync(type, reader);
        var closed = await stores.SaveAsync(type, owner);
        var open = await stores.SaveAsync(type, owner, isPublic: true);
        var manager = stores.Manager(type);

        var loaded = await manager.LoadHolonsByIdsAsync(new[] { open.Id, absent, closed.Id, own.Id }, reader);

        Assert.False(loaded.IsError, loaded.Message);
        Assert.Equal(new[] { open.Id, own.Id }, loaded.Result.Holons.Select(holon => holon.Id));
        Assert.Equal(new[] { absent }, loaded.Result.MissingIds);
        Assert.Equal(new[] { closed.Id }, loaded.Result.RefusedIds);
        foreach (var holon in loaded.Result.Holons)
        {
            var single = (await manager.LoadHolonAsync(holon.Id, loadChildren: false)).Result;
            Assert.Equal(single.Name, holon.Name);
            Assert.Equal(single.Version, holon.Version);
            Assert.Equal(single.VersionId, holon.VersionId);
            Assert.Equal("blue", holon.MetaData["colour"].ToString());
        }
    }

    [Theory]
    [InlineData(ProviderType.MongoDBOASIS)]
    [InlineData(ProviderType.SQLLiteDBOASIS)]
    public async Task MoreIdsThanOneBatchComeBackInOrder(ProviderType type)
    {
        var ids = new List<Guid>();
        for (var index = 0; index < 205; index++) ids.Add((await stores.SaveAsync(type, Guid.NewGuid())).Id);
        ids.Reverse();
        var loaded = await stores.Manager(type).LoadHolonsByIdsAsync(ids, Guid.Empty, systemRead: true);
        Assert.False(loaded.IsError, loaded.Message);
        Assert.Equal(ids, loaded.Result.Holons.Select(holon => holon.Id));
        Assert.Empty(loaded.Result.MissingIds);
    }

    [Theory]
    [InlineData(ProviderType.MongoDBOASIS)]
    [InlineData(ProviderType.SQLLiteDBOASIS)]
    public async Task ChildrenOfSeveralParentsAreReadTogether(ProviderType type)
    {
        var owner = Guid.NewGuid();
        var first = await stores.SaveAsync(type, owner); var second = await stores.SaveAsync(type, owner);
        var children = new[] { await stores.SaveAsync(type, owner, parent: first.Id), await stores.SaveAsync(type, owner, parent: first.Id), await stores.SaveAsync(type, owner, parent: second.Id) };
        await stores.SaveAsync(type, owner, parent: Guid.NewGuid());
        var read = await ((IOASISBatchHolonReader)stores.Provider(type)).LoadHolonsForParentsAsync(new[] { first.Id, second.Id }, HolonType.All);
        Assert.False(read.IsError, read.Message);
        Assert.Equal(children.Select(child => child.Id).OrderBy(id => id), read.Result.Select(child => child.Id).OrderBy(id => id));
        Assert.All(read.Result, child => Assert.Empty(child.Children ?? new List<IHolon>()));
    }

    [Fact]
    public async Task ATreeWithTwoRecordsOfOneHolonIsRefused()
    {
        var root = await stores.SaveAsync(ProviderType.MongoDBOASIS, Guid.NewGuid());
        var child = await stores.SaveAsync(ProviderType.MongoDBOASIS, Guid.NewGuid(), parent: root.Id);
        var load = () => stores.Provider(ProviderType.MongoDBOASIS).LoadHolonAsync(root.Id, true, true, 0, true, true, 0);
        var single = await load();
        Assert.False(single.IsError, single.Message);
        Assert.Equal(child.Id, Assert.Single(single.Result.Children).Id);

        // An older record without a provider key is outside the unique index on the holon id.
        var rows = stores.MongoHolons;
        var copy = (await rows.Find(FilterDefinition<BsonDocument>.Empty).ToListAsync()).Single(row => row["Name"] == child.Name);
        copy["_id"] = ObjectId.GenerateNewId(); copy.Remove("ProviderUniqueStorageKey");
        await rows.InsertOneAsync(copy);
        try
        {
            var twice = await load();
            Assert.True(twice.IsError); Assert.Null(twice.Result);
            Assert.Equal(OASISResultErrorCodes.AmbiguousIdentity, twice.ErrorCode);
        }
        finally { await rows.DeleteOneAsync(Builders<BsonDocument>.Filter.Eq("_id", copy["_id"])); }
    }

    [Fact]
    public async Task AChildWithoutAnIdDoesNotPullInEveryHolonWithoutAParent()
    {
        var root = await stores.SaveAsync(ProviderType.MongoDBOASIS, Guid.NewGuid(), parent: Guid.NewGuid());
        var child = await stores.SaveAsync(ProviderType.MongoDBOASIS, Guid.NewGuid(), parent: root.Id);
        await stores.SaveAsync(ProviderType.MongoDBOASIS, Guid.NewGuid()); // Has no parent, and is not part of this tree.
        var rows = stores.MongoHolons;
        var copy = await rows.Find(Builders<BsonDocument>.Filter.Eq("Name", child.Name)).SingleAsync();
        copy["_id"] = ObjectId.GenerateNewId(); copy.Remove("ProviderUniqueStorageKey"); copy["Name"] = "no id";
        copy["HolonId"] = copy["HolonId"] is BsonBinaryData id ? new BsonBinaryData(new byte[16], id.SubType) : Guid.Empty.ToString();
        await rows.InsertOneAsync(copy);
        try
        {
            var loaded = await stores.Provider(ProviderType.MongoDBOASIS).LoadHolonAsync(root.Id, true, true, 0, true, true, 0);
            Assert.False(loaded.IsError, loaded.Message + " " + loaded.Exception?.Message);
            Assert.Equal(new[] { child.Name, "no id" }.OrderBy(name => name), loaded.Result.Children.Select(row => row.Name).OrderBy(name => name));
            Assert.All(loaded.Result.Children, row => Assert.Empty(row.Children));
        }
        finally { await rows.DeleteOneAsync(Builders<BsonDocument>.Filter.Eq("_id", copy["_id"])); }
    }

    [Fact]
    public async Task ChildrenAreFoundThroughTheParentIndexOnEveryNode()
    {
        var root = await stores.SaveAsync(ProviderType.MongoDBOASIS, Guid.NewGuid());
        var child = await stores.SaveAsync(ProviderType.MongoDBOASIS, Guid.NewGuid(), parent: root.Id);
        var rows = stores.MongoHolons; // This node has OCHAIN off.
        var stored = await rows.Find(Builders<BsonDocument>.Filter.Eq("Name", child.Name)).SingleAsync();
        var plan = await rows.Database.RunCommandAsync<BsonDocument>(new BsonDocument("explain", new BsonDocument { { "find", "Holon" },
            { "filter", new BsonDocument("ParentHolonId", new BsonDocument("$in", new BsonArray { stored["ParentHolonId"], stored["HolonId"] })) } }));
        Assert.Contains("oasis_holon_parent_v1", plan["queryPlanner"]["winningPlan"].ToJson());
    }

    [Fact]
    public Task AnEquivalentParentIndexUnderAnotherNameIsKept() => stores.WithEmptyMongoAsync(async (rows, provider) =>
    {
        await rows.Indexes.CreateOneAsync(new CreateIndexModel<BsonDocument>(new BsonDocument("ParentHolonId", 1), new CreateIndexOptions { Name = "made_by_hand" }));
        var activated = await provider.ActivateProviderAsync();
        Assert.False(activated.IsError, activated.Message);
        var indexes = await (await rows.Indexes.ListAsync()).ToListAsync();
        Assert.Equal("made_by_hand", Assert.Single(indexes, index => index["key"].AsBsonDocument.Contains("ParentHolonId"))["name"].AsString);
    });

    [Fact]
    public async Task WhenTheStoreIsDownEachHolonIsReadFromTheBackup()
    {
        var holon = await stores.SaveAsync(ProviderType.MongoDBOASIS, Guid.NewGuid());
        var manager = stores.Manager(ProviderType.SQLLiteDBOASIS, ProviderType.MongoDBOASIS);
        // SQLite has no such holon and is healthy, so its answer stands: a missing holon is not looked for elsewhere.
        var healthy = await manager.LoadHolonsByIdsAsync(new[] { holon.Id }, Guid.Empty, systemRead: true);
        Assert.False(healthy.IsError, healthy.Message);
        Assert.Equal(new[] { holon.Id }, healthy.Result.MissingIds);

        await stores.ExecuteSqliteAsync("ALTER TABLE Holon RENAME TO HolonAway");
        try
        {
            var loaded = await manager.LoadHolonsByIdsAsync(new[] { holon.Id }, Guid.Empty, systemRead: true);
            Assert.False(loaded.IsError, loaded.Message);
            Assert.Equal(holon.Id, Assert.Single(loaded.Result.Holons).Id);
        }
        finally { await stores.ExecuteSqliteAsync("ALTER TABLE HolonAway RENAME TO Holon"); }
    }
}

/// <summary>On real engines the owner check of a caller's save answers for every holon exactly what a single load of it would.</summary>
public sealed class OwnerCheckRealProviderTests(HolonsByIdsStores stores) : IClassFixture<HolonsByIdsStores>
{
    [Theory]
    [InlineData(ProviderType.MongoDBOASIS)]
    [InlineData(ProviderType.SQLLiteDBOASIS)]
    [InlineData(ProviderType.LocalFileOASIS)]
    public async Task TheCheckAgreesWithASingleLoadOfEachHolon(ProviderType type)
    {
        Guid caller = Guid.NewGuid(), other = Guid.NewGuid();
        var own = await stores.SaveAsync(type, caller);
        var foreign = await stores.SaveAsync(type, other);
        var deleted = await stores.SaveAsync(type, other);
        var removed = await stores.Provider(type).DeleteHolonAsync(deleted.Id);
        Assert.False(removed.IsError, removed.Message);
        var manager = stores.Manager(type);

        foreach (var id in new[] { own.Id, foreign.Id, deleted.Id, Guid.NewGuid() })
        {
            var single = CallerHolonWrites.ValidateLookup(await manager.LoadHolonAsync(id, loadChildren: false, allowMissing: true), id, caller);
            var check = await CallerHolonWrites.ValidateAsync(manager, new IHolon[] { new Holon { Id = id } }, caller, false, true, true, 0);
            Assert.Equal(single.IsError, check.IsError);
            Assert.Equal(single.ErrorCode, check.ErrorCode);
        }

        var graph = new Holon { Id = own.Id, Children = new List<IHolon> { new Holon { Id = Guid.NewGuid() } } };
        var allowed = await CallerHolonWrites.ValidateAsync(manager, new IHolon[] { graph }, caller, false, true, true, 0);
        Assert.False(allowed.IsError, allowed.Message);
        graph.Children[0].Children = new List<IHolon> { new Holon { Id = foreign.Id } };
        var refused = await CallerHolonWrites.ValidateAsync(manager, new IHolon[] { graph }, caller, false, true, true, 0);
        Assert.Equal(CallerHolonWrites.ForbiddenCode, refused.ErrorCode);
    }
}
