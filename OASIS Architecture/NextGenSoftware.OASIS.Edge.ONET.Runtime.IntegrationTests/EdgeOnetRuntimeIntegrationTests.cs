using Microsoft.VisualStudio.TestTools.UnitTesting;
using NextGenSoftware.OASIS.Edge.ONET.Runtime.TestHarness;

namespace NextGenSoftware.OASIS.Edge.ONET.Runtime.IntegrationTests;

[TestClass]
public class EdgeOnetRuntimeIntegrationTests
{
    [TestMethod, TestCategory("Integration")]
    public async Task Edge_runtime_starts_and_synchronizes_over_ONET() => await EdgeOnetRuntimeRoundTrip.RunAsync();
}
