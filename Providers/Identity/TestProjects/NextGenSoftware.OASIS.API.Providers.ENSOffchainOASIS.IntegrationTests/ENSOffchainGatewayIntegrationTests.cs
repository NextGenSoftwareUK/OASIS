using System;
using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Threading.Tasks;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace NextGenSoftware.OASIS.API.Providers.ENSOffchainOASIS.IntegrationTests
{
    /// <summary>
    /// The provider talks to a real HTTP gateway end to end: activation, resolution, and failure when the gateway is gone.
    /// Signed: Tess (Claude).
    /// </summary>
    [TestClass]
    public class ENSOffchainGatewayIntegrationTests
    {
        private static (HttpListener Listener, string Url) StartGateway()
        {
            var probe = new TcpListener(IPAddress.Loopback, 0);
            probe.Start();
            var port = ((IPEndPoint)probe.LocalEndpoint).Port;
            probe.Stop();
            var url = $"http://127.0.0.1:{port}/";
            var listener = new HttpListener();
            listener.Prefixes.Add(url);
            listener.Start();
            _ = Task.Run(async () =>
            {
                while (listener.IsListening)
                {
                    HttpListenerContext c;
                    try { c = await listener.GetContextAsync(); } catch { return; }
                    var ok = c.Request.Url.AbsolutePath == "/ns/ens/vitalik.eth";
                    c.Response.StatusCode = ok ? 200 : 404;
                    var bytes = Encoding.UTF8.GetBytes(ok ? "{\"identity\":\"vitalik.eth\",\"displayName\":\"Vitalik\"}" : "{}");
                    await c.Response.OutputStream.WriteAsync(bytes, 0, bytes.Length);
                    c.Response.Close();
                }
            });
            return (listener, url);
        }

        [TestMethod]
        public async Task ActivatesAndResolvesAgainstALiveGateway()
        {
            var (listener, url) = StartGateway();
            try
            {
                var provider = new ENSOffchainOASIS(new Uri(url));
                Assert.IsTrue((await provider.ActivateProviderAsync()).Result);
                var loaded = await provider.LoadAvatarByProviderKeyAsync("vitalik.eth");
                Assert.IsFalse(loaded.IsError, loaded.Message);
                Assert.AreEqual("Vitalik", loaded.Result.FirstName);
            }
            finally { listener.Stop(); }
        }

        [TestMethod]
        public async Task ActivationFailsWhenTheGatewayIsDown()
        {
            var (listener, url) = StartGateway();
            listener.Stop();
            var activated = await new ENSOffchainOASIS(new Uri(url)).ActivateProviderAsync();
            Assert.IsTrue(activated.IsError);
        }
    }
}
