using Microsoft.VisualStudio.TestTools.UnitTesting;
using NextGenSoftware.OASIS.HyperDrive.Synchronization.TestHarness;

namespace NextGenSoftware.OASIS.HyperDrive.Synchronization.IntegrationTests;

[TestClass]
public class SynchronizationIntegrationTests
{
    [TestMethod, TestCategory("Integration")]
    public async Task Offline_edit_reaches_a_second_device_through_the_hosted_node() => await SyncRoundTrip.RunAsync();
}
