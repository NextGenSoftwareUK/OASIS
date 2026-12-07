using IpfsHttpClient.TestHarness;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace IpfsHttpClient.IntegrationTests;

[TestClass]
public class DaemonRoundTripTests
{
    [TestMethod, TestCategory("Integration")]
    public Task Content_added_to_a_real_daemon_reads_back() => DaemonRoundTrip.RunAsync();
}
