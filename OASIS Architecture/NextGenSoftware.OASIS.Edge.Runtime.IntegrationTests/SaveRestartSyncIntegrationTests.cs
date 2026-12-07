using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace NextGenSoftware.OASIS.Edge.Runtime.IntegrationTests;

[TestClass]
public class SaveRestartSyncIntegrationTests
{
    [TestMethod, TestCategory("Integration")]
    public async Task A_save_survives_a_restart_and_is_delivered_once()
    {
        var outcome = await SaveRestartSync.RunAsync();
        CollectionAssert.AreEqual(new[] { outcome.Saved }, outcome.Delivered);
        Assert.AreEqual(1, outcome.Accepted);
        Assert.AreEqual(0, outcome.PendingAfterSync);
    }
}
