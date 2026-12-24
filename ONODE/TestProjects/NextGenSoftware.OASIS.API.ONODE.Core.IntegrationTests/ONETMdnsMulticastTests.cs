using System.Net;
using System.Reflection;
using System.Threading.Tasks;
using FluentAssertions;
using NextGenSoftware.OASIS.API.ONODE.Core.Network;
using Xunit;

namespace NextGenSoftware.OASIS.API.ONODE.Core.IntegrationTests
{
    /// <summary>A real mDNS responder and querier over the 224.0.0.251:5353 multicast group. CI only.</summary>
    public class ONETMdnsMulticastTests
    {
        private static object InvokePrivate(object target, string methodName, params object[] args)
            => target.GetType().GetMethod(methodName, BindingFlags.NonPublic | BindingFlags.Instance)!.Invoke(target, args)!;

        [Fact]
        public async Task SendMDNSQueryAsync_RealResponderRunning_DiscoversItOverRealMulticastUdp()
        {
            ONETListenAddress.HostOverride = IPAddress.Any; // real multicast needs a real interface
            var responderNode = new ONETDiscovery(storageProvider: null) { MdnsAdvertisedAddress = "127.0.0.1:9999" };
            responderNode.StartMdnsResponder();

            try
            {
                await Task.Delay(300); // let the responder join the multicast group

                var querier = new ONETDiscovery(storageProvider: null);
                var query = new MDNSQuery { ServiceType = "_onet._tcp.local", Timeout = 2000 };

                var resultTask = (Task<MDNSResponse>)InvokePrivate(querier, "SendMDNSQueryAsync", query);
                var response = await resultTask;

                response.Services.Should().Contain(s => s.Address == "127.0.0.1" && s.Port == 9999);
            }
            finally
            {
                responderNode.StopMdnsResponder();
                ONETListenAddress.HostOverride = IPAddress.Loopback;
            }
        }
    }
}
