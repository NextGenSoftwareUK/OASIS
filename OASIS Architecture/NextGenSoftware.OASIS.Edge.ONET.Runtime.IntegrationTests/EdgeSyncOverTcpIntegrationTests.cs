using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace NextGenSoftware.OASIS.Edge.ONET.Runtime.IntegrationTests;

[TestClass]
public class EdgeSyncOverTcpIntegrationTests
{
    [TestMethod, TestCategory("Integration")]
    public async Task The_edge_runtime_discovers_the_host_and_synchronizes_over_tcp()
    {
        var (started, exchanges, bindings) = await EdgeSyncOverTcp.RunAsync();
        Assert.IsFalse(started.IsError, started.Message);
        Assert.AreEqual(1, bindings);
        Assert.AreEqual(1, exchanges);
    }
}
