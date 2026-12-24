using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace NextGenSoftware.OASIS.Edge.NearbySync.IntegrationTests;

[TestClass]
public class GatewaySyncOverTcpIntegrationTests
{
    [TestMethod, TestCategory("Integration")]
    public async Task A_queued_operation_reaches_the_gateway_exactly_once()
    {
        var outcome = await GatewaySyncOverTcp.RunAsync();
        CollectionAssert.AreEqual(new[] { outcome.Queued }, outcome.GatewayReceived);
        Assert.AreEqual(1, outcome.Accepted);
        Assert.AreEqual(0, outcome.SentOnSecondCycle);
    }
}
