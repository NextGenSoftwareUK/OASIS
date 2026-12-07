using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace NextGenSoftware.OASIS.Web8.Core.IntegrationTests;

[TestClass]
public class MeshStorageIntegrationTests
{
    [TestMethod, TestCategory("Integration")]
    public async Task A_mesh_persists_and_routes_by_lowest_latency()
    {
        var outcome = await MeshStorage.RunAsync();
        Assert.AreEqual(3, outcome.Nodes);
        CollectionAssert.AreEqual(outcome.Expected, outcome.Route);
    }
}
