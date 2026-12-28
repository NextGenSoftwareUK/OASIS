using System;
using System.Threading.Tasks;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using NextGenSoftware.OASIS.API.Core.Enums;

namespace NextGenSoftware.OASIS.API.Providers.Neo4jOASIS.IntegrationTests;

[TestClass]
public class UnseenReplicaRecordTests
{
    [TestMethod]
    [TestCategory("UnseenReplicaRecord")]
    public async Task Neo4jReplicaTakesALaterVersionOfARecordItHasNeverSeen()
    {
        var uri = Environment.GetEnvironmentVariable("OASIS_UNSEEN_REPLICA_NEO4J")
            ?? throw new InvalidOperationException("OASIS_UNSEEN_REPLICA_NEO4J must name a disposable Neo4j server.");
        await UnseenReplicaRecordScenario.RunAsync(new NextGenSoftware.OASIS.API.Providers.Neo4jOASIS.Neo4jOASIS(uri, "neo4j", "oasis-local-test-only"), ProviderType.Neo4jOASIS);
    }

    // These compare the whole disposable graph, so nothing else may write to it meanwhile.
    [TestMethod, DoNotParallelize]
    [TestCategory("UnseenReplicaRecord")]
    public Task Neo4jAcknowledgesARepeatedHeldDeliveryAndWritesNothing()
        => OnDisposableServerAsync((target, stored) =>
            UnseenReplicaRecordScenario.RepeatedHeldDeliveryAsync(target, ProviderType.Neo4jOASIS, stored));

    [TestMethod, DoNotParallelize]
    [TestCategory("UnseenReplicaRecord")]
    public Task Neo4jRefusesAnotherVersionIdAtTheHeldVersion()
        => OnDisposableServerAsync(UnseenReplicaRecordScenario.HeldVersionUnderAnotherVersionIdIsRefusedAsync);

    [TestMethod, DoNotParallelize]
    [TestCategory("UnseenReplicaRecord")]
    public Task Neo4jRefusesAChangedNameUnderTheHeldVersionId()
        => OnDisposableServerAsync(UnseenReplicaRecordScenario.HeldVersionIdWithChangedNameIsRefusedAsync);

    private static async Task OnDisposableServerAsync(
        Func<NextGenSoftware.OASIS.API.Providers.Neo4jOASIS.Neo4jOASIS, Func<Task<string>>, Task> test)
    {
        var uri = Environment.GetEnvironmentVariable("OASIS_UNSEEN_REPLICA_NEO4J")
            ?? throw new InvalidOperationException("OASIS_UNSEEN_REPLICA_NEO4J must name a disposable Neo4j server.");
        await using var driver = Neo4j.Driver.GraphDatabase.Driver(uri, Neo4j.Driver.AuthTokens.Basic("neo4j", "oasis-local-test-only"));
        async Task<string> Stored()
        {
            await using var session = driver.AsyncSession();
            var cursor = await session.RunAsync("MATCH (n) RETURN elementId(n) AS id, labels(n) AS labels, properties(n) AS values ORDER BY id");
            var text = new System.Text.StringBuilder();
            while (await cursor.FetchAsync())
            {
                var values = new System.Collections.Generic.SortedDictionary<string, object>(StringComparer.Ordinal);
                foreach (var pair in (System.Collections.Generic.IDictionary<string, object>)cursor.Current["values"])
                    values.Add(pair.Key, pair.Value);
                text.AppendLine(Newtonsoft.Json.JsonConvert.SerializeObject(
                    new { id = cursor.Current["id"], labels = cursor.Current["labels"], values }));
            }
            Assert.AreNotEqual(0, text.Length);
            return text.ToString();
        }
        await test(new NextGenSoftware.OASIS.API.Providers.Neo4jOASIS.Neo4jOASIS(uri, "neo4j", "oasis-local-test-only"), Stored);
    }
}
