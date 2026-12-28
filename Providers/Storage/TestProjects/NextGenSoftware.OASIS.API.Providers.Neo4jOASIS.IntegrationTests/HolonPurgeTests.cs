using Microsoft.VisualStudio.TestTools.UnitTesting;
using Neo4j.Driver;
using NextGenSoftware.OASIS.API.Core.Enums;
using NextGenSoftware.OASIS.API.Core.Holons;
using NextGenSoftware.OASIS.API.Core.Interfaces;
using NextGenSoftware.OASIS.API.Core.Queries;
using NextGenSoftware.OASIS.Providers.Shared.KeyValueStorage;
using Provider = NextGenSoftware.OASIS.API.Providers.Neo4jOASIS.Neo4jOASIS;
using SqliteProvider = NextGenSoftware.OASIS.API.Providers.SQLLiteDBOASIS.SQLLiteDBOASIS;

namespace NextGenSoftware.OASIS.API.Providers.Neo4jOASIS.IntegrationTests;

// Runs only against the disposable local container and purges only ids this class creates.
[TestClass, DoNotParallelize]
public class HolonPurgeTests
{
    private const string Uri = "bolt://127.0.0.1:17687", Password = "oasis-local-test-only";

    [TestMethod, TestCategory("HolonPurge")]
    public async Task PurgeRemovesEveryCopyKeepsOtherQueuedRecordsAndRefusesTheIdAgain()
    {
        const string secret = "purge-secret-content";
        using var driver = Driver();
        var provider = await Activate();
        var child = new Holon { Id = Guid.NewGuid(), Name = "purge-kept-child" };
        var root = new Holon { Id = Guid.NewGuid(), Name = secret, Children = new List<IHolon> { child } };
        var written = await provider.ExecuteReplicatingHolonWriteAsync(Create(root, ProviderType.Neo4jOASIS),
            new HolonReplicationEnrollment("purge-source-" + root.Id, new[] { "target" }), CancellationToken.None);
        Assert.IsFalse(written.IsError, written.Message);
        root.Description = secret;
        Assert.IsFalse((await provider.SaveHolonAsync((IHolon)root, saveChildren: false)).IsError);

        var subject = await provider.GetPurgeSubjectAsync(root.Id, CancellationToken.None);
        Assert.IsTrue(subject.Exists);
        var outcome = await provider.PurgeHolonAsync(root.Id, CancellationToken.None);

        Assert.AreEqual(HolonPurgeStoreState.Purged, outcome.State, outcome.Message);
        Assert.AreEqual(subject.VersionCount, outcome.VersionsRemoved);
        Assert.AreEqual(0L, await Count(driver, "MATCH (n) WHERE any(k IN keys(n) WHERE CASE WHEN n[k] IS :: STRING THEN n[k] CONTAINS $value WHEN n[k] IS :: LIST<STRING> THEN any(x IN n[k] WHERE x CONTAINS $value) ELSE false END) RETURN count(n) AS count", secret));
        var queued = await Text(driver, "MATCH (o:CosmicHolonOutbox) WHERE o.PayloadJson CONTAINS $value RETURN o.PayloadJson AS value", child.Id.ToString());
        CollectionAssert.AreEqual(new[] { child.Id }, CommittedHolonReplicaPayload.Read(queued.Single()).Roots.Select(r => r.Id).ToArray());
        Assert.AreEqual(1L, await Count(driver, "MATCH (p:CosmicPurgedHolon {HolonId:$value}) WHERE size(keys(p))=3 RETURN count(p) AS count", root.Id.ToString()));

        var again = await provider.SaveHolonAsync((IHolon)new Holon { Id = root.Id, Name = secret }, saveChildren: false);
        Assert.IsTrue(again.IsError);
        Assert.AreEqual(0L, await Count(driver, "MATCH (h:Holon {Id:$value}) RETURN count(h) AS count", root.Id.ToString()));
        Assert.AreEqual(HolonPurgeStoreState.NothingToPurge, (await provider.PurgeHolonAsync(root.Id, CancellationToken.None)).State);
    }

    [TestMethod, TestCategory("HolonPurge")]
    public async Task PurgeMarkerStopsAStoreThatWasOffFromApplyingTheReplica()
    {
        var path = Path.Combine(Path.GetTempPath(), "oasis-purge-" + Guid.NewGuid().ToString("N") + ".db");
        try
        {
            var record = new Holon { Id = Guid.NewGuid(), Name = "purge-replica-secret" };
            string payload;
            using (var source = new SqliteProvider($"Data Source={path};Pooling=False"))
            {
                Assert.IsFalse((await source.ActivateProviderAsync()).IsError);
                Assert.IsFalse((await source.ExecuteReplicatingHolonWriteAsync(Create(record, ProviderType.SQLLiteDBOASIS),
                    new HolonReplicationEnrollment("source", new[] { "target" }), CancellationToken.None)).IsError);
                using var connection = new Microsoft.Data.Sqlite.SqliteConnection($"Data Source={path};Pooling=False");
                connection.Open();
                using var command = connection.CreateCommand();
                command.CommandText = "SELECT PayloadJson FROM CosmicHolonOutbox";
                payload = (string)command.ExecuteScalar()!;
            }
            using var driver = Driver();
            var target = await Activate();
            Assert.AreEqual(HolonPurgeStoreState.NothingToPurge, (await target.PurgeHolonAsync(record.Id, CancellationToken.None)).State);

            var applied = await target.ApplyCommittedHolonReplicaAsync(CommittedHolonReplicaPayload.Read(payload));

            Assert.IsTrue(applied.IsError);
            StringAssert.Contains(applied.Message + applied.Exception, "COSMIC_HOLON_PURGED");
            Assert.AreEqual(0L, await Count(driver, "MATCH (h:Holon {Id:$value}) RETURN count(h) AS count", record.Id.ToString()));
        }
        finally { File.Delete(path); }
    }

    private static IDriver Driver()
    {
        Assert.AreEqual(Uri, Environment.GetEnvironmentVariable("OASIS_OWNED_NEO4J_URI"), "The disposable Neo4j container is required.");
        return GraphDatabase.Driver(Uri, AuthTokens.Basic("neo4j", Password));
    }

    private static async Task<Provider> Activate()
    {
        var provider = new Provider(Uri, "neo4j", Password);
        var activated = await provider.ActivateProviderAsync();
        Assert.IsFalse(activated.IsError, activated.Message);
        return provider;
    }

    private static ConditionalHolonWriteRequest Create(Holon root, ProviderType authority)
    {
        var nodes = new[] { (IHolon)root }.Concat(root.Children).ToArray();
        return new(new ConditionalHolonWrite(Guid.NewGuid(), Guid.NewGuid(), authority,
            nodes.Select(row => new HolonWriteCondition(row.Id, null))), ConditionalHolonOperation.Save, new[] { root });
    }

    private static async Task<long> Count(IDriver driver, string query, string value)
    {
        await using var session = driver.AsyncSession();
        return (await (await session.RunAsync(query, new { value })).SingleAsync())["count"].As<long>();
    }

    private static async Task<List<string>> Text(IDriver driver, string query, string value)
    {
        await using var session = driver.AsyncSession();
        return await (await session.RunAsync(query, new { value })).ToListAsync(row => row["value"].As<string>());
    }
}
