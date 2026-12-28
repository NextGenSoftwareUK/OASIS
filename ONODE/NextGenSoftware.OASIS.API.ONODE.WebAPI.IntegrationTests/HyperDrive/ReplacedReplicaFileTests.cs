using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using MongoDB.Bson;
using MongoDB.Driver;
using NextGenSoftware.OASIS.API.Core.Enums;
using NextGenSoftware.OASIS.API.Core.Holons;
using NextGenSoftware.OASIS.API.Core.Managers;
using NextGenSoftware.OASIS.API.DNA;
using NextGenSoftware.OASIS.API.ONODE.WebAPI.Services.HyperDrive;
using NextGenSoftware.OASIS.API.Providers.MongoDBOASIS;
using NextGenSoftware.OASIS.API.Providers.SQLLiteDBOASIS;
using Xunit;

namespace NextGenSoftware.OASIS.API.ONODE.WebAPI.IntegrationTests.HyperDrive;

/// <summary>A replica file that is gone and replaced by another, as a redeploy with no disk does.</summary>
[Collection("replica-mongo")]
public sealed class ReplacedReplicaFileTests
{
    [Theory]
    [Trait("Category", "Outage")]
    [InlineData("host-a", "host-b", true)]
    [InlineData("", "", true)]
    [InlineData("shared", "shared", false)]
    public async Task AHostOffForDaysCatchesUpWithEveryWrite(string offId, string busyId, bool single)
    {
        using var world = await World.StartAsync();
        var off = await world.OpenAsync("off.db");
        var busy = await world.OpenAsync("busy.db");
        await world.Pass(off.Host, host: offId, single: single);
        await world.Pass(busy.Host, host: busyId, single: single);
        var records = new List<Holon> { await world.Save(busy.Host, "before the host is switched off") };
        await world.Pass(off.Host, host: offId, single: single);
        await world.Pass(busy.Host, host: busyId, single: single);

        records.Add(await world.Save(busy.Host, "while it is off"));
        world.Clock.UtcNow += TimeSpan.FromDays(3);
        await world.Pass(busy.Host, host: busyId, single: single);
        records.Add(await world.Save(busy.Host, "days later"));
        await world.Pass(busy.Host, host: busyId, single: single);

        for (var pass = 0; pass < 3; pass++) await world.Pass(off.Host, host: offId, single: single);
        foreach (var record in records)
            Assert.Equal(record.Name, await World.Name(off.File, record.Id));
        Assert.Equal(0, await world.Approvals.CountDocumentsAsync(new BsonDocument("Retired", true)));
    }

    [Theory]
    [Trait("Category", "Outage")]
    [InlineData("node", true, 1)]
    [InlineData("node", false, 0)]
    [InlineData("", true, 0)]
    public async Task AFreshFileAtTheSamePathTakesNewWrites(string hostId, bool single, int retired)
    {
        using var world = await World.StartAsync();
        var first = await world.OpenAsync("replica.db");
        await world.Pass(first.Host, host: hostId, single: single);
        var delivered = await world.Save(first.Host, "delivered to the old file");
        await world.Pass(first.Host, host: hostId, single: single);
        Assert.Equal(delivered.Name, await World.Name(first.File, delivered.Id));
        var queued = await world.Save(first.Host, "queued for the old file");
        var old = await world.Unfinished();

        await world.RemoveAsync(first.File, "replica.db");
        var second = await world.OpenAsync("replica.db");
        await world.Pass(second.Host, host: hostId, single: single);
        var written = await world.Save(second.Host, "written to the new file");
        await world.Pass(second.Host, host: hostId, single: single);

        Assert.Equal(written.Name, await World.Name(second.File, written.Id));
        Assert.Null(await World.Name(second.File, queued.Id));
        Assert.Equal(2, await world.Approvals.CountDocumentsAsync(new BsonDocument()));
        await world.AssertUntouched(old);

        // Retired only where a single-instance host with an id enrolled the new file in place of the old one.
        world.Clock.UtcNow += TimeSpan.FromDays(2);
        await world.Pass(second.Host, host: hostId, single: single);
        Assert.Equal(retired, await world.Approvals.CountDocumentsAsync(new BsonDocument("Retired", true)));
    }

    [Fact]
    [Trait("Category", "Outage")]
    public async Task AnUpgradedApprovalForAMissingFileIsKeptAndTheNewFileIsRefilled()
    {
        using var world = await World.StartAsync();
        var first = await world.OpenAsync("old.db");
        await world.Pass(first.Host);
        var records = new List<Holon> { await world.Save(first.Host, "delivered to the old file") };
        await world.Pass(first.Host);
        records.Add(await world.Save(first.Host, "held for the old file"));
        records.Add(await world.Save(first.Host, "waiting behind the held one"));

        // The state an upgraded source holds: an approval with no file in its key, and a held head.
        var approval = await world.Approvals.Find(new BsonDocument()).SingleAsync();
        var suffixed = approval["_id"].AsString;
        var legacy = suffixed.Substring(0, suffixed.LastIndexOf(':'));
        await world.Approvals.DeleteOneAsync(new BsonDocument("_id", suffixed));
        await world.Approvals.InsertOneAsync(new BsonDocument { { "_id", legacy },
            { "RecordJson", approval["RecordJson"] }, { "RecordDigest", approval["RecordDigest"] } });
        var head = await world.Rows.Find(new BsonDocument("DeliveryState", "Pending"))
            .Sort(new BsonDocument("Sequence", 1)).FirstAsync();
        await world.Rows.UpdateOneAsync(new BsonDocument("_id", head["_id"]), new BsonDocument("$set", new BsonDocument
            { { "DeliveryState", "ReconciliationRequired" }, { "AttemptCount", 1 },
              { "LastErrorCode", "COSMIC_REPLICA_STORAGE_BINDING_MISMATCH" } }));
        var old = await world.Unfinished();
        var oldTarget = head["TargetId"].AsString;
        await world.RemoveAsync(first.File, "old.db");

        var second = await world.OpenAsync("new.db");
        records.Add(await world.Save(second.Host, "written before the new file is approved"));
        await world.Pass(second.Host, refill: true);
        records.Add(await world.Save(second.Host, "written after the new file is approved"));
        for (var pass = 0; pass < 20 && !await World.IsComplete(second.File, world); pass++)
            await world.Pass(second.Host, refill: true);
        await world.Pass(second.Host, refill: true);
        Assert.True(await World.IsComplete(second.File, world), "The new file did not become complete.");
        foreach (var record in records)
            Assert.Equal(record.Name, await World.Name(second.File, record.Id));
        await world.AssertUntouched(old);

        // Nothing shows which host the old approval belonged to, so it is never retired: writes keep queueing for it.
        world.Clock.UtcNow += TimeSpan.FromDays(3);
        await world.Pass(second.Host);
        Assert.Equal(0, await world.Approvals.CountDocumentsAsync(new BsonDocument("_id", legacy)));
        Assert.NotEqual(true, (await world.Approvals.Find(new BsonDocument("_id", suffixed)).SingleAsync())
            .GetValue("Retired", false).ToBoolean());
        var queuedForOld = await world.Rows.CountDocumentsAsync(new BsonDocument("TargetId", oldTarget));
        var after = await world.Save(second.Host, "written days later");
        await world.Pass(second.Host);
        Assert.Equal(after.Name, await World.Name(second.File, after.Id));
        Assert.Equal(queuedForOld + 1, await world.Rows.CountDocumentsAsync(new BsonDocument("TargetId", oldTarget)));
        await world.AssertUntouched(old);
    }

    [Fact]
    [Trait("Category", "Outage")]
    public async Task AnOperatorRetiresOneApprovalAndEveryDeliveryIsKept()
    {
        using var world = await World.StartAsync();
        var gone = await world.OpenAsync("gone.db");
        await world.Pass(gone.Host);
        await world.Save(gone.Host, "first for the gone file");
        var target = (await world.Rows.Find(new BsonDocument()).SingleAsync())["TargetId"].AsString;
        var live = await world.OpenAsync("live.db");
        await world.Pass(live.Host);
        await world.Save(live.Host, "held for the gone file");
        await world.Save(live.Host, "waiting for the gone file");

        var goneId = await world.ApprovalId(gone.File);
        var liveId = await world.ApprovalId(live.File);
        var approval = await world.Approvals.Find(new BsonDocument("_id", goneId)).SingleAsync();
        var legacy = goneId.Substring(0, goneId.LastIndexOf(':'));
        await world.Approvals.DeleteOneAsync(new BsonDocument("_id", goneId));
        await world.Approvals.InsertOneAsync(new BsonDocument { { "_id", legacy },
            { "RecordJson", approval["RecordJson"] }, { "RecordDigest", approval["RecordDigest"] } });
        var head = await world.Rows.Find(new BsonDocument("TargetId", target)).Sort(new BsonDocument("Sequence", 1)).FirstAsync();
        await world.Rows.UpdateOneAsync(new BsonDocument("_id", head["_id"]), new BsonDocument("$set", new BsonDocument
            { { "DeliveryState", "ReconciliationRequired" }, { "AttemptCount", 1 },
              { "LastErrorCode", "COSMIC_REPLICA_STORAGE_BINDING_MISMATCH" } }));
        var rows = await world.Rows.Find(new BsonDocument("TargetId", target)).ToListAsync();

        var listed = (await world.Mongo.ReadReplicaFileApprovalsAsync()).Single(value => value.Id == legacy);
        Assert.Equal((2L, 1L, false), (listed.Pending, listed.Held, listed.Retired));
        await Assert.ThrowsAsync<InvalidOperationException>(
            () => world.Mongo.RetireReplicaFileAsync(liveId, Guid.NewGuid(), DateTime.UtcNow));
        var operatorId = Guid.NewGuid();
        Assert.Equal(goneId, (await world.Mongo.RetireReplicaFileAsync(legacy, operatorId, DateTime.UtcNow)).Id);

        var retired = await world.Approvals.Find(new BsonDocument("_id", goneId)).SingleAsync();
        Assert.True(retired["Retired"].ToBoolean());
        Assert.Equal(operatorId.ToString("D"), retired["OperatorRetirement"]["OperatorId"].AsString);
        Assert.Equal(0, await world.Approvals.CountDocumentsAsync(new BsonDocument("_id", legacy)));
        await world.AssertUntouched(rows);
        var queued = await world.Rows.CountDocumentsAsync(new BsonDocument("TargetId", target));
        var after = await world.Save(live.Host, "written after the retirement");
        await world.Pass(live.Host);
        Assert.Equal(after.Name, await World.Name(live.File, after.Id));
        Assert.Equal(queued, await world.Rows.CountDocumentsAsync(new BsonDocument("TargetId", target)));
        await Assert.ThrowsAsync<InvalidOperationException>(
            () => world.Mongo.RetireReplicaFileAsync(goneId, operatorId, DateTime.UtcNow));
    }

    /// <summary>One MongoDB database and the SQLite files of the hosts that use it, with replica settings at their defaults.</summary>
    private sealed class World : IDisposable
    {
        private readonly string _uri;
        private readonly string _database = "replaced_" + Guid.NewGuid().ToString("N");
        private readonly DirectoryInfo _folder = Directory.CreateTempSubdirectory("replaced-");
        private readonly List<SQLLiteDBOASIS> _files = new();
        private readonly Guid _actor = Guid.NewGuid();
        private readonly MongoDBOASIS _mongo;
        private readonly OASISDNA _dna = new() { OASIS = new NextGenSoftware.OASIS.API.DNA.OASIS
            { HyperDriveMode = HyperDriveModes.V2, StorageProviders = new StorageProviderSettings(),
              OASISHyperDriveConfig = new NextGenSoftware.OASIS.API.Core.Configuration.OASISHyperDriveConfig() } };

        private World(string uri)
        {
            _uri = uri;
            _mongo = new MongoDBOASIS(uri, _database);
        }

        public static async Task<World> StartAsync()
        {
            var world = new World(Environment.GetEnvironmentVariable("OASIS_OUTAGE_MONGO")
                ?? throw new InvalidOperationException("OASIS_OUTAGE_MONGO must name a disposable MongoDB replica set."));
            Assert.False((await world._mongo.ActivateProviderAsync()).IsError);
            NextGenSoftware.OASIS.API.Core.OASISRequestContext.CurrentAvatarId = world._actor;
            return world;
        }

        public MongoDBOASIS Mongo => _mongo;

        public async Task<string> ApprovalId(SQLLiteDBOASIS file)
        {
            var fingerprint = (await file.CaptureStorageIdentityAsync()).Result.BindingFingerprint;
            return (await Approvals.Find(new BsonDocument("_id", new BsonDocument("$regex", fingerprint + "$")))
                .SingleAsync())["_id"].AsString;
        }

        private IMongoCollection<BsonDocument> Collection(string name)
            => new MongoClient(_uri).GetDatabase(_database).GetCollection<BsonDocument>(name);
        public IMongoCollection<BsonDocument> Approvals => Collection("CosmicDestinationBinding");
        public IMongoCollection<BsonDocument> Rows => Collection("CosmicHolonOutbox");

        public async Task<(SQLLiteDBOASIS File, ProviderManager Host)> OpenAsync(string name)
        {
            var file = new SQLLiteDBOASIS($"Data Source={Path.Combine(_folder.FullName, name)};Pooling=False");
            Assert.False((await file.ActivateProviderAsync()).IsError);
            _files.Add(file);
            var host = new ProviderManager(null, _dna);
            host.RegisterProvider(_mongo);
            host.RegisterProvider(file);
            var both = new[] { _mongo.ProviderType, file.ProviderType };
            host.IsAutoFailOverEnabled = true;
            host.IsAutoReplicationEnabled = true;
            host.IsAutoLoadBalanceEnabled = false;
            Assert.False(host.SetAndReplaceAutoFailOverListForProviders(both.ToList()).IsError);
            Assert.False(host.SetAndReplaceAutoReplicationListForProviders(both.ToList()).IsError);
            return (file, host);
        }

        public async Task RemoveAsync(SQLLiteDBOASIS file, string name)
        {
            await file.DeActivateProviderAsync();
            _files.Remove(file);
            System.IO.File.Delete(Path.Combine(_folder.FullName, name));
        }

        public MovableClock Clock { get; } = new() { UtcNow = DateTime.UtcNow };

        public async Task Pass(ProviderManager manager, bool refill = false, string host = "node", bool single = false)
        {
            using var worker = new HolonReplicationDeliveryHostedService(
                new ConsoleWarningLogger<HolonReplicationDeliveryHostedService>(), () => manager, () => true, () => 1);
            worker.HostInstanceId = () => host;
            worker.Clock = Clock;
            worker.RefillSettings = () => new NextGenSoftware.OASIS.API.Core.Configuration.OASISHyperDriveConfig
                { ReplicaRefillEnabled = refill, ReplicaRefillRecordsPerSecond = 10, ReplicaRefillRetrySeconds = 1,
                  ReplicaFileSingleInstanceHost = single };
            await worker.DeliverAsync(CancellationToken.None);
            await worker.RefillIdleAsync();
        }

        public async Task<Holon> Save(ProviderManager host, string name)
        {
            var holon = new Holon { Name = name };
            var saved = await new HolonManager(_mongo, _dna, host).SaveHolonAsync(holon, _actor);
            Assert.False(saved.IsError, saved.Message);
            return holon;
        }

        public static async Task<string> Name(SQLLiteDBOASIS file, Guid id)
            => (await file.LoadHolonAsync(id, loadChildren: false)).Result?.Name;

        public static async Task<bool> IsComplete(SQLLiteDBOASIS file, World world)
            => (await file.ReadCaughtUpMarkAsync(world._mongo.ProviderType.Value)).Result?.Unfinished.IsComplete == true;

        /// <summary>The deliveries not completed, all of them for the first file at the time this is called.</summary>
        public Task<List<BsonDocument>> Unfinished()
            => Rows.Find(new BsonDocument("DeliveryState", new BsonDocument("$ne", "Completed"))).ToListAsync();

        public async Task AssertUntouched(List<BsonDocument> old)
        {
            Assert.NotEmpty(old);
            foreach (var row in old)
                Assert.Equal(row, await Rows.Find(new BsonDocument("_id", row["_id"])).SingleOrDefaultAsync());
        }

        public void Dispose()
        {
            foreach (var file in _files) file.DeActivateProviderAsync().GetAwaiter().GetResult();
            _folder.Delete(true);
            try { new MongoClient(_uri).DropDatabase(_database); } catch (MongoException) { }
        }
    }
}
