using System.Linq;
using System.Reflection;
using System.Threading.Tasks;
using FluentAssertions;
using NextGenSoftware.OASIS.API.ONODE.Core.Network;
using Xunit;

namespace NextGenSoftware.OASIS.API.ONODE.Core.UnitTests
{
    /// <summary>
    /// Regression tests for real mDNS discovery. Previously SendMDNSQueryAsync was a stub that always
    /// returned an empty MDNSResponse, and there was no responder at all - so mDNS could never find a node
    /// even on the same machine. The real UDP exchange is covered by ONETMdnsMulticastTests in the integration
    /// project; a unit test never joins a multicast group.
    /// </summary>
    public class ONETMdnsTests
    {
        private static object InvokePrivate(object target, string methodName, params object[] args)
        {
            var method = target.GetType().GetMethod(methodName, BindingFlags.NonPublic | BindingFlags.Instance);
            return method!.Invoke(target, args)!;
        }

        [Fact]
        public void StartMdnsResponder_OnALoopbackNode_OpensNoMulticastSocket()
        {
            var node = new ONETDiscovery(storageProvider: null) { MdnsAdvertisedAddress = "127.0.0.1:9999" };
            node.StartMdnsResponder();

            typeof(ONETDiscovery).GetField("_mdnsResponderClient", BindingFlags.NonPublic | BindingFlags.Instance)!
                .GetValue(node).Should().BeNull();
        }

        [Fact]
        public void DnsPacketEncoding_QueryThenResponse_RoundTripsWithoutNetworking()
        {
            // Isolates the pure DNS packet encode/parse logic from any real networking, so a failure here
            // means a parsing bug, while a pass + a failing live-multicast test means the test environment's
            // network stack doesn't support multicast (common in sandboxed/virtualized CI).
            var discoveryType = typeof(ONETDiscovery);

            var buildQuery = discoveryType.GetMethod("BuildPtrQuery", BindingFlags.NonPublic | BindingFlags.Static);
            var buildResponse = discoveryType.GetMethod("BuildServiceResponse", BindingFlags.NonPublic | BindingFlags.Static);
            var parseQuestion = discoveryType.GetMethod("TryParseFirstQuestionName", BindingFlags.NonPublic | BindingFlags.Static);
            var parseAnswer = discoveryType.GetMethod("TryParseFirstPtrAnswer", BindingFlags.NonPublic | BindingFlags.Static);
            var parseService = discoveryType.GetMethod("TryParseServiceResponse", BindingFlags.NonPublic | BindingFlags.Static);

            var queryBytes = (byte[])buildQuery!.Invoke(null, new object[] { "_onet._tcp.local" })!;
            var parsedQuestionName = (string?)parseQuestion!.Invoke(null, new object[] { queryBytes });
            parsedQuestionName.Should().Be("_onet._tcp.local");

            // BuildServiceResponse emits PTR + SRV + A records (standard RFC 6762/6763 DNS-SD)
            var responseBytes = (byte[])buildResponse!.Invoke(null, new object[] { "127.0.0.1", 9999 })!;

            // The PTR answer should resolve to the instance name
            var parsedInstance = (string?)parseAnswer!.Invoke(null, new object[] { responseBytes });
            parsedInstance.Should().Contain("_onet._tcp.local");

            // TryParseServiceResponse should extract host+port from SRV+A chain
            var parsedServiceArgs = new object[] { responseBytes, null!, 0 };
            var parsedService = (bool)parseService!.Invoke(null, parsedServiceArgs)!;
            parsedService.Should().BeTrue("SRV+A records should be present in the response");
            parsedServiceArgs[1].Should().Be("127.0.0.1");
            parsedServiceArgs[2].Should().Be(9999);
        }

        [Fact]
        public async Task SendMDNSQueryAsync_NoResponderRunning_ReturnsEmptyHonestly()
        {
            var querier = new ONETDiscovery(storageProvider: null);
            var query = new MDNSQuery { ServiceType = "_onet._tcp.local", Timeout = 500 };

            var resultTask = (Task<MDNSResponse>)InvokePrivate(querier, "SendMDNSQueryAsync", query);
            var response = await resultTask;

            response.Services.Should().BeEmpty();
        }
    }
}
