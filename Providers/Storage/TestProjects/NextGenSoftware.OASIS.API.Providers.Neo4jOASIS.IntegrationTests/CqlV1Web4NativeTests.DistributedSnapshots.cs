using Microsoft.VisualStudio.TestTools.UnitTesting;
using MongoDB.Driver;
using NextGenSoftware.OASIS.API.Core.Enums;
using NextGenSoftware.OASIS.API.Core.Holons;
using NextGenSoftware.OASIS.API.Core.Interfaces;
using NextGenSoftware.OASIS.API.Core.Managers;
using NextGenSoftware.OASIS.API.Core.Queries;
using NextGenSoftware.OASIS.API.DNA;
using MongoProvider = NextGenSoftware.OASIS.API.Providers.MongoDBOASIS.MongoDBOASIS;
using SqliteProvider = NextGenSoftware.OASIS.API.Providers.SQLLiteDBOASIS.SQLLiteDBOASIS;

namespace NextGenSoftware.OASIS.API.Providers.Neo4jOASIS.IntegrationTests;

public sealed partial class CqlV1Web4NativeTests
{
    // X06: each row federates the named native store with a second isolated native store
    // (SQLite for Mongo/Neo4j, Mongo for SQLite) under one CosmicDistributedSnapshot handle.
    [DataTestMethod]
    [DataRow("MongoDBOASIS")] [DataRow("SQLLiteDBOASIS")] [DataRow("Neo4jOASIS")]
    public Task NativeDistributedSnapshotsAreRepeatableAtOneDeclaredCut(string providerName)
        => RunGroupedDistinctNativeFixture(providerName, false,
            nativeSourceJourney: VerifyDistributedSnapshotJourney, nativeJourneySuffix: "-distributed-snapshot-native.json");

    private static async Task<NativeFixtureJourneyProof> VerifyDistributedSnapshotJourney(IOASISStorageProvider primary,
        string work, string database, MongoClient? mongo, Dictionary<string, long> timings, List<Guid> owned)
    {
        const string mongoUri = "mongodb://127.0.0.1:27029/?replicaSet=oasisRecoveryRs&serverSelectionTimeoutMS=3000";
        var primaryType = ((ICosmicQueryStorageProvider)primary).QueryProviderType;
        string? secondaryDatabase = null; MongoClient? secondaryClient = null;
        var secondaryType = primaryType == ProviderType.SQLLiteDBOASIS ? ProviderType.MongoDBOASIS : ProviderType.SQLLiteDBOASIS;
        if (secondaryType == ProviderType.MongoDBOASIS)
        {
            secondaryDatabase = "cosmic_distinct_" + Guid.NewGuid().ToString("N");
            secondaryClient = new MongoClient(mongoUri);
        }
        // Writers are independent client instances over the same native stores, as concurrent applications are;
        // provider instances are not shared across concurrent operations.
        IOASISStorageProvider Open(ProviderType type, bool secondaryStore) => type switch
        {
            ProviderType.MongoDBOASIS => new MongoProvider(mongoUri, secondaryStore ? secondaryDatabase! : database) { IsVersionControlEnabled = true },
            ProviderType.SQLLiteDBOASIS => new SqliteProvider("Data Source=" + Path.Combine(work, secondaryStore ? "snapshot-secondary.sqlite" : "distinct.sqlite") + ";Pooling=False") { IsVersionControlEnabled = true },
            _ => new Neo4jOASIS("bolt://127.0.0.1:17687", "neo4j", "oasis-local-test-only") { IsVersionControlEnabled = true }
        };
        var secondary = Open(secondaryType, true);
        var writerStores = new[] { Open(primaryType, false), Open(secondaryType, true) };
        var activeStores = new List<IOASISStorageProvider>();
        var checks = 0; var writes = 0;
        var primaryVersioned = (IOASISDBStorageProvider)primary; var originalHistory = primaryVersioned.IsVersionControlEnabled;
        primaryVersioned.IsVersionControlEnabled = true;
        async Task<T> Timed<T>(string name, Func<Task<T>> action)
        {
            var watch = System.Diagnostics.Stopwatch.StartNew();
            try { return await action(); } finally { lock (timings) timings.Add(name, watch.ElapsedMilliseconds); }
        }
        try
        {
            foreach (var store in new[] { secondary }.Concat(writerStores))
            {
                var activated = await store.ActivateProviderAsync();
                Assert.IsFalse(activated.IsError, activated.Message + activated.Exception); activeStores.Add(store);
            }
            var stores = new[] { primary, secondary };
            var adapters = stores.Cast<ICosmicQueryStorageProvider>().ToArray();
            var types = adapters.Select(adapter => adapter.QueryProviderType).ToArray();
            var targets = adapters.Select(adapter => new CosmicQueryTarget(adapter.QueryProviderType, adapter.QueryCapabilities)).ToArray();
            var dna = new OASISDNA { OASIS = new NextGenSoftware.OASIS.API.DNA.OASIS {
                HyperDriveMode = HyperDriveModes.V2, StorageProviders = new StorageProviderSettings { LogSwitchingProviders = false } } };
            var registry = new ProviderManager(null, dna) { IsAutoFailOverEnabled = false, IsAutoReplicationEnabled = false, IsAutoLoadBalanceEnabled = false };
            var actor = Guid.NewGuid(); var outsider = Guid.NewGuid(); var tag = "x06-" + Guid.NewGuid().ToString("N");
            var access = CosmicQueryReadAccess.OwnerOrPublic(actor).Result;
            var outsiderAccess = CosmicQueryReadAccess.OwnerOrPublic(outsider).Result;
            var sessions = writerStores.ToDictionary(store => ((ICosmicQueryStorageProvider)store).QueryProviderType,
                store => CosmicSession.Create(new HolonManager(store, dna, registry), (ICosmicQueryStorageProvider)store, access).Result);
            var foreignSessions = writerStores.ToDictionary(store => ((ICosmicQueryStorageProvider)store).QueryProviderType,
                store => CosmicSession.Create(new HolonManager(store, dna, registry), (ICosmicQueryStorageProvider)store, outsiderAccess).Result);
            var ids = new List<Guid>();
            Holon Row(string name, int stock, Guid creator, bool isPublic = false)
            {
                var row = new Holon { Id = Guid.NewGuid(), Name = name, CreatedByAvatarId = creator, IsActive = true, IsPublic = isPublic, IsNewHolon = true,
                    MetaData = new() { ["fixture"] = tag, ["stock"] = stock } };
                ids.Add(row.Id); owned.Add(row.Id); return row;
            }
            async Task Save(CosmicSession session, string name)
            {
                var saved = await Timed(name, () => session.SaveChangesAsync(new CosmicWriteOptions(Guid.NewGuid())));
                Assert.IsFalse(saved.IsError, name + ": " + saved.Message + saved.Exception); Assert.IsTrue(saved.IsSaved, name); writes++;
            }
            var rows = new Dictionary<(ProviderType, string), Holon>();
            foreach (var type in types.Reverse())
            {
                foreach (var (name, stock, isPublic) in new[] { ("a-keep", 5, false), ("b-leave", 5, false), ("c-enter", 50, false), ("d-mutate", 5, false), ("e-public", 5, true) })
                {
                    var row = Row(name, stock, actor, isPublic); rows[(type, name)] = row;
                    Assert.IsFalse(sessions[type].Add(row).IsError);
                }
                await Save(sessions[type], "seed-" + type);
                var foreign = Row("f-foreign", 5, outsider); rows[(type, "f-foreign")] = foreign;
                Assert.IsFalse(foreignSessions[type].Add(foreign).IsError);
                await Save(foreignSessions[type], "seed-foreign-" + type);
            }
            // A declared cut between two providers' writes: the primary row is before it, the secondary row after it.
            await Task.Delay(60); var middle = DateTime.UtcNow; await Task.Delay(60);
            var late = Row("g-late", 1, actor); rows[(types[1], "g-late")] = late;
            Assert.IsFalse(sessions[types[1]].Add(late).IsError);
            await Save(sessions[types[1]], "seed-late-" + types[1]);

            var settle = TimeSpan.FromMilliseconds(300);
            await Task.Delay(settle + TimeSpan.FromMilliseconds(150));
            // Rows the concurrent writers will create are allocated before the query identity set is captured.
            foreach (var type in types) rows[(type, "h-after")] = Row("h-after", 2, actor);
            var memberIds = ids.ToArray();
            CosmicQuery<Holon> Source(CosmicQueryReadAccess policy)
                => CosmicQuery<Holon>.Create(CosmicQueryScope.AllEligible).WithReadAccess(policy)
                    .Where(row => memberIds.Contains(row.Id)).Result
                    .Where(row => CosmicQueryMetadata.Value<string>(row, "fixture") == tag).Result
                    .Where(row => CosmicQueryMetadata.Value<int>(row, "stock") < 10).Result
                    .OrderBy(row => row.Name).Result;
            CosmicFederationPlan<Holon> Plan(CosmicQuery<Holon> query, CosmicFederationConsistency consistency, int rowsPerProvider = 1000)
            {
                var planned = CosmicFederationPlanner.Plan(query, CosmicFederationOptions.Create(consistency: consistency,
                    maximumRowsPerProvider: rowsPerProvider, maximumDurationMilliseconds: 30000).Result, types[0], targets);
                Assert.IsFalse(planned.IsError, planned.Message); return planned.Result;
            }
            string[] Shape(CosmicFederationResult result)
                => result.Rows.Select(row => row.Selected.Provider + ":" + row.Selected.Row.Name + ":v" + row.Selected.Row.Version
                    + ":" + row.Selected.Row.MetaData["stock"]).OrderBy(value => value, StringComparer.Ordinal).ToArray();
            string[] Expected(params string[] names)
                => types.SelectMany(type => names.Select(name => (type, name))).Where(pair => rows.ContainsKey((pair.type, pair.name.Replace("-v2", ""))))
                    .Select(pair => pair.type + ":" + pair.name).OrderBy(value => value, StringComparer.Ordinal).ToArray();
            string[] Names(CosmicFederationResult result)
                => result.Rows.Select(row => row.Selected.Provider + ":" + row.Selected.Row.Name).OrderBy(value => value, StringComparer.Ordinal).ToArray();

            var snapshotPlan = Plan(Source(access), CosmicFederationConsistency.RepeatableSnapshot);
            var options = CosmicDistributedSnapshotOptions.Create(settle, TimeSpan.FromSeconds(60), 16).Result;
            using var handle = CosmicDistributedSnapshot.Open(adapters, access, options).Result;
            Assert.IsNotNull(handle); Assert.IsFalse(handle.CausalCutEstablished);
            Assert.AreEqual(CosmicDistributedSnapshotGuarantee.AsOfInstantUnderDeclaredSettleBound, handle.Guarantee);
            Assert.IsTrue(handle.CutUtc <= handle.OpenedUtc - settle && handle.CutUtc > middle);
            CollectionAssert.AreEquivalent(types, handle.Providers.ToArray());
            var first = await Timed("snapshot-first", () => handle.ReadAsync(snapshotPlan));
            Assert.IsFalse(first.IsError, first.Message + first.Exception); checks++;
            Assert.AreEqual(CosmicFederationConsistency.RepeatableSnapshot, first.Result.Consistency);
            Assert.AreEqual(handle.CutUtc, first.Result.SnapshotCutUtc);
            var cutNames = Expected("a-keep", "b-leave", "d-mutate", "e-public", "g-late");
            CollectionAssert.AreEqual(cutNames, Names(first.Result));
            var firstShape = Shape(first.Result);

            // Concurrent writes on both stores while repeat reads run under the same handle.
            async Task<int> Mutate(ProviderType type)
            {
                var session = sessions[type];
                rows[(type, "b-leave")].MetaData["stock"] = 50;
                rows[(type, "c-enter")].MetaData["stock"] = 5;
                rows[(type, "d-mutate")].Name = "d-mutate-v2";
                Assert.IsFalse(session.Remove(rows[(type, "a-keep")]).IsError);
                Assert.IsFalse(session.Add(rows[(type, "h-after")]).IsError);
                await Save(session, "concurrent-write-" + type);
                return 1;
            }
            async Task<int> Repeat(int index)
            {
                var again = await Timed("snapshot-concurrent-" + index, () => handle.ReadAsync(snapshotPlan));
                Assert.IsFalse(again.IsError, again.Message + again.Exception);
                CollectionAssert.AreEqual(firstShape, Shape(again.Result)); return 1;
            }
            var concurrent = await Task.WhenAll(Mutate(types[0]), Mutate(types[1]), Repeat(0), Repeat(1));
            checks += concurrent.Length;
            var settled = await Timed("snapshot-after-writes", () => handle.ReadAsync(snapshotPlan));
            Assert.IsFalse(settled.IsError, settled.Message + settled.Exception); checks++;
            CollectionAssert.AreEqual(firstShape, Shape(settled.Result));
            Assert.IsTrue(settled.Result.Rows.All(row => row.Selected.Row.Name != "d-mutate-v2" && row.Selected.Row.IsActive));

            // The writes really landed: an ordinary moving read sees the new state on both stores.
            var moving = await Timed("moving-after-writes", () => CosmicFederationExecutor.ExecuteAsync(Plan(Source(access), CosmicFederationConsistency.MovingProviderReads), adapters));
            Assert.IsFalse(moving.IsError, moving.Message + moving.Exception); checks++;
            Assert.AreEqual(CosmicFederationConsistency.MovingProviderReads, moving.Result.Consistency); Assert.IsNull(moving.Result.SnapshotCutUtc);
            var movingNames = Names(moving.Result);
            CollectionAssert.AreEqual(Expected("a-keep", "c-enter", "d-mutate-v2", "e-public", "g-late", "h-after"), movingNames, string.Join(",", movingNames));

            // An explicit earlier cut between the two providers' writes: the later secondary row is outside it.
            using var middleHandle = CosmicDistributedSnapshot.Open(adapters, access,
                CosmicDistributedSnapshotOptions.Create(settle, TimeSpan.FromSeconds(30), 4, middle).Result).Result;
            var middleRead = await Timed("snapshot-middle-cut", () => middleHandle.ReadAsync(snapshotPlan));
            Assert.IsFalse(middleRead.IsError, middleRead.Message + middleRead.Exception); checks++;
            CollectionAssert.AreEqual(Expected("a-keep", "b-leave", "d-mutate", "e-public"), Names(middleRead.Result));
            Assert.AreEqual(middle, middleRead.Result.SnapshotCutUtc);

            // A fresh handle after the writes settle moves its cut forward.
            await Task.Delay(settle + TimeSpan.FromMilliseconds(150));
            using var later = CosmicDistributedSnapshot.Open(adapters, access, options).Result;
            var laterRead = await Timed("snapshot-later-cut", () => later.ReadAsync(snapshotPlan));
            Assert.IsFalse(laterRead.IsError, laterRead.Message + laterRead.Exception); checks++;
            CollectionAssert.AreEqual(Expected("a-keep", "c-enter", "d-mutate-v2", "e-public", "g-late", "h-after"), Names(laterRead.Result));
            Assert.IsTrue(laterRead.Result.Rows.Where(row => row.Selected.Row.Name == "a-keep").All(row => !row.Selected.Row.IsActive));

            // Caller visibility: the outsider sees only public rows at the cut; private foreign rows never reach the actor.
            Assert.IsFalse(Names(first.Result).Any(name => name.EndsWith(":f-foreign", StringComparison.Ordinal)));
            using var outsiderHandle = CosmicDistributedSnapshot.Open(adapters, outsiderAccess,
                CosmicDistributedSnapshotOptions.Create(settle, TimeSpan.FromSeconds(30), 4, handle.CutUtc).Result).Result;
            var outsiderRead = await Timed("snapshot-outsider", () => outsiderHandle.ReadAsync(Plan(Source(outsiderAccess), CosmicFederationConsistency.RepeatableSnapshot)));
            Assert.IsFalse(outsiderRead.IsError, outsiderRead.Message + outsiderRead.Exception); checks++;
            CollectionAssert.AreEqual(Expected("e-public", "f-foreign"), Names(outsiderRead.Result));
            var crossActor = await handle.ReadAsync(Plan(Source(outsiderAccess), CosmicFederationConsistency.RepeatableSnapshot));
            Assert.AreEqual("COSMIC_SNAPSHOT_ACCESS_INVALID", crossActor.ErrorCode); Assert.IsNull(crossActor.Result); checks++;

            // Refusals.
            var ordinary = await CosmicFederationExecutor.ExecuteAsync(snapshotPlan, adapters);
            Assert.AreEqual("CQL_FEDERATION_SNAPSHOT_REQUIRED", ordinary.ErrorCode); checks++;
            var movingUnderHandle = await handle.ReadAsync(Plan(Source(access), CosmicFederationConsistency.MovingProviderReads));
            Assert.AreEqual("COSMIC_SNAPSHOT_PLAN_INVALID", movingUnderHandle.ErrorCode); checks++;
            var windowed = await handle.ReadAsync(Plan(Source(access).Take(2).Result, CosmicFederationConsistency.RepeatableSnapshot));
            Assert.AreEqual("COSMIC_SNAPSHOT_WINDOW_UNSUPPORTED", windowed.ErrorCode); checks++;
            var scanLimit = await handle.ReadAsync(Plan(Source(access), CosmicFederationConsistency.RepeatableSnapshot, rowsPerProvider: 2));
            Assert.AreEqual("COSMIC_SNAPSHOT_SCAN_LIMIT", scanLimit.ErrorCode); checks++;
            var unsettled = CosmicDistributedSnapshot.Open(adapters, access,
                CosmicDistributedSnapshotOptions.Create(settle, TimeSpan.FromSeconds(30), 4, DateTime.UtcNow).Result);
            Assert.AreEqual("COSMIC_SNAPSHOT_CUT_UNSETTLED", unsettled.ErrorCode); checks++;
            Assert.AreEqual("COSMIC_SNAPSHOT_OPTIONS_INVALID", CosmicDistributedSnapshotOptions.Create(TimeSpan.Zero).ErrorCode); checks++;
            Assert.AreEqual("COSMIC_SNAPSHOT_SCOPE_INVALID", CosmicDistributedSnapshot.Open(new[] { adapters[0], adapters[0] }, access, options).ErrorCode); checks++;

            // Handle bounds: read count, expiry and disposal.
            using (var bounded = CosmicDistributedSnapshot.Open(adapters, access,
                CosmicDistributedSnapshotOptions.Create(settle, TimeSpan.FromSeconds(1), 1).Result).Result)
            {
                var only = await Timed("snapshot-bounded", () => bounded.ReadAsync(snapshotPlan));
                Assert.IsFalse(only.IsError, only.Message + only.Exception); Assert.AreEqual(0, bounded.RemainingReads);
                Assert.AreEqual("COSMIC_SNAPSHOT_READ_LIMIT", (await bounded.ReadAsync(snapshotPlan)).ErrorCode); checks += 2;
            }
            using (var expiring = CosmicDistributedSnapshot.Open(adapters, access,
                CosmicDistributedSnapshotOptions.Create(settle, TimeSpan.FromSeconds(1), 4).Result).Result)
            {
                await Task.Delay(1100);
                Assert.AreEqual("COSMIC_SNAPSHOT_EXPIRED", (await expiring.ReadAsync(snapshotPlan)).ErrorCode); checks++;
            }
            var closed = CosmicDistributedSnapshot.Open(adapters, access, options).Result; closed.Dispose();
            Assert.AreEqual("COSMIC_SNAPSHOT_DISPOSED", (await closed.ReadAsync(snapshotPlan)).ErrorCode); checks++;

            // A store without the archived version needed for the cut refuses instead of reading the moving row.
            // SQLite honours disabled version control (it participates in every row), so its archive is genuinely absent.
            var sqliteType = ProviderType.SQLLiteDBOASIS;
            var secondaryVersioned = (IOASISDBStorageProvider)writerStores.Single(store => ((ICosmicQueryStorageProvider)store).QueryProviderType == sqliteType);
            secondaryVersioned.IsVersionControlEnabled = false;
            var unarchived = Row("i-unarchived", 3, actor); rows[(sqliteType, "i-unarchived")] = unarchived;
            Assert.IsFalse(sessions[sqliteType].Add(unarchived).IsError);
            await Save(sessions[sqliteType], "unarchived-create");
            await Task.Delay(settle + TimeSpan.FromMilliseconds(150));
            var beforeUnarchived = DateTime.UtcNow - settle;
            unarchived.Name = "i-unarchived-v2"; await Save(sessions[sqliteType], "unarchived-update");
            await Task.Delay(settle + TimeSpan.FromMilliseconds(150));
            var unarchivedIds = new[] { unarchived.Id };
            var unarchivedQuery = CosmicQuery<Holon>.Create(CosmicQueryScope.Named(sqliteType).Result).WithReadAccess(access)
                .Where(row => unarchivedIds.Contains(row.Id)).Result;
            using var unarchivedHandle = CosmicDistributedSnapshot.Open(adapters, access,
                CosmicDistributedSnapshotOptions.Create(settle, TimeSpan.FromSeconds(30), 4, beforeUnarchived).Result).Result;
            var missing = await unarchivedHandle.ReadAsync(Plan(unarchivedQuery, CosmicFederationConsistency.RepeatableSnapshot));
            Assert.AreEqual("COSMIC_AS_OF_UNAVAILABLE", missing.ErrorCode, missing.Message); checks++;
            foreach (var session in sessions.Values.Concat(foreignSessions.Values)) session.Dispose();
            return new NativeFixtureJourneyProof(checks, writes, new Dictionary<string, bool>
            {
                ["repeatReadStableUnderConcurrentWritesOnBothStores"] = true,
                ["membershipDecidedOnAsOfVersionNotCurrentRow"] = true,
                ["softDeleteAfterCutPreservedAtCut"] = true,
                ["explicitCutBetweenProviderWritesHonoured"] = true,
                ["laterHandleObservesSettledWrites"] = true,
                ["movingReadObservesConcurrentWrites"] = true,
                ["callerVisibilityAndForeignRowsHidden"] = true,
                ["crossActorPlanRefused"] = true,
                ["ordinaryExecutorRefusesSnapshotPlans"] = true,
                ["sourceWindowAndScanLimitRefused"] = true,
                ["unsettledCutRefused"] = true,
                ["readBoundExpiryAndDisposalEnforced"] = true,
                ["missingArchiveRefusesInsteadOfMovingRead"] = true,
                ["causalCutNotClaimed"] = true
            });
        }
        finally
        {
            primaryVersioned.IsVersionControlEnabled = originalHistory;
            foreach (var store in activeStores)
            {
                var stopped = await store.DeActivateProviderAsync();
                Assert.IsFalse(stopped.IsError, stopped.Message + stopped.Exception);
            }
            foreach (var store in new[] { secondary }.Concat(writerStores))
                if (store is IDisposable disposable) disposable.Dispose();
            if (secondaryClient != null && secondaryDatabase != null)
            {
                await secondaryClient.DropDatabaseAsync(secondaryDatabase);
                using var names = await secondaryClient.ListDatabaseNamesAsync();
                Assert.IsFalse((await names.ToListAsync()).Contains(secondaryDatabase));
            }
        }
    }
}
