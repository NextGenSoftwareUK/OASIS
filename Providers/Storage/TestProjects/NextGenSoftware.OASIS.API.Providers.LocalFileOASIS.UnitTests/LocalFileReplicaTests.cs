using Microsoft.VisualStudio.TestTools.UnitTesting;
using Newtonsoft.Json.Linq;
using NextGenSoftware.OASIS.API.Core.Configuration;
using NextGenSoftware.OASIS.API.Core.Enums;
using NextGenSoftware.OASIS.API.Core.Holons;
using NextGenSoftware.OASIS.API.Core.Interfaces;
using NextGenSoftware.OASIS.Providers.Shared.KeyValueStorage;

namespace NextGenSoftware.OASIS.API.Providers.LocalFileOASIS.UnitTests;

/// <summary>The shared replica base over LocalFile's real files.</summary>
[TestClass]
public class LocalFileReplicaTests
{
    private static readonly Guid Actor = Guid.NewGuid();
    private string _folder = "";

    [TestInitialize]
    public void Initialize() => _folder = Directory.CreateTempSubdirectory("localfile-replica-").FullName;

    [TestCleanup]
    public void Cleanup() => Directory.Delete(_folder, true);

    private LocalFileOASIS Provider() => new(storageDirectory: _folder);
    private IStateBackedHolonReplicaProvider Store() => Provider();
    private static CosmicStorageIdentity Mongo() => new(ProviderType.MongoDBOASIS, new string('A', 64), Guid.NewGuid());
    private string RecordPath(Guid id) => Path.Combine(_folder, "Holons", id + ".json");

    private static Holon Committed(Guid id, string name, int version = 1, Guid previous = default)
    {
        var holon = new Holon { Id = id, Name = name, Version = version, VersionId = Guid.NewGuid(),
            PreviousVersionId = previous, CreatedByAvatarId = Actor, CreatedDate = DateTime.UtcNow };
        CosmicConcurrency.SetProviderRevisionId(holon, ProviderType.MongoDBOASIS, Guid.NewGuid());
        return holon;
    }

    private static CommittedHolonReplicaRequest Delivery(Holon record,
        ConditionalHolonOperation operation = ConditionalHolonOperation.Save)
        => new(Guid.NewGuid(), "test-source", ProviderType.MongoDBOASIS, Actor, operation, new IHolon[] { record },
            saveChildren: false);

    private static async Task<(Holon Saved, HolonReplicationRouteBinding Route)> WriteQueued(
        IStateBackedHolonReplicaProvider store, Holon holon)
    {
        var source = (await store.CaptureStorageIdentityAsync()).Result;
        var route = new HolonReplicationRouteBinding(source, Mongo(), "unit-test");
        var enrollment = new HolonReplicationEnrollment(route.SourceId, new[] { route.TargetId }, source, new[] { route });
        var write = new ConditionalHolonWrite(Guid.NewGuid(), Actor, ProviderType.LocalFileOASIS,
            new[] { new HolonWriteCondition(holon.Id, null) }, enrollment);
        var saved = await store.ExecuteReplicatingHolonWriteAsync(new ConditionalHolonWriteRequest(write,
            ConditionalHolonOperation.Save, new IHolon[] { holon }, false, false, 0), enrollment);
        Assert.IsFalse(saved.IsError, saved.Message);
        return ((Holon)saved.Result.Single(), route);
    }

    [TestMethod]
    public async Task ARecordSavedBeforeIsReadAndTheStoreIdentityLasts()
    {
        var record = new Holon { Id = Guid.NewGuid(), Name = "already there" };
        Assert.IsFalse((await Provider().SaveHolonAsync(record, false)).IsError);
        var store = Store();
        CollectionAssert.Contains((await store.ReadHolonIdsAfterAsync(Guid.Empty, 10)).ToList(), record.Id);
        using var session = store.OpenRefillSession();
        Assert.AreEqual("already there", (await session.LoadHolonAsync(record.Id)).Result.Name);
        Assert.AreEqual((await store.CaptureStorageIdentityAsync()).Result.BindingFingerprint,
            (await Store().CaptureStorageIdentityAsync()).Result.BindingFingerprint);
    }

    [TestMethod]
    public async Task AQueuedWriteStoresTheRecordAndItsObligationTogether()
    {
        var store = Store();
        var (saved, route) = await WriteQueued(store, new Holon { Id = Guid.NewGuid(), Name = "queued" });
        Assert.IsTrue(File.Exists(RecordPath(saved.Id)));
        var outbox = Store().GetBoundHolonReplicationOutbox(route.SourceStorage).Result;
        var queue = (IHolonReplicationUnfinishedRecords)outbox;
        CollectionAssert.Contains((await queue.ReadUnfinishedRecordsAsync(route.TargetStorage, 10)).Result.Records.ToList(), saved.Id);
        var claim = (await outbox.ClaimNextAsync(route.TargetId, "worker", TimeSpan.FromMinutes(1))).Result;
        Assert.IsNotNull(claim);
        Assert.IsNull((await outbox.ClaimNextAsync(route.TargetId, "other", TimeSpan.FromMinutes(1))).Result);
        Assert.IsTrue((await outbox.FinishAsync(claim, HolonDeliveryOutcome.Completed)).Result);
        Assert.AreEqual(0, (await queue.ReadUnfinishedRecordsAsync(route.TargetStorage, 10)).Result.Records.Count);
        var binding = await ((IHolonReplicationDestinationCatalogue)outbox).ReadDestinationBindingAsync(ProviderType.MongoDBOASIS);
        Assert.AreEqual(route.TargetId, binding.Result.Route.TargetId);
    }

    [TestMethod]
    public async Task DeliveriesAreTakenOnceInLineageAndDeletesAreRemembered()
    {
        var store = Store();
        var storage = (await store.CaptureStorageIdentityAsync()).Result;
        var id = Guid.NewGuid();
        var first = Committed(id, "first");
        var delivery = Delivery(first);
        var applied = await store.ApplyBoundCommittedHolonReplicaAsync(delivery, storage);
        Assert.IsFalse(applied.IsError, applied.Message);
        Assert.IsFalse((await store.ApplyBoundCommittedHolonReplicaAsync(delivery, storage)).IsError);
        var unrelated = await store.ApplyBoundCommittedHolonReplicaAsync(Delivery(Committed(id, "unrelated")), storage);
        Assert.AreEqual("COSMIC_REPLICA_LINEAGE_CONFLICT", unrelated.ErrorCode);

        var deleted = Committed(id, "first", 2, first.VersionId);
        deleted.IsActive = false;
        deleted.DeletedDate = DateTime.UtcNow;
        deleted.DeletedByAvatarId = Actor;
        var removed = await store.ApplyBoundCommittedHolonReplicaAsync(
            Delivery(deleted, ConditionalHolonOperation.HardDelete), storage);
        Assert.IsFalse(removed.IsError, removed.Message);
        Assert.IsFalse(File.Exists(RecordPath(id)));
        var again = await store.ApplyBoundCommittedHolonReplicaAsync(Delivery(Committed(id, "back again")), storage);
        Assert.AreEqual("COSMIC_REPLICA_LINEAGE_CONFLICT", again.ErrorCode);
    }

    [TestMethod]
    public async Task ASecondWriterIsRefusedAndNothingChanges()
    {
        var store = Store();
        var storage = (await store.CaptureStorageIdentityAsync()).Result;
        var record = Committed(Guid.NewGuid(), "refused");
        using (new FileStream(Path.Combine(_folder, "HolonReplica", "writer.lock"), FileMode.OpenOrCreate,
            FileAccess.ReadWrite, FileShare.None))
        {
            var refused = await store.ApplyBoundCommittedHolonReplicaAsync(Delivery(record), storage);
            Assert.AreEqual(HolonReplicaStoreBusyException.Code, refused.ErrorCode);
            Assert.IsTrue((await Provider().SaveHolonAsync(new Holon { Id = record.Id }, false)).IsError);
        }
        Assert.IsFalse(File.Exists(RecordPath(record.Id)));
    }

    [TestMethod]
    public async Task ACommitStoppedAfterItsJournalIsFinishedByTheNextCall()
    {
        var id = Guid.NewGuid();
        Directory.CreateDirectory(Path.Combine(_folder, "HolonReplica"));
        var journal = Path.Combine(_folder, "HolonReplica", "journal.json");
        File.WriteAllText(journal, new JObject
        {
            ["state"] = new JObject { ["storeId"] = Guid.NewGuid().ToString("D") }.ToString(),
            ["records"] = new JObject
            { [id.ToString("D")] = OasisJson.Serialize(new Holon { Id = id, Name = "journaled" }) }
        }.ToString());
        using var session = Store().OpenRefillSession();
        Assert.AreEqual("journaled", (await session.LoadHolonAsync(id)).Result.Name);
        Assert.IsFalse(File.Exists(journal));
    }

    [TestMethod]
    public async Task AnOlderCaughtUpMarkNeverReplacesANewerOne()
    {
        var store = Store();
        var route = new HolonReplicationRouteBinding(Mongo(), (await store.CaptureStorageIdentityAsync()).Result, "unit-test");
        Assert.IsNull((await store.ReadCaughtUpMarkAsync(ProviderType.MongoDBOASIS)).Result);
        var newer = DateTime.UtcNow;
        var complete = new HolonReplicationUnfinished(Array.Empty<Guid>(), true);
        Assert.IsFalse((await store.ConfirmCaughtUpAsync(route, newer, complete)).IsError);
        Assert.IsFalse((await store.ConfirmCaughtUpAsync(route, newer.AddMinutes(-1), complete)).IsError);
        Assert.AreEqual(newer, (await Store().ReadCaughtUpMarkAsync(ProviderType.MongoDBOASIS)).Result.ConfirmedAtUtc);
    }
}
