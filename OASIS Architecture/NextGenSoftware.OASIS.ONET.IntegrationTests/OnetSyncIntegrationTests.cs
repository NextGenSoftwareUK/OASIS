using Microsoft.VisualStudio.TestTools.UnitTesting;
using NextGenSoftware.OASIS.ONET.TestHarness;

namespace NextGenSoftware.OASIS.ONET.IntegrationTests;

[TestClass]
public class OnetSyncIntegrationTests
{
    [TestMethod, TestCategory("Integration")]
    public async Task Edge_edit_reaches_the_hosted_node_over_ONET() => await OnetSyncRoundTrip.RunAsync();
}
