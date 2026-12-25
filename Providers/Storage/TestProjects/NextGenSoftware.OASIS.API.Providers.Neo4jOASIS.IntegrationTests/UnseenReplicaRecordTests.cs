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
}
