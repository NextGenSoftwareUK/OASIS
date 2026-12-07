using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace NextGenSoftware.OASIS.ONET.IntegrationTests;

[TestClass]
public class SyncOverTcpIntegrationTests
{
    [TestMethod, TestCategory("Integration")]
    public async Task A_sync_exchange_round_trips_between_two_nodes_over_tcp()
    {
        var (sent, received) = await SyncOverTcp.ExchangeAsync();
        Assert.IsFalse(received.IsError, received.Message);
        Assert.AreEqual("after-" + sent.DeviceId.ToString("N"), received.Result.NextPullCheckpoint);
    }
}
