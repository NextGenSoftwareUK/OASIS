using Microsoft.Data.Sqlite;
using MongoDB.Bson;
using MongoDB.Driver;
using NextGenSoftware.OASIS.API.Core.Enums;
using NextGenSoftware.OASIS.API.Core.Holons;
using NextGenSoftware.OASIS.API.Core.Holons.OChain;
using NextGenSoftware.OASIS.API.Core.Interfaces;
using NextGenSoftware.OASIS.API.Core.Managers;
using NextGenSoftware.OASIS.API.DNA;
using NextGenSoftware.OASIS.API.Providers.MongoDBOASIS;
using NextGenSoftware.OASIS.API.Providers.SQLLiteDBOASIS;
using NextGenSoftware.Utilities;
using Xunit;

namespace NextGenSoftware.OASIS.API.Core.HyperDrive.IntegrationTests;

/// <summary>
/// One owned MongoDB replica set and one temporary SQLite file for the whole class: the HyperDrive V2 registry allows a single
/// instance of each provider per process. Tests use fresh ids, so they stay apart.
/// </summary>
public sealed class OChainStores : IAsyncLifetime
{
    private const string Uri = "mongodb://127.0.0.1:27029/?replicaSet=oasisRecoveryRs&serverSelectionTimeoutMS=3000";
    private readonly string _database = "ochain_" + Guid.NewGuid().ToString("N");
    private readonly DirectoryInfo _directory = Directory.CreateTempSubdirectory("oasis-ochain-");
    private readonly MongoClient _client = new(Uri);
    public MongoDBOASIS Mongo { get; private set; } = null!;
    public SQLLiteDBOASIS Sqlite { get; private set; } = null!;
    private string SqliteConnectionString => $"Data Source={Path.Combine(_directory.FullName, "ochain.db")};Pooling=False";

    public async Task InitializeAsync()
    {
        if (Environment.GetEnvironmentVariable("SUBSCRIPTION_TEST_MONGODB_URI") != Uri)
            throw new InvalidOperationException("The owned loopback MongoDB runner is required.");
        Mongo = new MongoDBOASIS(Uri, _database);
        Sqlite = new SQLLiteDBOASIS(SqliteConnectionString);
        foreach (var provider in new IOASISStorageProvider[] { Mongo, Sqlite })
        {
            var activated = await provider.ActivateProviderAsync();
            Assert.False(activated.IsError, activated.Message);
        }
    }

    public async Task DisposeAsync()
    {
        await Mongo.DeActivateProviderAsync();
        await Sqlite.DeActivateProviderAsync();
        Sqlite.Dispose();
        await _client.DropDatabaseAsync(_database);
        _directory.Delete(true);
    }

    public IOASISStorageProvider Provider(ProviderType type) => type == ProviderType.MongoDBOASIS ? Mongo : Sqlite;

    /// <summary>A manager whose primary is <paramref name="primary"/>; with <paramref name="both"/> it replicates to and fails over to the other.</summary>
    public HolonManager Manager(ProviderType primary, OChainSettings settings, bool both = false)
    {
        var dna = new OASISDNA { OASIS = new NextGenSoftware.OASIS.API.DNA.OASIS
            { HyperDriveMode = HyperDriveModes.V2, StorageProviders = new StorageProviderSettings(), OChain = settings } };
        dna.OASIS.SubscriptionConfig.PlanType = "Gold";
        var providers = new ProviderManager(Provider(primary), dna)
            { IsAutoFailOverEnabled = both, IsAutoReplicationEnabled = both, IsAutoLoadBalanceEnabled = false };
        providers.RegisterProvider(Mongo);
        providers.RegisterProvider(Sqlite);
        if (both)
        {
            var list = new[] { ProviderType.MongoDBOASIS, ProviderType.SQLLiteDBOASIS }.Select(type => new EnumValue<ProviderType>(type)).ToArray();
            Assert.False(providers.SetAndReplaceAutoFailOverListForProviders(list).IsError);
            Assert.False(providers.SetAndReplaceAutoReplicationListForProviders(list).IsError);
        }
        return new HolonManager(Provider(primary), dna, providers);
    }

    /// <summary>Changes a stored holon's name behind the provider's back, as someone with database access could.</summary>
    public async Task TamperAsync(ProviderType type, Guid id, string from, string to)
    {
        if (type == ProviderType.MongoDBOASIS)
        {
            var changed = await _client.GetDatabase(_database).GetCollection<BsonDocument>("Holon")
                .UpdateOneAsync(Builders<BsonDocument>.Filter.Eq("Name", from), Builders<BsonDocument>.Update.Set("Name", to));
            Assert.Equal(1, changed.ModifiedCount);
        }
        else
        {
            await using var connection = new SqliteConnection(SqliteConnectionString);
            await connection.OpenAsync();
            await using var command = connection.CreateCommand();
            command.CommandText = "UPDATE Holon SET Name=$to, PersistentValueJson=json_set(PersistentValueJson,'$.Name',$to) WHERE upper(Id)=upper($id)";
            command.Parameters.AddWithValue("$to", to);
            command.Parameters.AddWithValue("$id", id.ToString());
            Assert.Equal(1, await command.ExecuteNonQueryAsync());
        }
        var read = await Provider(type).LoadHolonAsync(id, loadChildren: false);
        Assert.Equal(to, read.Result?.Name); // The tampering must be visible, or the test proves nothing.
    }
}

public sealed class OChainRealProviderTests : IClassFixture<OChainStores>
{
    private readonly OChainStores _stores;
    private readonly Guid _avatar = Guid.NewGuid();
    public OChainRealProviderTests(OChainStores stores) => _stores = stores;

    private static OChainSettings On() => new() { Enabled = true, CoverAllHolons = true };

    private Holon New(string name, Guid parent = default) => new()
    {
        Id = Guid.NewGuid(), Name = name + " " + Guid.NewGuid().ToString("N"), ParentHolonId = parent, CreatedByAvatarId = _avatar, IsActive = true,
        MetaData = new Dictionary<string, object>
        {
            ["whole"] = 42, ["single"] = 0.1f, ["real"] = 12.5d, ["money"] = 19.90m, ["yes"] = true, ["when"] = DateTime.UtcNow, ["id"] = Guid.NewGuid(),
            ["text"] = "caf\u00e9 \"quoted\"", ["list"] = new List<object> { 1, "two", 3.5d },
            ["nested"] = new Dictionary<string, object> { ["b"] = 2, ["a"] = "one" }
        }
    };

    private async Task<IHolon> SaveAsync(HolonManager manager, IHolon holon)
    {
        var saved = await manager.SaveHolonAsync(holon, _avatar, saveChildren: false);
        Assert.False(saved.IsError, saved.Message + " " + string.Join(" | ", saved.InnerMessages));
        return saved.Result;
    }

    private static async Task<IHolon> LoadAsync(HolonManager manager, Guid id)
    {
        var loaded = await manager.LoadHolonAsync(id, loadChildren: false);
        Assert.False(loaded.IsError, loaded.Message);
        return loaded.Result;
    }

    private static async Task<OChainVerification> VerifyAsync(HolonManager manager, Guid id)
    {
        var verified = await manager.VerifyOChainAsync(id);
        Assert.False(verified.IsError, verified.ErrorCode + " " + verified.Message);
        return verified.Result;
    }

    [Theory]
    [InlineData(ProviderType.MongoDBOASIS)]
    [InlineData(ProviderType.SQLLiteDBOASIS)]
    public async Task StampsSurviveStorageAndEverySaveContinuesTheHistory(ProviderType provider)
    {
        var manager = _stores.Manager(provider, On());
        var holon = New("history");
        await SaveAsync(manager, holon);
        var first = await VerifyAsync(manager, holon.Id);
        Assert.True(first.Status == OChainStatus.Verified, first.Message);
        Assert.Equal(1, first.Sequence);

        var loaded = await LoadAsync(manager, holon.Id);
        loaded.Description = "second";
        await SaveAsync(manager, loaded);
        // A caller that sends a fresh object without the stamp must not restart the history.
        var blind = New("history");
        blind.Id = holon.Id;
        await SaveAsync(manager, blind);

        var verified = await VerifyAsync(manager, holon.Id);
        Assert.True(verified.Status == OChainStatus.Verified, verified.Message);
        Assert.Equal(3, verified.Sequence);
        Assert.Equal(3, verified.CheckedVersions);
        Assert.Equal(0, verified.Forks);

        var current = await LoadAsync(manager, holon.Id);
        for (var version = current.Version; version > current.Version - 3; version--)
        {
            var proof = await manager.GetHolonProofAsync(holon.Id, version);
            Assert.False(proof.IsError, proof.ErrorCode + " " + proof.Message);
            Assert.True(OChainProofs.Verify(proof.Result));
            Assert.Equal(verified.Root, proof.Result.Root);
        }
    }

    [Theory]
    [InlineData(ProviderType.MongoDBOASIS)]
    [InlineData(ProviderType.SQLLiteDBOASIS)]
    public async Task OneTamperedChildIsFoundAndNamed(ProviderType provider)
    {
        var manager = _stores.Manager(provider, On());
        var root = New("root"); await SaveAsync(manager, root);
        var branch = New("branch", root.Id); await SaveAsync(manager, branch);
        var leaves = Enumerable.Range(0, 4).Select(index => New("leaf " + index, branch.Id)).ToArray();
        foreach (var leaf in leaves) await SaveAsync(manager, leaf);

        var clean = await VerifyAsync(manager, root.Id);
        Assert.True(clean.Status == OChainStatus.Verified, clean.Message);
        Assert.Equal(6, clean.CheckedHolons);
        var proof = await manager.GetHolonProofAsync(leaves[2].Id, rootHolonId: root.Id, includeContent: true);
        Assert.False(proof.IsError, proof.Message);
        Assert.True(OChainProofs.Verify(proof.Result));
        Assert.Equal(clean.Root, proof.Result.Root);

        await _stores.TamperAsync(provider, leaves[2].Id, leaves[2].Name, "tampered " + leaves[2].Id);
        var broken = await VerifyAsync(manager, root.Id);
        Assert.Equal(OChainStatus.Broken, broken.Status);
        Assert.Equal(leaves[2].Id, broken.FirstMismatch.HolonId);
        Assert.Equal(new[] { root.Id, branch.Id, leaves[2].Id }, broken.FirstMismatch.Path);
        Assert.Equal(OChainException.BrokenCode, (await manager.GetHolonProofAsync(leaves[2].Id)).ErrorCode);
    }

    [Theory]
    [InlineData(ProviderType.MongoDBOASIS, ProviderType.SQLLiteDBOASIS)]
    [InlineData(ProviderType.SQLLiteDBOASIS, ProviderType.MongoDBOASIS)]
    public async Task ABrokenReplicaIsSkippedAndRepairedFromTheGoodOne(ProviderType broken, ProviderType good)
    {
        var manager = _stores.Manager(broken, On(), both: true);
        var holon = New("replicated");
        var name = holon.Name;
        await SaveAsync(manager, holon);
        foreach (var type in new[] { broken, good })
        {
            var copy = await _stores.Provider(type).LoadHolonAsync(holon.Id, loadChildren: false);
            Assert.True(OChainStamper.Check(copy.Result) == OChainCheck.Intact, $"{type}: {copy.Message}");
        }

        await _stores.TamperAsync(broken, holon.Id, name, "tampered " + holon.Id);
        var read = await manager.LoadHolonAsync(holon.Id, loadChildren: false, providerType: broken);
        Assert.False(read.IsError, read.Message);
        Assert.Equal(name, read.Result.Name);
        Assert.DoesNotContain(read.InnerMessages, message => message.Contains(OChainException.ReplicaCode + "]"));

        var repaired = await _stores.Provider(broken).LoadHolonAsync(holon.Id, loadChildren: false);
        Assert.Equal(name, repaired.Result.Name);
        Assert.Equal(OChainCheck.Intact, OChainStamper.Check(repaired.Result));
        OChainStamp.TryRead(repaired.Result.MetaData, out var repairedStamp);
        OChainStamp.TryRead(read.Result.MetaData, out var goodStamp);
        Assert.Equal(goodStamp.Commitment, repairedStamp.Commitment);
        var history = await VerifyAsync(_stores.Manager(broken, On()), holon.Id);
        Assert.True(history.Status == OChainStatus.Verified, history.Message);
    }

    [Theory]
    [InlineData(ProviderType.MongoDBOASIS)]
    [InlineData(ProviderType.SQLLiteDBOASIS)]
    public async Task ATamperedHolonWithNoGoodCopyIsRefusedNotReturned(ProviderType provider)
    {
        var manager = _stores.Manager(provider, On());
        var holon = New("alone");
        await SaveAsync(manager, holon);
        await _stores.TamperAsync(provider, holon.Id, holon.Name, "tampered " + holon.Id);
        var read = await manager.LoadHolonAsync(holon.Id, loadChildren: false);
        Assert.True(read.IsError);
        var settings = On(); settings.VerifyReplicasOnRead = false;
        Assert.False((await _stores.Manager(provider, settings).LoadHolonAsync(holon.Id, loadChildren: false)).IsError);
    }

    [Theory]
    [InlineData(ProviderType.MongoDBOASIS)]
    [InlineData(ProviderType.SQLLiteDBOASIS)]
    public async Task NothingIsStampedWhenOffOrForCurrentOnlyHolonsAndASoftDeleteStaysIntact(ProviderType provider)
    {
        var plain = New("plain");
        await SaveAsync(_stores.Manager(provider, new OChainSettings { CoverAllHolons = true }), plain);
        var stored = await _stores.Provider(provider).LoadHolonAsync(plain.Id, loadChildren: false);
        Assert.Equal(OChainCheck.NoStamp, OChainStamper.Check(stored.Result));

        var manager = _stores.Manager(provider, On());
        var transient = New("transient");
        transient.MetaData["oasis_revision_history"] = "current-only";
        await SaveAsync(manager, transient);
        Assert.Equal(OChainStatus.Unprotected, (await VerifyAsync(manager, transient.Id)).Status);

        var parent = New("parent"); await SaveAsync(manager, parent);
        var deleted = New("deleted", parent.Id); await SaveAsync(manager, deleted);
        var removed = await manager.DeleteHolonAsync(deleted.Id, _avatar, softDelete: true);
        Assert.False(removed.IsError, removed.Message);
        var verified = await VerifyAsync(manager, parent.Id);
        Assert.True(verified.Status == OChainStatus.Verified, verified.Message);
        Assert.Equal(1, verified.CheckedHolons);
    }
}
