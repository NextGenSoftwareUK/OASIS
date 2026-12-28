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
        // The window index is created when the provider is activated on a node that has OCHAIN on.
        Mongo = new MongoDBOASIS(Uri, _database, new OASISDNA { OASIS = new NextGenSoftware.OASIS.API.DNA.OASIS
            { StorageProviders = new StorageProviderSettings(), OChain = new OChainSettings { Enabled = true } } });
        Sqlite = new SQLLiteDBOASIS(SqliteConnectionString) { IsVersionControlEnabled = true }; // MongoDB always keeps earlier versions.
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

    /// <summary>Removes a stored holon's stamp behind the provider's back.</summary>
    public async Task RemoveStampAsync(Guid id, string name)
    {
        var changed = await _client.GetDatabase(_database).GetCollection<BsonDocument>("Holon").UpdateOneAsync(Builders<BsonDocument>.Filter.Eq("Name", name),
            Builders<BsonDocument>.Update.Unset("MetaData." + OChainStamp.MetadataKey).Unset("MetaData." + OChainStamp.WindowKey));
        Assert.Equal(1, changed.ModifiedCount);
        Assert.Equal(OChainCheck.NoStamp, OChainStamper.Check((await Mongo.LoadHolonAsync(id, loadChildren: false)).Result));
    }

    /// <summary>Marks a stored holon as not deleted behind the provider's back.</summary>
    public async Task UndeleteAsync(string name)
    {
        var changed = await _client.GetDatabase(_database).GetCollection<BsonDocument>("Holon").UpdateOneAsync(Builders<BsonDocument>.Filter.Eq("Name", name),
            Builders<BsonDocument>.Update.Set("DeletedDate", DateTime.SpecifyKind(DateTime.MinValue, DateTimeKind.Utc))
                .Unset("DeletedDateExactUtcTicks")); // The provider itself refuses a date that contradicts its exact ticks.
        Assert.Equal(1, changed.ModifiedCount);
    }

    /// <summary>Marks a stored holon as deleted, or as keeping only its current version, behind the provider's back.</summary>
    public async Task HideAsync(ProviderType type, Guid id, string name, bool deleted)
    {
        var at = new DateTime(2026, 1, 1, 0, 0, 0, DateTimeKind.Utc);
        if (type == ProviderType.MongoDBOASIS)
        {
            var update = deleted ? Builders<BsonDocument>.Update.Set("DeletedDate", at).Unset("DeletedDateExactUtcTicks")
                : Builders<BsonDocument>.Update.Set("MetaData.oasis_revision_history", "current-only");
            Assert.Equal(1, (await _client.GetDatabase(_database).GetCollection<BsonDocument>("Holon").UpdateOneAsync(Builders<BsonDocument>.Filter.Eq("Name", name), update)).ModifiedCount);
            return;
        }
        await using var connection = new SqliteConnection(SqliteConnectionString);
        await connection.OpenAsync();
        await using var command = connection.CreateCommand();
        command.CommandText = (deleted ? "UPDATE Holon SET DeletedDate='2026-01-01 00:00:00'"
            : "UPDATE Holon SET MetaDataJson=json_set(MetaDataJson,'$.oasis_revision_history','current-only')") + " WHERE upper(Id)=upper($id)";
        command.Parameters.AddWithValue("$id", id.ToString());
        Assert.Equal(1, await command.ExecuteNonQueryAsync());
    }

    /// <summary>Makes one holon in SQLite impossible to read. The rest of the store still works.</summary>
    public async Task DamageSqliteAsync(Guid id)
    {
        await using var connection = new SqliteConnection(SqliteConnectionString);
        await connection.OpenAsync();
        await using var command = connection.CreateCommand();
        command.CommandText = "UPDATE Holon SET CreatedDate='damaged' WHERE upper(Id)=upper($id)";
        command.Parameters.AddWithValue("$id", id.ToString());
        Assert.Equal(1, await command.ExecuteNonQueryAsync());
    }

    /// <summary>Runs a read with the MongoDB profiler on and returns the plan and work of each find on the holons.</summary>
    public async Task<List<BsonDocument>> ProfileFindsAsync(Func<Task> read)
    {
        var database = _client.GetDatabase(_database);
        await database.RunCommandAsync<BsonDocument>(new BsonDocument("profile", 2));
        try { await read(); }
        finally { await database.RunCommandAsync<BsonDocument>(new BsonDocument("profile", 0)); }
        var found = await database.GetCollection<BsonDocument>("system.profile")
            .Find(new BsonDocument { { "ns", _database + ".Holon" }, { "op", new BsonDocument("$in", new BsonArray { "query", "command" }) } }).ToListAsync();
        await database.DropCollectionAsync("system.profile");
        return found;
    }

    public IOASISStorageProvider Provider(ProviderType type) => type == ProviderType.MongoDBOASIS ? Mongo : Sqlite;

    /// <summary>A manager whose primary is <paramref name="primary"/>; with <paramref name="both"/> it replicates to and fails over to the other.</summary>
    public HolonManager Manager(ProviderType primary, OChainSettings settings, bool both = false)
    {
        var dna = new OASISDNA { OASIS = new NextGenSoftware.OASIS.API.DNA.OASIS
            { HyperDriveMode = HyperDriveModes.V2, StorageProviders = new StorageProviderSettings(), OChain = settings } };
        dna.OASIS.SubscriptionConfig.PlanType = "Gold";
        var providers = new ProviderManager(null, dna)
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
            command.CommandText = "UPDATE Holon SET Name=$to WHERE upper(Id)=upper($id)";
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
        Assert.True(first.Status == OChainStatus.Consistent, first.Message);
        Assert.Equal(1, first.Sequence);

        var loaded = await LoadAsync(manager, holon.Id);
        loaded.Description = "second";
        await SaveAsync(manager, loaded);
        // A caller that sends a fresh object without the stamp must not restart the history.
        var blind = New("history");
        blind.Id = holon.Id;
        var stored = await LoadAsync(manager, holon.Id);
        blind.IsNewHolon = false; blind.Version = stored.Version; blind.VersionId = stored.VersionId;
        await SaveAsync(manager, blind);

        var verified = await VerifyAsync(manager, holon.Id);
        Assert.True(verified.Status == OChainStatus.Consistent, verified.Message);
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
        Assert.True(clean.Status == OChainStatus.Consistent, clean.Message);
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
    [InlineData(ProviderType.MongoDBOASIS)]
    [InlineData(ProviderType.SQLLiteDBOASIS)]
    public async Task ATreeAboveTheLimitIsRefusedAndNeverCutShort(ProviderType provider)
    {
        var manager = _stores.Manager(provider, On());
        var root = New("limited"); await SaveAsync(manager, root);
        var branch = New("branch", root.Id); await SaveAsync(manager, branch);
        for (var leaf = 0; leaf < 2; leaf++) await SaveAsync(manager, New("leaf " + leaf, branch.Id));

        OChainSettings Limit(int holons) { var settings = On(); settings.MaxSubtreeHolons = holons; return settings; }
        var whole = await VerifyAsync(_stores.Manager(provider, Limit(4)), root.Id);
        Assert.Equal(4, whole.CheckedHolons);
        foreach (var limit in new[] { 1, 2, 3 })
            Assert.Equal(OChainException.TooLargeCode, (await _stores.Manager(provider, Limit(limit)).VerifyOChainAsync(root.Id)).ErrorCode);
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
        var alone = _stores.Manager(broken, On());
        var history = await VerifyAsync(alone, holon.Id);
        Assert.True(history.Status == OChainStatus.Consistent, history.Message);

        // The broken record stays in the archive beside the repaired one, and neither blocks the history that follows.
        var next = await LoadAsync(alone, holon.Id);
        var repairedVersion = next.Version;
        next.Description = "after the repair";
        await SaveAsync(alone, next);
        history = await VerifyAsync(alone, holon.Id);
        Assert.True(history.Status == OChainStatus.Consistent, history.Message);
        Assert.Equal(2, history.Sequence);
        var proof = await alone.GetHolonProofAsync(holon.Id, repairedVersion);
        Assert.False(proof.IsError, proof.Message);
        Assert.True(OChainProofs.Verify(proof.Result));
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
        Assert.True(verified.Status == OChainStatus.Consistent, verified.Message);
        Assert.Equal(1, verified.CheckedHolons);
    }

    [Theory]
    [InlineData(ProviderType.MongoDBOASIS)]
    [InlineData(ProviderType.SQLLiteDBOASIS)]
    public async Task ADeletionIsPartOfTheHistoryOnBothDeletePaths(ProviderType provider)
    {
        var manager = _stores.Manager(provider, On());
        var ordinary = New("ordinary"); await SaveAsync(manager, ordinary);
        var removed = await manager.DeleteHolonAsync(ordinary.Id, _avatar, softDelete: true);
        Assert.False(removed.IsError, removed.Message);
        var conditional = New("conditional"); await SaveAsync(manager, conditional);
        // Here the provider marks the record deleted inside its own transaction.
        var checkedDelete = await manager.DeleteHolonAsync(await LoadAsync(manager, conditional.Id), _avatar, new CosmicWriteOptions(Guid.NewGuid()), softDelete: true, providerType: provider);
        Assert.False(checkedDelete.IsError, checkedDelete.ErrorCode + " " + checkedDelete.Message);
        foreach (var id in new[] { ordinary.Id, conditional.Id })
        {
            var stored = (await _stores.Provider(provider).LoadHolonAsync(id, loadChildren: false)).Result;
            Assert.NotNull(stored);
            Assert.NotEqual(DateTime.MinValue, stored.DeletedDate);
            Assert.Equal(OChainCheck.Intact, OChainStamper.Check(stored));
            Assert.True(OChainStamp.TryRead(stored.MetaData, out var stamp));
            Assert.Equal(2, stamp.Sequence);
        }
    }

    [Fact]
    public async Task AHolonBroughtBackInTheDatabaseIsBroken()
    {
        var manager = _stores.Manager(ProviderType.MongoDBOASIS, On());
        var holon = New("undeleted"); await SaveAsync(manager, holon);
        Assert.False((await manager.DeleteHolonAsync(holon.Id, _avatar, softDelete: true)).IsError);
        await _stores.UndeleteAsync(holon.Name);
        Assert.Equal(OChainStatus.Broken, (await VerifyAsync(manager, holon.Id)).Status);
    }

    [Fact]
    public async Task ARemovedStampIsSuspectForTheHolonAndForItsParent()
    {
        var manager = _stores.Manager(ProviderType.MongoDBOASIS, On());
        var parent = New("parent"); await SaveAsync(manager, parent);
        var child = New("child", parent.Id); await SaveAsync(manager, child);
        var loaded = await LoadAsync(manager, child.Id); loaded.Description = "second"; await SaveAsync(manager, loaded);
        await _stores.RemoveStampAsync(child.Id, child.Name);
        Assert.Equal(OChainStatus.Suspect, (await VerifyAsync(manager, child.Id)).Status);
        var above = await VerifyAsync(manager, parent.Id);
        Assert.Equal(OChainStatus.Suspect, above.Status);
        Assert.Equal(new[] { parent.Id, child.Id }, above.FirstMismatch.Path);
    }

    [Theory]
    [InlineData(ProviderType.MongoDBOASIS, true)]
    [InlineData(ProviderType.MongoDBOASIS, false)]
    [InlineData(ProviderType.SQLLiteDBOASIS, true)]
    [InlineData(ProviderType.SQLLiteDBOASIS, false)]
    public async Task AChildHiddenInTheDatabaseIsFoundFromItsParent(ProviderType provider, bool deleted)
    {
        var manager = _stores.Manager(provider, On());
        var parent = New("parent"); await SaveAsync(manager, parent);
        var child = New("child", parent.Id); await SaveAsync(manager, child);
        await _stores.HideAsync(provider, child.Id, child.Name, deleted);
        var found = await VerifyAsync(manager, parent.Id);
        Assert.Equal(OChainStatus.Broken, found.Status);
        Assert.Equal(new[] { parent.Id, child.Id }, found.FirstMismatch.Path);
    }

    [Theory]
    [InlineData(ProviderType.MongoDBOASIS)]
    [InlineData(ProviderType.SQLLiteDBOASIS)]
    public async Task ARepairNeverReplacesASaveMadeAfterTheBrokenRead(ProviderType provider)
    {
        var manager = _stores.Manager(provider, On());
        var holon = New("raced"); await SaveAsync(manager, holon);
        var good = (await _stores.Provider(provider).LoadHolonAsync(holon.Id, loadChildren: false)).Result;
        var newer = await LoadAsync(manager, holon.Id);
        await _stores.TamperAsync(provider, holon.Id, holon.Name, "tampered " + holon.Id);
        var broken = (await _stores.Provider(provider).LoadHolonAsync(holon.Id, loadChildren: false)).Result;
        newer.Name = "saved in between " + holon.Id;
        await SaveAsync(manager, newer);

        using (OChainRepair.Enter(broken))
        {
            var repair = await _stores.Provider(provider).SaveHolonAsync(good, saveChildren: false, recursive: false);
            Assert.True(repair.IsError, "The repair replaced a newer save.");
        }
        Assert.Equal(newer.Name, (await _stores.Provider(provider).LoadHolonAsync(holon.Id, loadChildren: false)).Result.Name);
    }

    [Theory]
    [InlineData(ProviderType.MongoDBOASIS, ProviderType.SQLLiteDBOASIS)]
    [InlineData(ProviderType.SQLLiteDBOASIS, ProviderType.MongoDBOASIS)]
    public async Task AProviderThatMissedSavesIsSuspectAndNotBroken(ProviderType down, ProviderType up)
    {
        var both = _stores.Manager(down, On(), both: true);
        var holon = New("switched"); await SaveAsync(both, holon);
        var alone = _stores.Manager(up, On()); // The other provider is down for two saves.
        IHolon current = await LoadAsync(alone, holon.Id);
        for (var save = 0; save < 2; save++) { current.Description = "while down " + save; await SaveAsync(alone, current); current = await LoadAsync(alone, holon.Id); }
        current.Description = "back again";
        await SaveAsync(both, current);

        var complete = await VerifyAsync(alone, holon.Id);
        Assert.True(complete.Status == OChainStatus.Consistent, complete.Message);
        var gap = await VerifyAsync(_stores.Manager(down, On()), holon.Id);
        Assert.True(gap.Status == OChainStatus.Suspect, gap.Status + " " + gap.Message);
        Assert.Contains("missing on this provider", gap.Message);
    }

    [Fact]
    public async Task ReplicasThatDifferAreReportedAndNeverHealed()
    {
        // The two stores are written apart, as after a split: same holon, same sequence, different content, both intact.
        var id = Guid.NewGuid();
        var names = new Dictionary<ProviderType, string>();
        foreach (var type in new[] { ProviderType.MongoDBOASIS, ProviderType.SQLLiteDBOASIS })
        {
            var holon = New("split"); holon.Id = id; names[type] = holon.Name;
            await SaveAsync(_stores.Manager(type, On()), holon);
        }
        var both = _stores.Manager(ProviderType.MongoDBOASIS, On(), both: true);
        var compared = await both.VerifyOChainAsync(id, includeReplicas: true);
        Assert.False(compared.IsError, compared.Message);
        Assert.Equal(OChainStatus.Conflict, compared.Result.Status);
        Assert.Equal(OChainReplicaState.Conflict, Assert.Single(compared.Result.Replicas).State);
        Assert.Null(compared.Result.TrustedProvider);

        // Tampering with one of them must not let the other, unrelated version overwrite it.
        await _stores.TamperAsync(ProviderType.MongoDBOASIS, id, names[ProviderType.MongoDBOASIS], "tampered " + id);
        var read = await both.LoadHolonAsync(id, loadChildren: false, providerType: ProviderType.MongoDBOASIS);
        Assert.False(read.IsError, read.Message);
        Assert.Contains(read.InnerMessages, message => message.Contains(OChainException.ConflictCode));
        Assert.Equal("tampered " + id, (await _stores.Mongo.LoadHolonAsync(id, loadChildren: false)).Result.Name);
    }

    [Fact]
    public async Task IdenticalReplicasCompareAsTheSame()
    {
        var both = _stores.Manager(ProviderType.MongoDBOASIS, On(), both: true);
        var holon = New("same"); await SaveAsync(both, holon);
        var compared = await both.VerifyOChainAsync(holon.Id, includeReplicas: true);
        Assert.Equal(OChainStatus.Consistent, compared.Result.Status);
        Assert.Equal(OChainReplicaState.Same, Assert.Single(compared.Result.Replicas).State);
    }

    [Fact]
    public async Task ReplicasStayTheSameAfterASoftDelete()
    {
        // A salt is random, so a replica that stamped the deletion itself would look like a different version.
        var both = _stores.Manager(ProviderType.MongoDBOASIS, On(), both: true);
        var holon = New("deleted on both"); await SaveAsync(both, holon);
        var removed = await both.DeleteHolonAsync(holon.Id, _avatar, softDelete: true);
        Assert.False(removed.IsError, removed.Message);
        foreach (var type in new[] { ProviderType.MongoDBOASIS, ProviderType.SQLLiteDBOASIS })
            Assert.NotEqual(DateTime.MinValue, (await _stores.Provider(type).LoadHolonAsync(holon.Id, loadChildren: false)).Result.DeletedDate);
        var compared = await both.VerifyOChainAsync(holon.Id, includeReplicas: true);
        Assert.False(compared.IsError, compared.Message);
        Assert.Equal(OChainStatus.Consistent, compared.Result.Status);
        Assert.Equal(2, compared.Result.Sequence);
        Assert.Equal(OChainReplicaState.Same, Assert.Single(compared.Result.Replicas).State);
    }

    [Fact]
    public async Task TheHourlyLookupUsesTheWindowIndex()
    {
        // Unstamped holons must cost the lookup nothing.
        var off = _stores.Manager(ProviderType.MongoDBOASIS, new OChainSettings());
        for (var index = 0; index < 50; index++) await SaveAsync(off, New("unstamped"));
        var holon = New("window"); await SaveAsync(_stores.Manager(ProviderType.MongoDBOASIS, On()), holon);
        var stored = (await _stores.Mongo.LoadHolonAsync(holon.Id, loadChildren: false)).Result;
        var window = (string)stored.MetaData[OChainStamp.WindowKey];
        var found = new List<IHolon>();
        var finds = await _stores.ProfileFindsAsync(async () =>
        {
            var loaded = await _stores.Mongo.LoadHolonsByMetaDataAsync(OChainStamp.WindowKey, window, HolonType.All, loadChildren: false);
            Assert.False(loaded.IsError, loaded.Message);
            found.AddRange(loaded.Result);
        });
        Assert.Contains(found, item => item.Id == holon.Id);
        var lookup = Assert.Single(finds, item => item.ToJson().Contains(OChainStamp.WindowKey));
        Assert.Contains("IXSCAN", lookup["planSummary"].AsString);
        Assert.Contains(OChainStamp.WindowKey, lookup["planSummary"].AsString);
        // Every document read carries this hour's stamp, so the work follows the changes and not the size of the collection.
        Assert.True(lookup["docsExamined"].ToInt64() <= lookup["keysExamined"].ToInt64(), lookup.ToJson());
        Assert.True(lookup["docsExamined"].ToInt64() < 50 + found.Count, lookup.ToJson());
    }

    [Theory]
    [InlineData(ProviderType.MongoDBOASIS)]
    [InlineData(ProviderType.SQLLiteDBOASIS)]
    public async Task AnHoursStampsAreListedOnceEachWithDeletedHolonsAndNothingElse(ProviderType type)
    {
        var manager = _stores.Manager(type, On());
        var kept = await SaveAsync(manager, New("kept"));
        var changed = await SaveAsync(manager, New("changed"));
        changed.Description = "second version";
        changed = await SaveAsync(manager, changed);
        var deleted = await SaveAsync(manager, New("deleted"));
        Assert.False((await manager.DeleteHolonAsync(deleted.Id, _avatar)).IsError);
        var plain = New("plain");
        await SaveAsync(_stores.Manager(type, new OChainSettings()), plain);

        OChainStamp.TryRead((await LoadAsync(manager, kept.Id)).MetaData, out var keptStamp);
        OChainStamp.TryRead((await LoadAsync(manager, changed.Id)).MetaData, out var changedStamp);
        var source = Assert.IsAssignableFrom<IOChainWindowStorageProvider>(_stores.Provider(type));
        var listed = new List<string>();
        foreach (var window in new[] { keptStamp.Window, OChainAnchor.WindowOf(DateTime.UtcNow) }.Distinct()) // The hour may turn during the test.
        {
            var page = await source.ListOChainStampsAsync(window);
            Assert.False(page.IsError, page.Message);
            listed.AddRange(page.Result);
        }
        var commitments = listed.Select(text => { OChainStamp.TryRead(new Dictionary<string, object> { [OChainStamp.MetadataKey] = text }, out var stamp); return OChainHash.Hex(stamp.Commitment); }).ToList();
        Assert.Single(commitments, OChainHash.Hex(keptStamp.Commitment));
        Assert.Single(commitments, OChainHash.Hex(changedStamp.Commitment));
        Assert.Equal(3, changedStamp.Sequence + keptStamp.Sequence);
        var stored = (await _stores.Provider(type).LoadHolonAsync(deleted.Id, loadChildren: false)).Result;
        if (stored != null && OChainStamp.TryRead(stored.MetaData, out var deletedStamp)) Assert.Contains(OChainHash.Hex(deletedStamp.Commitment), commitments);
        Assert.Empty((await source.ListOChainStampsAsync("1999010100")).Result);
    }

    [Theory]
    [InlineData(ProviderType.MongoDBOASIS)]
    [InlineData(ProviderType.SQLLiteDBOASIS)]
    public async Task AnchoringThatIsOffOrHasNoChainRefusesAndAPlantedAnchorIsRefused(ProviderType type)
    {
        var manager = _stores.Manager(type, On());
        var holon = await SaveAsync(manager, New("not anchored"));
        Assert.Equal(OChainException.AnchoringOffCode, (await manager.AnchorHolonAsync(holon.Id, _avatar)).ErrorCode);
        Assert.Equal(OChainException.AnchoringOffCode, (await manager.AnchorFinishedWindowsAsync(_avatar)).ErrorCode);
        Assert.Equal(OChainException.NotAnchoredCode, (await manager.GetHolonAnchorProofAsync(holon.Id)).ErrorCode);
        var planted = New("planted");
        planted.MetaData["oasis_ochain_record"] = "anchor";
        planted.MetaData["oasis_ochain_anchor"] = "{}";
        Assert.True((await manager.SaveHolonAsync(planted, _avatar, saveChildren: false)).IsError);
        var squatter = New("in the way");
        squatter.Id = OChainAnchor.IdFor(OChainAnchor.WindowOf(DateTime.UtcNow.AddHours(1)), 0);
        Assert.True((await manager.SaveHolonAsync(squatter, _avatar, saveChildren: false)).IsError);
        Assert.Null((await _stores.Provider(type).LoadHolonAsync(squatter.Id, loadChildren: false)).Result);
    }

    [Theory]
    [InlineData(ProviderType.MongoDBOASIS)]
    [InlineData(ProviderType.SQLLiteDBOASIS)]
    public async Task AnAnchorIsSavedOnlyOverTheCopyThatWasRead(ProviderType type)
    {
        var manager = _stores.Manager(type, On());
        var anchor = OChainAnchor.Create(OChainAnchor.IdFor("test:" + Guid.NewGuid().ToString("N"), 0), null, 0, 1,
            new[] { OChainHash.Sha256(new byte[] { 1 }) }, new[] { "SolanaOASIS" }, DateTime.UtcNow);
        var record = New("anchor");
        record.Id = anchor.Id;
        record.MetaData["oasis_ochain_record"] = "anchor";
        record.MetaData["oasis_ochain_anchor"] = Newtonsoft.Json.JsonConvert.SerializeObject(anchor);
        using (SystemHolonWrites.Enter())
        {
            var created = await manager.SaveHolonAsync(record, _avatar, saveChildren: false);
            Assert.False(created.IsError, created.Message);
        }
        var mine = await manager.ReadAnchorForWriteAsync(anchor.Id, _avatar);
        var theirs = await manager.ReadAnchorForWriteAsync(anchor.Id, _avatar);
        anchor.Chains[0].Attempts = 1;
        Assert.NotNull(await manager.UpdateAnchorAsync(theirs.Authority, theirs.Holon, anchor, _avatar));

        // This node read the record before the other one took it, so it must not get the lease.
        anchor.Chains[0].Attempts = 7;
        Assert.Null(await manager.UpdateAnchorAsync(mine.Authority, mine.Holon, anchor, _avatar));

        // A copy without this store's revision, as a replica returns it, is refused instead of written over the stored one.
        var copy = await manager.ReadAnchorForWriteAsync(anchor.Id, _avatar);
        copy.Holon.ProviderMetaData.Remove(copy.Authority);
        var refused = await Assert.ThrowsAsync<InvalidOperationException>(() => manager.UpdateAnchorAsync(copy.Authority, copy.Holon, anchor, _avatar));
        Assert.Contains(HolonManager.SystemRecordRevisionMissingErrorCode, refused.Message);

        var stored = await manager.ReadAnchorForWriteAsync(anchor.Id, _avatar);
        Assert.Contains("\"Attempts\":1", stored.Holon.MetaData["oasis_ochain_anchor"].ToString());
    }

    [Theory]
    [InlineData(ProviderType.MongoDBOASIS)]
    [InlineData(ProviderType.SQLLiteDBOASIS)]
    public async Task EverySendOfTheLastDayIsCountedInAFewReads(ProviderType type)
    {
        var manager = _stores.Manager(type, On());
        var now = DateTime.UtcNow;
        async Task StoreAsync(Guid id, string? window, int part, int parts, DateTime sentAt)
        {
            var anchor = OChainAnchor.Create(id, window, part, parts, new[] { OChainHash.Sha256(id.ToByteArray()) }, new[] { "SolanaOASIS" }, now);
            anchor.Chains[0].Sends.Add(new OChainAnchorSend { At = sentAt, Fee = 0.5m });
            var record = New("counted anchor");
            record.Id = id;
            record.MetaData["oasis_ochain_record"] = "anchor";
            record.MetaData["oasis_ochain_anchor"] = Newtonsoft.Json.JsonConvert.SerializeObject(anchor);
            using (SystemHolonWrites.Enter())
            {
                var created = await manager.SaveHolonAsync(record, _avatar, saveChildren: false);
                Assert.False(created.IsError, created.Message);
            }
        }
        // More on-demand anchors than one read asks for, one of them sent too long ago to count.
        for (var number = 0; number < 18; number++) await StoreAsync(OChainAnchor.IdForDemand(now, number), null, 0, 1, number == 0 ? now.AddHours(-25) : now);
        // An hour of three parts, with the second one gone. The third is still counted.
        var hour = OChainAnchor.WindowOf(now.AddHours(-3));
        await StoreAsync(OChainAnchor.IdFor(hour, 0), hour, 0, 3, now);
        await StoreAsync(OChainAnchor.IdFor(hour, 2), hour, 2, 3, now);

        var settings = new OChainAnchoringSettings();
        (int Transactions, decimal Fees) counted = default;
        if (type == ProviderType.MongoDBOASIS)
        {
            var finds = await _stores.ProfileFindsAsync(async () => counted = await manager.CountSendsAsync(settings, _avatar, "SolanaOASIS"));
            Assert.InRange(finds.Count, 1, 3); // The usual records, the later parts, and the next numbers of the busy day.
        }
        else counted = await manager.CountSendsAsync(settings, _avatar, "SolanaOASIS");
        Assert.Equal((19, 9.5m), counted);
        Assert.Equal((19, 0m), await manager.CountSendsAsync(settings, _avatar, "EthereumOASIS"));

        // Reading the hour itself names the part that is gone, and gives all parts in order once it is back.
        var broken = await manager.GetOChainAnchorsAsync(hour);
        Assert.Equal(OChainException.BrokenCode, broken.ErrorCode);
        Assert.Contains("Part 1 ", broken.Message);
        await StoreAsync(OChainAnchor.IdFor(hour, 1), hour, 1, 3, now);
        var whole = await manager.GetOChainAnchorsAsync(hour);
        Assert.False(whole.IsError, whole.Message);
        Assert.Equal(new[] { 0, 1, 2 }, whole.Result.Select(anchor => anchor.Part));
    }

    [Fact]
    public async Task TheDailyLimitIsNeverCountedFromAReplica()
    {
        var stores = new OChainStores(); // Its own stores: an unreadable record stops every count.
        await stores.InitializeAsync();
        try
        {
            var on = On();
            on.Anchoring = new OChainAnchoringSettings { Enabled = true, Providers = { "SolanaOASIS" } };
            var both = stores.Manager(ProviderType.SQLLiteDBOASIS, on, both: true);
            var root = await SaveAsync(both, New("to anchor"));
            var now = DateTime.UtcNow;
            var id = OChainAnchor.IdForDemand(now, 0);
            async Task StoreAsync(ProviderType type, int sends)
            {
                var anchor = OChainAnchor.Create(id, null, 0, 1, new[] { OChainHash.Sha256(id.ToByteArray()) }, new[] { "SolanaOASIS" }, now);
                for (var send = 0; send < sends; send++) anchor.Chains[0].Sends.Add(new OChainAnchorSend { At = now });
                var record = New("counted anchor");
                record.Id = id;
                record.MetaData["oasis_ochain_record"] = "anchor";
                record.MetaData["oasis_ochain_anchor"] = Newtonsoft.Json.JsonConvert.SerializeObject(anchor);
                using (SystemHolonWrites.Enter()) await SaveAsync(stores.Manager(type, On()), record);
            }
            await StoreAsync(ProviderType.SQLLiteDBOASIS, 2);
            await StoreAsync(ProviderType.MongoDBOASIS, 0); // The replica missed both sends.
            Assert.Equal(2, (await both.CountSendsAsync(on.Anchoring, _avatar)).Transactions);

            await stores.DamageSqliteAsync(id);
            // An ordinary read is answered by the replica, without the sends. The count must not be.
            var ordinary = await both.LoadHolonsByIdsAsync(new[] { id }, Guid.Empty, systemRead: true);
            Assert.False(ordinary.IsError, ordinary.Message);
            Assert.DoesNotContain("\"At\"", Assert.Single(ordinary.Result.Holons).MetaData["oasis_ochain_anchor"].ToString());
            await Assert.ThrowsAsync<InvalidOperationException>(() => both.CountSendsAsync(on.Anchoring, _avatar));

            var refused = await both.AnchorHolonAsync(root.Id, _avatar);
            Assert.True(refused.IsError);
            Assert.Contains("nothing was sent", refused.Message);
            foreach (var type in new[] { ProviderType.MongoDBOASIS, ProviderType.SQLLiteDBOASIS })
                Assert.Null((await stores.Provider(type).LoadHolonAsync(OChainAnchor.IdForDemand(now, 1), loadChildren: false)).Result);
        }
        finally { await stores.DisposeAsync(); }
    }

    [Theory]
    [InlineData(ProviderType.MongoDBOASIS)]
    [InlineData(ProviderType.SQLLiteDBOASIS)]
    public async Task ADeletedAnchorRecordStillCounts(ProviderType type)
    {
        var stores = new OChainStores(); // Its own stores: the count covers every anchor of the day.
        await stores.InitializeAsync();
        try
        {
            var manager = stores.Manager(type, On());
            var now = DateTime.UtcNow;
            using (SystemHolonWrites.Enter())
            {
                for (var number = 0; number < 3; number++)
                {
                    var id = OChainAnchor.IdForDemand(now, number);
                    var anchor = OChainAnchor.Create(id, null, 0, 1, new[] { OChainHash.Sha256(id.ToByteArray()) }, new[] { "SolanaOASIS" }, now);
                    anchor.Chains[0].Sends.Add(new OChainAnchorSend { At = now, Fee = 0.5m });
                    var record = New("counted anchor");
                    record.Id = id;
                    record.MetaData["oasis_ochain_record"] = "anchor";
                    record.MetaData["oasis_ochain_anchor"] = Newtonsoft.Json.JsonConvert.SerializeObject(anchor);
                    await SaveAsync(manager, record);
                }
                // The first of the three: the count stops at the first number it cannot find.
                var deleted = await manager.DeleteHolonAsync(OChainAnchor.IdForDemand(now, 0), _avatar);
                Assert.False(deleted.IsError, deleted.Message);
            }
            var stored = await stores.Provider(type).LoadHolonAsync(OChainAnchor.IdForDemand(now, 0), loadChildren: false);
            Assert.NotEqual(DateTime.MinValue, stored.Result.DeletedDate);

            Assert.Equal((3, 1.5m), await manager.CountSendsAsync(new OChainAnchoringSettings(), _avatar, "SolanaOASIS"));
        }
        finally { await stores.DisposeAsync(); }
    }

    [Theory]
    [InlineData(ProviderType.MongoDBOASIS)]
    [InlineData(ProviderType.SQLLiteDBOASIS)]
    public async Task ALongHistoryIsReadWithinTheProvidersLimit(ProviderType type)
    {
        var manager = _stores.Manager(type, On());
        var holon = await SaveAsync(manager, New("many versions"));
        for (var version = 2; version <= 5; version++) { holon.Description = "version " + version; holon = await SaveAsync(manager, holon); }
        var verified = await VerifyAsync(manager, holon.Id);
        Assert.Equal(OChainStatus.Consistent, verified.Status);
        Assert.Equal(5, verified.CheckedVersions);
        Assert.Equal(1, verified.HistoryStartsAtSequence);
    }
}
