using Microsoft.VisualStudio.TestTools.UnitTesting;
using MongoDB.Bson;
using MongoDB.Driver;
using Neo4j.Driver;
using NextGenSoftware.OASIS.API.Core.Enums;
using NextGenSoftware.OASIS.API.Core.Holons;
using NextGenSoftware.OASIS.API.Core.Interfaces;
using NextGenSoftware.OASIS.API.Core.Managers;
using NextGenSoftware.OASIS.API.Core.Queries;
using NextGenSoftware.OASIS.API.Core.Security;
using NextGenSoftware.OASIS.API.Core.Serialization;
using NextGenSoftware.OASIS.API.DNA;
using NextGenSoftware.OASIS.Common;
using NextGenSoftware.OASIS.Providers.Shared.KeyValueStorage;
using MongoProvider = NextGenSoftware.OASIS.API.Providers.MongoDBOASIS.MongoDBOASIS;
using SqliteProvider = NextGenSoftware.OASIS.API.Providers.SQLLiteDBOASIS.SQLLiteDBOASIS;

namespace NextGenSoftware.OASIS.API.Providers.Neo4jOASIS.IntegrationTests;

public sealed partial class CqlV1Web4NativeTests
{
    // X09: owner-scoped native-to-native migration with durable batch checkpoint,
    // injected post-commit crash and resume, per-record equivalence and reconciliation.
    [DataTestMethod]
    [DataRow("MongoDBOASIS", "SQLLiteDBOASIS")]
    [DataRow("SQLLiteDBOASIS", "Neo4jOASIS")]
    [DataRow("Neo4jOASIS", "MongoDBOASIS")]
    public Task NativeVerifiedMigrationResumesWithEquivalenceProof(string sourceName, string targetName)
        => RunGroupedDistinctNativeFixture(sourceName, false, nativeJourneySuffix: "-verified-migration-native.json",
            nativeSourceJourney: (source, work, database, client, timings, owned) =>
                VerifyMigrationJourneyAsync(source, Enum.Parse<ProviderType>(targetName), work, timings, owned));

    private sealed class MigrationKeys(byte fill) : IHolonMetadataKeyResolver
    {
        public OASISResult<HolonMetadataKeyMaterial> ResolveKey(HolonMetadataKeyRequest request)
            => new(new HolonMetadataKeyMaterial(Enumerable.Repeat(fill, 32).ToArray()));
    }

    private sealed class InjectedMigrationCrash : Exception { public InjectedMigrationCrash() : base("injected crash after target commit") { } }

    private static async Task<NativeFixtureJourneyProof> VerifyMigrationJourneyAsync(IOASISStorageProvider source,
        ProviderType targetAuthority, string work, Dictionary<string, long> timings, List<Guid> owned)
    {
        const string mongoUri = "mongodb://127.0.0.1:27029/?replicaSet=oasisRecoveryRs&serverSelectionTimeoutMS=3000";
        Assert.AreEqual("true", Environment.GetEnvironmentVariable("GITHUB_ACTIONS"));
        var sourceAuthority = source.ProviderType.Value;
        Assert.AreNotEqual(sourceAuthority, targetAuthority);
        var targetDatabase = "cosmic_distinct_" + Guid.NewGuid().ToString("N");
        var sqlitePath = Path.Combine(work, "verified-migration-target.sqlite");
        // Neo4j baseline admission audits every retained receipt in the database and fails closed
        // on foreign formats; a shared developer server may hold them, so the target can be isolated.
        var neoTarget = Environment.GetEnvironmentVariable("OASIS_X09_NEO4J_TARGET_BOLT") ?? "bolt://127.0.0.1:17687";
        StringAssert.StartsWith(neoTarget, "bolt://127.0.0.1:", "Only an owned loopback Neo4j target is admitted.");
        var mongo = targetAuthority == ProviderType.MongoDBOASIS ? new MongoClient(mongoUri) : null;
        if (mongo != null)
            using (var names = await mongo.ListDatabaseNamesAsync())
                Assert.IsFalse((await names.ToListAsync()).Contains(targetDatabase));
        IOASISStorageProvider NewTarget() => targetAuthority switch
        {
            ProviderType.MongoDBOASIS => new MongoProvider(mongoUri, targetDatabase) { IsVersionControlEnabled = false },
            ProviderType.SQLLiteDBOASIS => new SqliteProvider("Data Source=" + sqlitePath + ";Pooling=False") { IsVersionControlEnabled = false },
            ProviderType.Neo4jOASIS => new Neo4jOASIS(neoTarget, "neo4j", "oasis-local-test-only") { IsVersionControlEnabled = false },
            _ => throw new InvalidOperationException("Only isolated native targets are admitted.")
        };
        async Task<IOASISStorageProvider> Open()
        {
            var opened = NewTarget(); var activated = await opened.ActivateProviderAsync();
            Assert.IsFalse(activated.IsError, activated.Message + activated.Exception); return opened;
        }
        async Task Close(IOASISStorageProvider provider)
        {
            var stopped = await provider.DeActivateProviderAsync();
            Assert.IsFalse(stopped.IsError, stopped.Message + stopped.Exception);
            if (provider is IDisposable disposable) disposable.Dispose();
        }

        var owner = Guid.NewGuid(); var stranger = Guid.NewGuid();
        var secret = "x09-secret-" + Guid.NewGuid().ToString("N");
        var dna = new OASISDNA { OASIS = new NextGenSoftware.OASIS.API.DNA.OASIS {
            HyperDriveMode = HyperDriveModes.V2, StorageProviders = new StorageProviderSettings { LogSwitchingProviders = false } } };
        var ownerKeys = new HolonMetadataEncryptionPolicy("x09-migration", "owner-key-v1", new MigrationKeys(41), Array.Empty<string>());
        var foreignKeys = new HolonMetadataEncryptionPolicy("x09-migration", "owner-key-v1", new MigrationKeys(97), Array.Empty<string>());
        HolonManager Manager(IOASISStorageProvider provider, HolonMetadataEncryptionPolicy policy)
        {
            var registry = new ProviderManager(null, dna) { IsAutoFailOverEnabled = false, IsAutoReplicationEnabled = false, IsAutoLoadBalanceEnabled = false };
            return new HolonManager(provider, dna, registry) { MetadataEncryptionPolicy = policy };
        }
        var checks = 0; var writes = 0; var migrationOperations = new List<Guid>(); var seedOperations = new List<Guid>();
        IOASISStorageProvider? target = null;
        var clock = System.Diagnostics.Stopwatch.StartNew();
        try
        {
            // Seed: a parent with two children, two roots (one with encrypted private metadata) and one foreign record.
            Holon Row(string name, Guid creator, Guid parent = default, bool isPublic = false, string? privateValue = null)
            {
                var row = new Holon { Id = Guid.NewGuid(), Name = name, Description = "x09 " + name, CreatedByAvatarId = creator,
                    ParentHolonId = parent, IsActive = true, IsPublic = isPublic, IsNewHolon = true,
                    MetaData = new() { ["rank"] = name.Length } };
                if (privateValue != null) row.MetaData["secret"] = privateValue;
                owned.Add(row.Id); return row;
            }
            var parent = Row("parent", owner);
            var childA = Row("child-a", owner, parent.Id); var childB = Row("child-b", owner, parent.Id, isPublic: true);
            var plain = Row("plain-root", owner); var encrypted = Row("encrypted-root", owner, privateValue: secret);
            var foreign = Row("foreign-root", stranger);
            async Task Seed(Guid actor, params Holon[] rows)
            {
                using var session = CosmicSession.Create(Manager(source, ownerKeys), (ICosmicQueryStorageProvider)source,
                    CosmicQueryReadAccess.OwnerOrPublic(actor).Result).Result;
                foreach (var row in rows) Assert.IsFalse(session.Add(row).IsError);
                var operation = Guid.NewGuid(); seedOperations.Add(operation);
                var saved = await session.SaveChangesAsync(new CosmicWriteOptions(operation));
                Assert.IsFalse(saved.IsError, saved.Message + saved.Exception); writes++;
            }
            await Seed(owner, parent, childA, childB, plain, encrypted);
            await Seed(stranger, foreign);
            timings["seed"] = clock.ElapsedMilliseconds;
            var planned = new[] { parent.Id, childA.Id, childB.Id, plain.Id, encrypted.Id };

            async Task<IHolon> Raw(IOASISStorageProvider store, Guid id)
            {
                var loaded = await store.LoadHolonAsync(id, loadChildren: false);
                Assert.IsFalse(loaded.IsError, loaded.Message + loaded.Exception); Assert.IsNotNull(loaded.Result); return loaded.Result;
            }
            string Envelope(IHolon record)
                => record.MetaData.Values.Select(value => value?.ToString()).Single(value => value?.StartsWith("oasis2:") == true)!;
            var rawEncrypted = await Raw(source, encrypted.Id);
            var sourceEnvelope = Envelope(rawEncrypted);
            Assert.IsFalse(StoredRecordJson.Serialize<IHolon>(rawEncrypted).Contains(secret), "The source stores private metadata encrypted.");
            var sourceBefore = new Dictionary<Guid, string>();
            foreach (var id in planned.Append(foreign.Id)) sourceBefore[id] = StoredRecordJson.Serialize<IHolon>(await Raw(source, id));
            checks++;

            target = await Open();
            var folder = Path.Combine(work, "x09-checkpoints");
            FileCosmicHolonMigrationCheckpointStore Store() => new(folder);
            var plan = new CosmicHolonMigrationPlan(Guid.NewGuid(), owner, "x09-" + sourceAuthority, sourceAuthority, targetAuthority, planned, 2);
            migrationOperations.AddRange(planned.Select(plan.OperationFor));
            Assert.AreEqual(3, plan.BatchCount);

            // 1. Foreign actor and foreign record are refused before any target write.
            var deniedActor = await new CosmicHolonMigrationJob(plan, source, target, Store()).RunAsync(stranger);
            Assert.IsTrue(deniedActor.IsError); Assert.AreEqual("COSMIC_MIGRATION_DENIED", deniedActor.ErrorCode);
            var foreignPlan = new CosmicHolonMigrationPlan(Guid.NewGuid(), owner, "x09-" + sourceAuthority, sourceAuthority, targetAuthority,
                new[] { plain.Id, foreign.Id }, 2);
            migrationOperations.AddRange(foreignPlan.HolonIds.Select(foreignPlan.OperationFor));
            var deniedRecord = await new CosmicHolonMigrationJob(foreignPlan, source, target, Store()).RunAsync(owner);
            Assert.IsTrue(deniedRecord.IsError); Assert.AreEqual("COSMIC_MIGRATION_DENIED", deniedRecord.ErrorCode);
            foreach (var id in planned.Append(foreign.Id))
            {
                var absent = await target.LoadHolonAsync(id, loadChildren: false);
                Assert.IsTrue(absent.IsError || absent.Result == null, "A refused migration writes nothing to the target.");
            }
            Assert.IsFalse(File.Exists(Store().PathFor(plan.MigrationId)));
            Assert.IsFalse(File.Exists(Store().PathFor(foreignPlan.MigrationId)));
            checks++;

            // 2. Injected crash after the third record commits at the target, before its batch checkpoint.
            var committedBeforeCrash = 0;
            var crashing = new CosmicHolonMigrationJob(plan, source, target, Store())
            {
                Observer = (step, id) =>
                {
                    if (step == CosmicHolonMigrationStep.RecordCommittedBeforeCheckpoint && ++committedBeforeCrash == 3) throw new InjectedMigrationCrash();
                    return Task.CompletedTask;
                }
            };
            clock.Restart();
            try
            {
                var unexpected = await crashing.RunAsync(owner);
                Assert.Fail("The injected crash did not occur: " + unexpected.ErrorCode + " " + unexpected.Message + unexpected.Exception);
            }
            catch (InjectedMigrationCrash) { }
            timings["run-until-crash"] = clock.ElapsedMilliseconds;
            Assert.AreEqual(3, committedBeforeCrash);
            var afterCrash = await Store().ReadAsync(plan);
            Assert.IsFalse(afterCrash.IsError, afterCrash.Message);
            Assert.AreEqual(1, afterCrash.Result.CompletedBatches); Assert.AreEqual(2, afterCrash.Result.Records.Count);
            Assert.IsNotNull((await target.LoadHolonAsync(planned[2], loadChildren: false)).Result, "The third record committed before the crash.");
            var partial = await CosmicHolonMigrationJob.ReconcileAsync(plan, source, target, Store());
            Assert.IsFalse(partial.IsError, partial.Message);
            Assert.IsFalse(partial.Result.IsEquivalent);
            CollectionAssert.AreEquivalent(new[] { planned[3], planned[4] }, partial.Result.Missing.ToArray());
            checks++;

            // 3. Restart: fresh target provider, fresh job and checkpoint store over the same durable folder.
            await Close(target); target = null; target = await Open();
            clock.Restart();
            var resumed = await new CosmicHolonMigrationJob(plan, source, target, Store()).RunAsync(owner);
            timings["resume"] = clock.ElapsedMilliseconds;
            Assert.IsFalse(resumed.IsError, resumed.ErrorCode + " " + resumed.Message + resumed.Exception);
            var report = resumed.Result;
            Assert.AreEqual(2, report.InitializationsThisRun, "Only the two never-committed records are written on resume.");
            Assert.AreEqual(1, report.RecoveredFromReceiptsThisRun, "The record committed before the crash is recovered from its receipt.");
            Assert.AreEqual(5, committedBeforeCrash + report.InitializationsThisRun, "Exactly one target initialization per planned record.");
            Assert.AreEqual(2, report.Attempts); Assert.AreEqual(3, report.CompletedBatches); Assert.AreEqual(5, report.CheckpointedRecords);
            Assert.AreEqual(0, report.DuplicateCheckpointEntries.Count); Assert.AreEqual(0, report.Missing.Count);
            Assert.AreEqual(0, report.Mismatched.Count, string.Join(";", report.Records.Select(r =>
                $"{r.HolonId}:{r.DigestEqual}/{r.RevisionEqual}/{r.ParentEqual}/{r.ChildMembershipEqual}/{r.PermissionsEqual}/{r.ReceiptCommitted}/{r.CheckpointDigestEqual}")));
            Assert.IsTrue(report.IsEquivalent, "Reconciliation must prove every planned record equal at the target.");
            var checkpoint = (await Store().ReadAsync(plan)).Result;
            CollectionAssert.AreEqual(planned, checkpoint.Records.Select(record => record.HolonId).ToArray(), "No gaps and no duplicates.");
            Assert.AreEqual(CosmicHolonMigrationRecordOutcome.RecoveredFromReceipt, checkpoint.Records[2].Outcome);
            var children = await target.LoadHolonsForParentAsync(parent.Id, loadChildren: false, recursive: false);
            Assert.IsFalse(children.IsError, children.Message);
            CollectionAssert.AreEquivalent(new[] { childA.Id, childB.Id }, children.Result.Select(child => child.Id).ToArray());
            var rerun = await new CosmicHolonMigrationJob(plan, source, target, Store()).RunAsync(owner);
            Assert.IsFalse(rerun.IsError, rerun.Message);
            Assert.AreEqual(0, rerun.Result.InitializationsThisRun); Assert.IsTrue(rerun.Result.IsEquivalent);
            Assert.AreEqual(report.Digest, rerun.Result.Digest, "The reconciliation digest is stable.");
            checks++;

            // 4. Encrypted metadata stays ciphertext and is decryptable only by the owner's key and read scope.
            var targetEncrypted = await Raw(target, encrypted.Id);
            Assert.IsFalse(StoredRecordJson.Serialize<IHolon>(targetEncrypted).Contains(secret), "The target stores no plaintext.");
            Assert.AreEqual(sourceEnvelope, Envelope(targetEncrypted), "The exact authenticated envelope is migrated.");
            var reader = target;
            CosmicSession Reader(HolonMetadataEncryptionPolicy policy, Guid actor)
                => CosmicSession.Create(Manager(reader, policy), (ICosmicQueryStorageProvider)reader, CosmicQueryReadAccess.OwnerOrPublic(actor).Result).Result;
            using (var ownerRead = Reader(ownerKeys, owner))
            {
                var found = await ownerRead.FindAsync<Holon>(encrypted.Id);
                Assert.IsFalse(found.IsError, found.Message + found.Exception);
                Assert.AreEqual(secret, found.Result.MetaData["secret"]?.ToString());
            }
            using (var strangerRead = Reader(ownerKeys, stranger))
            {
                var hidden = await strangerRead.FindAsync<Holon>(encrypted.Id);
                Assert.IsTrue(hidden.IsError || hidden.Result == null, "A foreign actor cannot read the owner's private record.");
            }
            using (var wrongKey = Reader(foreignKeys, owner))
            {
                var refused = await wrongKey.FindAsync<Holon>(encrypted.Id);
                Assert.IsTrue(refused.IsError || refused.Result?.MetaData.GetValueOrDefault("secret")?.ToString() != secret,
                    "Another key cannot decrypt the migrated envelope.");
            }
            checks++;

            // 5. The source is untouched, including the foreign record.
            foreach (var pair in sourceBefore)
                Assert.AreEqual(pair.Value, StoredRecordJson.Serialize<IHolon>(await Raw(source, pair.Key)), "Migration never mutates the source.");
            Assert.IsTrue(report.SourceRetained);
            checks++;

            // 6. A tampered target record is detected by reconciliation.
            await TamperTargetNameAsync(targetAuthority, mongoUri, targetDatabase, sqlitePath, neoTarget, plain.Id);
            var tampered = await CosmicHolonMigrationJob.ReconcileAsync(plan, source, target, Store());
            Assert.IsFalse(tampered.IsError, tampered.Message);
            Assert.IsFalse(tampered.Result.IsEquivalent);
            // A store that integrity-checks its own rows reports the tampered record as unreadable (missing);
            // others read it and report a digest mismatch. Either way exactly that record fails.
            var failed = tampered.Result.Records.Where(r => !r.Equivalent).ToArray();
            Assert.AreEqual(plain.Id, failed.Single().HolonId, string.Join(";", failed.Select(r => $"{r.HolonId}:{r.PresentAtTarget}/{r.DigestEqual}")));
            Assert.IsFalse(failed.Single().PresentAtTarget && failed.Single().DigestEqual);
            Assert.AreNotEqual(report.Digest, tampered.Result.Digest);
            checks++;
            timings["planned-records"] = planned.Length;
        }
        finally
        {
            if (target != null) await Close(target);
            if (mongo != null)
            {
                await mongo.DropDatabaseAsync(targetDatabase);
                using var names = await mongo.ListDatabaseNamesAsync();
                Assert.IsFalse((await names.ToListAsync()).Contains(targetDatabase));
            }
            if (sourceAuthority == ProviderType.Neo4jOASIS)
            {
                using var driver = GraphDatabase.Driver("bolt://127.0.0.1:17687", AuthTokens.Basic("neo4j", "oasis-local-test-only"));
                await using var session = driver.AsyncSession();
                var operations = seedOperations.Select(id => id.ToString("D")).ToArray();
                await (await session.RunAsync("MATCH (r:CosmicWriteReceipt) WHERE r.OperationId IN $operations DETACH DELETE r", new { operations })).ConsumeAsync();
            }
            if (targetAuthority == ProviderType.Neo4jOASIS)
            {
                using var driver = GraphDatabase.Driver(neoTarget, AuthTokens.Basic("neo4j", "oasis-local-test-only"));
                await using var session = driver.AsyncSession();
                var ids = owned.Select(id => id.ToString("D")).ToArray();
                var operations = migrationOperations.Select(id => id.ToString("D")).ToArray();
                foreach (var query in new[] { "MATCH (h:Holon) WHERE h.Id IN $ids DETACH DELETE h",
                    "MATCH (h:CosmicReplicaHead) WHERE h.HolonId IN $ids DETACH DELETE h",
                    "MATCH (h:OasisRecordVersion {Kind:'Holon'}) WHERE h.RecordId IN $ids DETACH DELETE h",
                    "MATCH (r:CosmicWriteReceipt) WHERE r.OperationId IN $operations DETACH DELETE r" })
                    await (await session.RunAsync(query, new { ids, operations })).ConsumeAsync();
                var remaining = await (await session.RunAsync(
                    "MATCH (n) WHERE (n:Holon AND n.Id IN $ids) OR (n:CosmicReplicaHead AND n.HolonId IN $ids) "
                    + "OR (n:CosmicWriteReceipt AND n.OperationId IN $operations) RETURN count(n) AS n", new { ids, operations })).SingleAsync();
                Assert.AreEqual(0L, remaining["n"].As<long>());
            }
        }
        return new NativeFixtureJourneyProof(checks, writes, new Dictionary<string, bool>
        {
            ["foreignActorAndRecordRefusedWithoutTargetWrite"] = true,
            ["injectedPostCommitCrashCheckpointedOneBatch"] = true,
            ["resumeRecoveredCommittedRecordFromReceipt"] = true,
            ["exactlyOneTargetInitializationPerRecord"] = true,
            ["noGapsNoDuplicates"] = true,
            ["perRecordDigestRevisionParentChildrenPermissionsVerified"] = true,
            ["encryptedMetadataCopiedAsCiphertextOwnerOnly"] = true,
            ["sourceUnchanged"] = true,
            ["reconciliationReportEquivalent"] = true,
            ["tamperedTargetRecordDetected"] = true,
            ["target:" + targetAuthority] = true
        });
    }

    private static async Task TamperTargetNameAsync(ProviderType authority, string mongoUri, string database, string sqlitePath, string neoTarget, Guid id)
    {
        switch (authority)
        {
            case ProviderType.MongoDBOASIS:
            {
                var holons = new MongoClient(mongoUri).GetDatabase(database).GetCollection<BsonDocument>("Holon");
                var filter = Builders<BsonDocument>.Filter.Or(
                    Builders<BsonDocument>.Filter.Eq("HolonId", id.ToString()),
                    Builders<BsonDocument>.Filter.Eq("HolonId", new BsonBinaryData(id, GuidRepresentation.Standard)),
                    Builders<BsonDocument>.Filter.Eq("HolonId", new BsonBinaryData(id, GuidRepresentation.CSharpLegacy)));
                var changed = await holons.UpdateOneAsync(filter, new BsonDocument("$set", new BsonDocument("Name", "tampered")));
                Assert.AreEqual(1L, changed.ModifiedCount, "Exactly one native target document is tampered.");
                break;
            }
            case ProviderType.SQLLiteDBOASIS:
            {
                using var connection = new Microsoft.Data.Sqlite.SqliteConnection("Data Source=" + sqlitePath + ";Pooling=False");
                await connection.OpenAsync();
                using var command = connection.CreateCommand();
                command.CommandText = "UPDATE Holon SET Name='tampered' WHERE Id=$id";
                command.Parameters.AddWithValue("$id", id.ToString());
                Assert.AreEqual(1, await command.ExecuteNonQueryAsync(), "Exactly one native target row is tampered.");
                break;
            }
            case ProviderType.Neo4jOASIS:
            {
                using var driver = GraphDatabase.Driver(neoTarget, AuthTokens.Basic("neo4j", "oasis-local-test-only"));
                await using var session = driver.AsyncSession();
                var row = await (await session.RunAsync("MATCH (h:Holon {Id:$id}) SET h.Name='tampered' RETURN count(h) AS n",
                    new { id = id.ToString("D") })).SingleAsync();
                Assert.AreEqual(1L, row["n"].As<long>(), "Exactly one native target node is tampered.");
                break;
            }
        }
    }
}
