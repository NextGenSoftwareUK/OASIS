using Microsoft.VisualStudio.TestTools.UnitTesting;
using MongoDB.Driver;
using NextGenSoftware.OASIS.API.Core.Configuration;
using NextGenSoftware.OASIS.API.Core.Holons;
using NextGenSoftware.OASIS.API.Core.Interfaces;
using NextGenSoftware.OASIS.API.Core.Queries;
using NextGenSoftware.OASIS.Providers.Shared.KeyValueStorage;
using SqliteProvider = NextGenSoftware.OASIS.API.Providers.SQLLiteDBOASIS.SQLLiteDBOASIS;

namespace NextGenSoftware.OASIS.API.Providers.Neo4jOASIS.IntegrationTests;

public sealed partial class CqlV1Web4NativeTests
{
    [TestMethod]
    public Task NativeNeoConcreteReplicaPreservesRoutesInBothDirections()
        => RunGroupedDistinctNativeFixture("Neo4jOASIS", false,
            nativeJourneySuffix: "-concrete-replica-native.json",
            nativeSourceJourney: VerifyNeoToSqliteConcreteReplicaAsync);

    [TestMethod]
    public Task NativeMongoConcreteReplicaPreservesRoutesInBothDirections()
        => RunGroupedDistinctNativeFixture("MongoDBOASIS", false,
            nativeJourneySuffix: "-concrete-replica-native.json",
            nativeSourceJourney: (source, work, database, client, timings, owned) =>
                VerifyConcreteReplicaWithSqliteAsync(source, work, timings, owned));

    [TestMethod]
    public Task NativeConcreteBaselinesCoverNeoAndSqlite()
        => RunGroupedDistinctNativeFixture("Neo4jOASIS", false,
            nativeJourneySuffix: "-concrete-baseline-native.json",
            nativeSourceJourney: (source, work, database, client, timings, owned) =>
                VerifyConcreteReplicaWithSqliteAsync(source, work, timings, owned, initialize: true));

    [TestMethod]
    public Task NativeConcreteBaselinesCoverNeoAndMongo()
        => RunGroupedDistinctNativeFixture("Neo4jOASIS", false,
            nativeJourneySuffix: "-concrete-baseline-native.json",
            nativeSourceJourney: (source, work, database, client, timings, owned) =>
                VerifyConcreteReplicaWithMongoAsync(source, work, database, client, timings, owned, initialize: true));

    private static Task<NativeFixtureJourneyProof> VerifyNeoToSqliteConcreteReplicaAsync(
        IOASISStorageProvider source, string work, string database, MongoClient? client,
        Dictionary<string,long> timings, List<Guid> owned)
        => VerifyConcreteReplicaWithSqliteAsync(source, work, timings, owned);

    private static async Task<NativeFixtureJourneyProof> VerifyConcreteReplicaWithSqliteAsync(
        IOASISStorageProvider source, string work, Dictionary<string,long> timings, List<Guid> owned, bool initialize = false)
    {
        Assert.AreEqual("true", Environment.GetEnvironmentVariable("GITHUB_ACTIONS"));
        var path = Path.Combine(work, "concrete-replica-target.db");
        Assert.IsFalse(File.Exists(path));
        using var target = new SqliteProvider(new Microsoft.Data.Sqlite.SqliteConnectionStringBuilder
            { DataSource = path, Pooling = false }.ToString());
        return await VerifyConcreteReplicaPairAsync(source, target, timings, owned, initialize);
    }

    [TestMethod]
    public Task NativeNeoMongoConcreteReplicaPreservesRoutesInBothDirections()
        => RunGroupedDistinctNativeFixture("Neo4jOASIS", false, nativeJourneySuffix: "-concrete-replica-native.json",
            nativeSourceJourney: (source, work, database, client, timings, owned) =>
                VerifyConcreteReplicaWithMongoAsync(source, work, database, client, timings, owned));

    private static async Task<NativeFixtureJourneyProof> VerifyConcreteReplicaWithMongoAsync(
        IOASISStorageProvider source, string work, string database, MongoClient? client,
        Dictionary<string,long> timings, List<Guid> owned, bool initialize = false)
    {
        const string uri = "mongodb://127.0.0.1:27029/?replicaSet=oasisRecoveryRs&serverSelectionTimeoutMS=3000";
        Assert.AreEqual("true", Environment.GetEnvironmentVariable("GITHUB_ACTIONS"));
        Assert.AreEqual(uri, Environment.GetEnvironmentVariable("SUBSCRIPTION_TEST_MONGODB_URI"));
        var ownedDatabase = "cosmic_distinct_" + Guid.NewGuid().ToString("N");
        var mongo = new MongoClient(uri);
        using (var names = await mongo.ListDatabaseNamesAsync())
            Assert.IsFalse((await names.ToListAsync()).Contains(ownedDatabase));
        var target = new NextGenSoftware.OASIS.API.Providers.MongoDBOASIS.MongoDBOASIS(uri, ownedDatabase);
        try
        {
            return await VerifyConcreteReplicaPairAsync(source, target, timings, owned, initialize);
        }
        finally
        {
            await mongo.DropDatabaseAsync(ownedDatabase);
            using var names = await mongo.ListDatabaseNamesAsync();
            Assert.IsFalse((await names.ToListAsync()).Contains(ownedDatabase));
        }
    }

    private static async Task<NativeFixtureJourneyProof> VerifyConcreteReplicaPairAsync(
        IOASISStorageProvider source, IOASISStorageProvider target, Dictionary<string,long> timings, List<Guid> owned, bool initialize)
    {
        var activated = await target.ActivateProviderAsync();
        Assert.IsFalse(activated.IsError, activated.Message + activated.Exception);
        var id = Guid.NewGuid();
        owned.Add(id);
        try
        {
            var elapsed = System.Diagnostics.Stopwatch.StartNew();
            await CommitAndVerifyConcreteReplicaAsync(source, target, id, Guid.NewGuid(), initialize);
            timings.Add("concrete-bound-replica-and-replay", elapsed.ElapsedMilliseconds);
            var reverseId = Guid.NewGuid();
            owned.Add(reverseId);
            elapsed.Restart();
            await CommitAndVerifyConcreteReplicaAsync(target, source, reverseId, Guid.NewGuid(), initialize);
            timings.Add("concrete-reverse-bound-replica-and-replay", elapsed.ElapsedMilliseconds);
        }
        finally
        {
            var stopped = await target.DeActivateProviderAsync();
            Assert.IsFalse(stopped.IsError, stopped.Message + stopped.Exception);
        }

        if (initialize)
            return new NativeFixtureJourneyProof(4, 4, new Dictionary<string,bool>
            {
                ["boundReceiptWasAbsentBeforeInitialization"] = true,
                ["bothNativeBaselineWritesAcknowledged"] = true,
                ["reviewedFingerprintMatchesCommittedReceipt"] = true,
                ["readBackUsedTargetConcreteRoute"] = true
            });

        return new NativeFixtureJourneyProof(4, 4, new Dictionary<string,bool>
        {
            ["sourceCommittedWithConcreteCapture"] = true,
            ["targetAppliedToItsOwnNativeBinding"] = true,
            ["targetReplayedWithoutRevisionChange"] = true,
            ["targetPointReadReturnedRoutedPayload"] = true
        });
    }

    private static async Task CommitAndVerifyConcreteReplicaAsync(IOASISStorageProvider source,
        IOASISStorageProvider target, Guid ownedId, Guid actor, bool initialize)
    {
        var builder = new CosmicModelBuilder();
        builder.UseTablePerConcreteType<ConcreteJourneyRoot>("tpc_kind")
            .HasValue<ConcreteJourneyText>("text").HasValue<ConcreteJourneyFlag>("flag");
        var built = builder.Build();
        Assert.IsFalse(built.IsError, built.Message + built.Exception);
        var manifest = built.Result.ConcreteTypeHierarchies.Single().Manifest;

        var sourceSchema = (ICosmicConcreteTypeStorageProvider)source;
        var targetSchema = (ICosmicConcreteTypeStorageProvider)target;
        var enrolledSource = await sourceSchema.RegisterConcreteTypeManifestAsync(manifest);
        Assert.IsFalse(enrolledSource.IsError, enrolledSource.Message + enrolledSource.Exception);
        var enrolledTarget = await targetSchema.RegisterConcreteTypeManifestAsync(manifest);
        Assert.IsFalse(enrolledTarget.IsError, enrolledTarget.Message + enrolledTarget.Exception);
        var catalog = enrolledSource.Result.Catalog;
        var part = manifest.Partitions.Single(item => item.DiscriminatorValue == "text");
        var route = catalog.Routes.Single(item => item.ManifestFingerprint == manifest.Fingerprint && item.PartitionName == part.Name);
        var row = new Holon { Id = ownedId, Name = "owned concrete replica payload", IsActive = true };
        row.MetaData[manifest.DiscriminatorMetadataKey] = part.DiscriminatorValue;
        row.MetaData[CosmicConcreteTypeRoute.MetadataKey] = route.ToMetadataValue();
        var capture = new CosmicConcreteTypeWriteCapture(catalog, new Dictionary<Guid,CosmicConcreteTypeRoute> { [row.Id] = route });
        var operationId = Guid.NewGuid();
        var write = new ConditionalHolonWrite(operationId, actor, catalog.StorageIdentity.Authority,
            new[] { new HolonWriteCondition(row.Id, null) }, null, capture);
        var request = new ConditionalHolonWriteRequest(write, ConditionalHolonOperation.Save,
            new[] { row }, saveChildren: false, recursive: false);
        var committed = await ((IConditionalHolonStorageProvider)source).ExecuteConditionalHolonWriteAsync(request);
        Assert.IsFalse(committed.IsError, committed.Message + committed.Exception);
        Assert.IsTrue(committed.IsSaved);
        var acknowledged = committed.Result.Single();
        Assert.AreEqual(ownedId, acknowledged.Id);
        var loaded = await source.LoadHolonAsync(ownedId, loadChildren: false);
        Assert.IsFalse(loaded.IsError, loaded.Message + loaded.Exception);
        Assert.AreEqual(catalog.StorageIdentity.BindingFingerprint, loaded.MetaData[CosmicConcreteTypeRoute.StorageBindingResultKey]);
        await VerifyConcreteReplicaRoundTripAsync(target, capture, operationId, actor, acknowledged, initialize);
    }

    private static async Task VerifyConcreteReplicaRoundTripAsync(IOASISStorageProvider target,
        CosmicConcreteTypeWriteCapture committedCapture, Guid operationId, Guid actor, IHolon committed, bool initialize)
    {
        var schema = (ICosmicConcreteTypeStorageProvider)target;
        var targetCatalog = await schema.ReadConcreteTypeCatalogAsync();
        Assert.IsFalse(targetCatalog.IsError, targetCatalog.Message + targetCatalog.Exception);
        var targetIdentity = targetCatalog.Result.StorageIdentity;
        var sourceIdentity = committedCapture.Catalog.StorageIdentity;
        var route = new HolonReplicationRouteBinding(sourceIdentity, targetIdentity, "isolated-concrete-replica");
        var transport = CosmicConcreteTypeReplicaBinding.FromCapture(committedCapture, new[] { committed.Id });
        var request = new CommittedHolonReplicaRequest(operationId, route.SourceId, sourceIdentity.Authority, actor,
            ConditionalHolonOperation.Save, new[] { committed }, false, false, 0, new[] { route }, transport);
        var receiver = (IBoundCommittedHolonReplicaStorageProvider)target;

        if (initialize)
        {
            var baseline = CommittedHolonReplicaPlan.CreateInitialBaselineRequest(request, Guid.NewGuid(), route.TargetId);
            var reviewed = CommittedHolonReplicaPlan.ReviewInitialBaseline(baseline, targetIdentity.Authority);
            var recovery = (IBoundCommittedHolonReplicaInitializationRecoveryStorageProvider)target;
            var absent = await recovery.ReadBoundReplicaInitializationOutcomeAsync(baseline, targetIdentity);
            Assert.IsFalse(absent.IsError, absent.Message + absent.Exception);
            Assert.AreEqual(ConditionalHolonReceiptState.Absent, absent.Result.ReceiptState);
            Assert.AreEqual(reviewed.Fingerprint, absent.Result.BaselineFingerprint);

            var initialized = await recovery.InitializeBoundCommittedHolonReplicaAsync(baseline, targetIdentity);
            Assert.IsFalse(initialized.IsError, initialized.Message + initialized.Exception);
            Assert.IsTrue(initialized.IsSaved);
            Assert.AreEqual(committed.Id, initialized.Result.Single().Id);
            var outcome = await recovery.ReadBoundReplicaInitializationOutcomeAsync(baseline, targetIdentity);
            Assert.IsFalse(outcome.IsError, outcome.Message + outcome.Exception);
            Assert.AreEqual(ConditionalHolonReceiptState.Committed, outcome.Result.ReceiptState);
            Assert.AreEqual(reviewed.Fingerprint, outcome.Result.BaselineFingerprint);
            Assert.IsFalse(string.IsNullOrWhiteSpace(outcome.Result.ReceiptDigest));
            var observed = await target.LoadHolonAsync(committed.Id, loadChildren: false);
            Assert.IsFalse(observed.IsError, observed.Message + observed.Exception);
            Assert.AreEqual(committed.Name, observed.Result.Name);
            Assert.AreEqual(targetIdentity.BindingFingerprint, observed.MetaData[CosmicConcreteTypeRoute.StorageBindingResultKey]);
            return;
        }

        var result = await receiver.ApplyBoundCommittedHolonReplicaAsync(request, targetIdentity);
        Assert.IsFalse(result.IsError, result.Message + result.Exception);
        Assert.IsTrue(result.IsSaved);
        var applied = result.Result.Single();
        Assert.AreEqual(committed.Id, applied.Id);
        var revision = CosmicConcurrency.GetProviderRevisionId(applied, targetIdentity.Authority);
        var replay = await receiver.ApplyBoundCommittedHolonReplicaAsync(request, targetIdentity);
        Assert.IsFalse(replay.IsError, replay.Message + replay.Exception);
        Assert.AreEqual(revision, CosmicConcurrency.GetProviderRevisionId(replay.Result.Single(), targetIdentity.Authority));

        var loaded = await target.LoadHolonAsync(committed.Id, loadChildren: false);
        Assert.IsFalse(loaded.IsError, loaded.Message + loaded.Exception);
        Assert.AreEqual(committed.Name, loaded.Result.Name);
        Assert.AreEqual(targetIdentity.BindingFingerprint, loaded.MetaData[CosmicConcreteTypeRoute.StorageBindingResultKey]);
        var native = CosmicConcreteTypeRoute.ReadFrom(loaded.Result);
        Assert.IsFalse(native.IsError, native.Message + native.Exception);
        Assert.AreEqual(transport.Routes[committed.Id], targetCatalog.Result.Resolve(native.Result).Fingerprint);
    }
}
