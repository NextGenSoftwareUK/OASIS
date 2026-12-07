using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace NextGenSoftware.OASIS.API.Native.Integrated.EndPoint.Edge.IntegrationTests;

[TestClass]
public class OfflineSaveThenSyncIntegrationTests
{
    [TestMethod, TestCategory("Integration")]
    public async Task An_offline_save_is_delivered_over_http_when_the_device_goes_online()
    {
        var outcome = await OfflineSaveThenSync.RunAsync();
        CollectionAssert.AreEqual(new[] { outcome.Saved }, outcome.Delivered);
        Assert.AreEqual("/api/hyperdrive/sync/exchange", outcome.RequestPath);
        Assert.AreEqual(1, outcome.Accepted);
    }
}
