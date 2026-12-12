using Microsoft.VisualStudio.TestTools.UnitTesting;
using Neo4j.Driver;
using NextGenSoftware.OASIS.API.Core.Enums;
using NextGenSoftware.OASIS.API.Core.Holons;
using NextGenSoftware.OASIS.API.Core.Interfaces;
using NextGenSoftware.OASIS.API.Core.Managers;
using NextGenSoftware.OASIS.API.Core.Queries;
using NextGenSoftware.OASIS.API.DNA;
using Provider = NextGenSoftware.OASIS.API.Providers.Neo4jOASIS.Neo4jOASIS;

namespace NextGenSoftware.OASIS.API.Providers.Neo4jOASIS.UnitTests;

[TestClass]
public class Neo4jReadActivationNativeTests
{
    [TestMethod]
    public async Task ColdReadEnrollmentQueriesExistingHolonAndRefusesLegacyWithoutRepair()
    {
        Assert.AreEqual("true", Environment.GetEnvironmentVariable("GITHUB_ACTIONS"));
        var endpoint = Environment.GetEnvironmentVariable("OASIS_NEO4J_READ_ACTIVATION_URI");
        Assert.IsTrue(Uri.TryCreate(endpoint, UriKind.Absolute, out var uri));
        Assert.AreEqual("bolt", uri!.Scheme);
        Assert.AreEqual("127.0.0.1", uri.Host);
        Assert.IsTrue(uri.Port > 0);
        const string password = "oasis-fixture-only";
        var id = Guid.NewGuid();
        var legacyId = Guid.NewGuid();
        var actor = Guid.NewGuid();
        var writer = new Provider(endpoint!, "neo4j", password);
        var reader = new Provider(endpoint!, "neo4j", password);
        using var observer = GraphDatabase.Driver(uri, AuthTokens.Basic("neo4j", password));
        using var observation = observer.AsyncSession();
        async Task<string> Snapshot()
        {
            var row = await (await observation.RunAsync(
                "MATCH (h:Holon {Id:$id}) MATCH (h)-[p:HAS_CQL_PROJECTION]->(h) "
                + "RETURN h.SnapshotJson AS snapshot,coalesce(h.ProviderRevisionId,'') AS revision,"
                + "coalesce(p.ProviderRevisionId,'') AS projectionRevision,p.SchemaVersion AS schema",
                new { id = id.ToString() })).SingleAsync();
            return System.Text.Json.JsonSerializer.Serialize(new[] {
                row["snapshot"].As<string>(), row["revision"].As<string>(),
                row["projectionRevision"].As<string>(), row["schema"].As<long>().ToString() });
        }
        try
        {
            var initial = await (await observation.RunAsync("MATCH (h:Holon) RETURN count(h) AS count")).SingleAsync();
            Assert.AreEqual(0L, initial["count"].As<long>(), "Only a fresh isolated CI service is admitted.");
            var activated = await writer.ActivateProviderAsync();
            Assert.IsFalse(activated.IsError, activated.Message);
            var saved = await writer.SaveHolonAsync(new Holon {
                Id = id, Name = "owned cold CQL read", CreatedByAvatarId = actor, IsActive = true
            }, saveChildren: false);
            Assert.IsFalse(saved.IsError, saved.Message);
            var before = await Snapshot();
            Assert.IsFalse((await writer.DeActivateProviderAsync()).IsError);
            var enrollment = await reader.ActivateQuerySourceAsync();
            Assert.IsFalse(enrollment.IsError, enrollment.Message);
            Assert.IsTrue(reader.IsQuerySourceActivated);
            Assert.IsFalse(reader.IsProviderActivated);
            var access = CosmicQueryReadAccess.OwnerPublicOrShared(actor, Array.Empty<Guid>(), false);
            Assert.IsFalse(access.IsError, access.Message);
            var query = CosmicQuery<Holon>.Create().Where(h => h.Id == id).WithReadAccess(access.Result);
            Assert.IsFalse(query.IsError, query.Message);
            var plan = CosmicQueryPlanner.Plan(query.Result, ProviderType.Neo4jOASIS,
                new[] { new CosmicQueryTarget(ProviderType.Neo4jOASIS, Provider.CqlCapabilities) });
            Assert.IsFalse(plan.IsError, plan.Message);
            var read = await ((ICosmicQueryStorageProvider)reader).ExecuteCosmicQueryAsync(plan.Result);
            Assert.IsFalse(read.IsError, read.Message);
            Assert.AreEqual(id, read.Result.Single().Id);
            // Exercise the shipping SDK/manager path too, and make removal of the
            // session SDK a compile failure rather than a silently accepted pin.
            var dna = new OASISDNA();
            dna.OASIS.HyperDriveMode = HyperDriveModes.V2;
            dna.OASIS.StorageProviders = new StorageProviderSettings { LogSwitchingProviders = false };
            var registry = new ProviderManager(null, dna) {
                IsAutoFailOverEnabled = false, IsAutoReplicationEnabled = false, IsAutoLoadBalanceEnabled = false
            };
            var manager = new HolonManager(null, dna, registry);
            var created = CosmicSession.Create(manager, (ICosmicQueryStorageProvider)reader, access.Result);
            Assert.IsFalse(created.IsError, created.Message);
            using (var managed = created.Result)
            {
                Assert.IsFalse(managed.SetDefaultReadOnly(true).IsError);
                var managedQuery = managed.Query<Holon>();
                Assert.IsFalse(managedQuery.IsError, managedQuery.Message);
                var filtered = managedQuery.Result.Where(h => h.Id == id);
                Assert.IsFalse(filtered.IsError, filtered.Message);
                var managedRead = await managed.ReadAsync(filtered.Result);
                Assert.IsFalse(managedRead.IsError, managedRead.Message);
                Assert.AreEqual(id, managedRead.Result.Single().Id);
                var entries = managed.GetEntries();
                Assert.IsFalse(entries.IsError, entries.Message);
                Assert.IsTrue(entries.Result.Single().IsReadOnly);
                Assert.IsFalse(managed.HasChanges().Result);
            }
            Assert.IsFalse(reader.IsProviderActivated, "SDK reads cannot activate write-capable storage.");
            Assert.AreEqual(before, await Snapshot(), "Read enrollment/query must preserve native values and revisions.");

            // This deliberately incomplete record exists only in the fresh owned CI database.
            await (await observation.RunAsync("CREATE (:Holon {Id:$id})", new { id = legacyId.ToString() })).ConsumeAsync();
            var refused = await reader.ActivateQuerySourceAsync();
            Assert.IsTrue(refused.IsError);
            Assert.AreEqual("CQL_SCHEMA_UPGRADE_REQUIRED", refused.ErrorCode);
            Assert.IsFalse(reader.IsQuerySourceActivated);
            var legacy = await (await observation.RunAsync(
                "MATCH (h:Holon {Id:$id}) OPTIONAL MATCH (h)-[p:HAS_CQL_PROJECTION]->(h) RETURN count(p) AS count",
                new { id = legacyId.ToString() })).SingleAsync();
            Assert.AreEqual(0L, legacy["count"].As<long>(), "Read verification cannot repair legacy data.");
            Assert.AreEqual(before, await Snapshot());
        }
        finally
        {
            Assert.IsFalse((await reader.DeActivateProviderAsync()).IsError);
            Assert.IsFalse((await writer.DeActivateProviderAsync()).IsError);
            await (await observation.RunAsync("MATCH (h:Holon) WHERE h.Id IN $ids DETACH DELETE h",
                new { ids = new[] { id.ToString(), legacyId.ToString() } })).ConsumeAsync();
            var remaining = await (await observation.RunAsync(
                "MATCH (h:Holon) WHERE h.Id IN $ids RETURN count(h) AS count",
                new { ids = new[] { id.ToString(), legacyId.ToString() } })).SingleAsync();
            Assert.AreEqual(0L, remaining["count"].As<long>());
        }
    }

    /// <summary>A holon moved to a concrete partition keeps a locator Holon node with no projection of its own;
    /// its projection lives on the one HAS_CONCRETE_PAYLOAD partition node. Read-only activation must accept
    /// that layout, and still refuse a locator whose payload projection is missing or that kept its own.</summary>
    [TestMethod]
    public async Task ConcreteLocatorsAreVerifiedThroughTheirPayloadProjection()
    {
        Assert.AreEqual("true", Environment.GetEnvironmentVariable("GITHUB_ACTIONS"));
        var endpoint = Environment.GetEnvironmentVariable("OASIS_NEO4J_READ_ACTIVATION_URI");
        Assert.IsTrue(Uri.TryCreate(endpoint, UriKind.Absolute, out var uri));
        Assert.AreEqual("127.0.0.1", uri!.Host);
        const string password = "oasis-fixture-only";
        const string partition = "CosmicConcreteReadActivationFixture";
        var ordinary = Guid.NewGuid();
        var moved = Guid.NewGuid();
        var actor = Guid.NewGuid();
        var writer = new Provider(endpoint!, "neo4j", password);
        var reader = new Provider(endpoint!, "neo4j", password);
        using var observer = GraphDatabase.Driver(uri, AuthTokens.Basic("neo4j", password));
        using var observation = observer.AsyncSession();
        async Task Run(string cypher) => await (await observation.RunAsync(cypher, new { id = moved.ToString() })).ConsumeAsync();
        try
        {
            var initial = await (await observation.RunAsync("MATCH (h:Holon) RETURN count(h) AS count")).SingleAsync();
            Assert.AreEqual(0L, initial["count"].As<long>(), "Only a fresh isolated CI service is admitted.");
            Assert.IsFalse((await writer.ActivateProviderAsync()).IsError);
            foreach (var id in new[] { ordinary, moved })
                Assert.IsFalse((await writer.SaveHolonAsync(new Holon {
                    Id = id, Name = "concrete locator fixture", CreatedByAvatarId = actor, IsActive = true }, saveChildren: false)).IsError);
            Assert.IsFalse((await writer.DeActivateProviderAsync()).IsError);

            // The same native layout NeoConcreteTypeStorage.MoveWrittenPayloadAsync produces.
            await Run("MATCH (g:Holon {Id:$id})-[p:HAS_CQL_PROJECTION]->(g) "
                + "MERGE (v:" + partition + " {Id:$id}) SET v=properties(g),v.ConcreteRoute='route-1' "
                + "CREATE (v)-[vp:HAS_CQL_PROJECTION]->(v) SET vp=properties(p) "
                + "MERGE (g)-[:HAS_CONCRETE_PAYLOAD]->(v) "
                + "SET g={Id:g.Id,ProviderKey:g.ProviderKey,ProviderRevisionId:g.ProviderRevisionId,ConcreteRoute:'route-1'} DELETE p");

            var accepted = await reader.ActivateQuerySourceAsync();
            Assert.IsFalse(accepted.IsError, accepted.ErrorCode + " " + accepted.Message);
            Assert.IsTrue(reader.IsQuerySourceActivated);

            await Run("MATCH (v:" + partition + " {Id:$id})-[vp:HAS_CQL_PROJECTION]->(v) DELETE vp");
            var missing = await reader.ActivateQuerySourceAsync();
            Assert.AreEqual("CQL_SCHEMA_UPGRADE_REQUIRED", missing.ErrorCode, "A locator without a payload projection is not query-ready.");

            await Run("MATCH (v:" + partition + " {Id:$id}) CREATE (v)-[vp:HAS_CQL_PROJECTION]->(v) "
                + "SET vp.SchemaVersion=3,vp.ProviderRevisionId=v.ProviderRevisionId "
                + "WITH v MATCH (g:Holon {Id:$id}) CREATE (g)-[:HAS_CQL_PROJECTION]->(g)");
            var duplicated = await reader.ActivateQuerySourceAsync();
            Assert.AreEqual("CQL_SCHEMA_UPGRADE_REQUIRED", duplicated.ErrorCode, "A locator must not also own a projection.");
        }
        finally
        {
            Assert.IsFalse((await reader.DeActivateProviderAsync()).IsError);
            await (await observation.RunAsync("MATCH (n) WHERE (n:Holon OR n:" + partition + ") AND n.Id IN $ids DETACH DELETE n",
                new { ids = new[] { ordinary.ToString(), moved.ToString() } })).ConsumeAsync();
        }
    }
}
