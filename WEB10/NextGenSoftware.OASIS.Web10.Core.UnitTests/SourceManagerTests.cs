using System;
using System.Collections.Generic;
using System.Linq;
using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Threading.Tasks;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using NextGenSoftware.OASIS.Web10.Core.Managers;
using NextGenSoftware.OASIS.Web10.Core.Models;
using NextGenSoftware.OASIS.Web9.Core.Managers;
using OASISBootLoaderClass = NextGenSoftware.OASIS.OASISBootLoader.OASISBootLoader;

namespace NextGenSoftware.OASIS.Web10.Core.UnitTests
{
    /// <summary>
    /// SourceManager with a real WEB9 aggregation manager pointed at a real loopback HTTP layer, so the full
    /// WEB10 -> WEB9 -> HTTP path runs. Signed: Tess (Claude).
    /// </summary>
    [TestClass]
    public class SourceManagerTests
    {
        [TestMethod]
        public async Task GetSource_ReturnsTheBootLoaderVersionsAndTheLiveUnifiedStatus()
        {
            using HttpListener listener = new HttpListener();
            string baseUrl = $"http://127.0.0.1:{UnusedPort()}";
            listener.Prefixes.Add(baseUrl + "/");
            listener.Start();
            Task serve = Task.Run(async () =>
            {
                HttpListenerContext context = await listener.GetContextAsync();
                byte[] bytes = Encoding.UTF8.GetBytes("{\"openapi\":\"3.0.1\"}");
                context.Response.StatusCode = context.Request.Url.AbsolutePath == "/swagger/v1/swagger.json" ? 200 : 404;
                await context.Response.OutputStream.WriteAsync(bytes, 0, bytes.Length);
                context.Response.Close();
            });

            DateTime before = DateTime.UtcNow;
            SourceReport report = await new SourceManager(new SingularityAggregationManager
            {
                LayerBaseUrls = new Dictionary<string, string> { ["WEB4"] = baseUrl }
            }).GetSourceAsync();
            await serve;

            Assert.AreEqual(OASISBootLoaderClass.OASISRuntimeVersion, report.OasisRuntimeVersion);
            Assert.AreEqual(OASISBootLoaderClass.OASISAPIVersion, report.OasisApiVersion);
            Assert.AreEqual(OASISBootLoaderClass.STARAPIVersion, report.StarApiVersion);
            Assert.IsTrue(report.UnifiedStatus.AllLayersHealthy);
            Assert.AreEqual("WEB4", report.UnifiedStatus.Layers.Single().LayerName);
            Assert.IsTrue(report.GeneratedUtc >= before.AddSeconds(-1));
        }

        [TestMethod]
        public async Task GetSource_WithAnUnreachableLayer_ReportsItUnhealthy()
        {
            SourceReport report = await new SourceManager(new SingularityAggregationManager
            {
                LayerBaseUrls = new Dictionary<string, string> { ["WEB8"] = $"http://127.0.0.1:{UnusedPort()}" }
            }).GetSourceAsync();

            Assert.IsFalse(report.UnifiedStatus.AllLayersHealthy);
            Assert.IsFalse(report.UnifiedStatus.Layers.Single().IsReachable);
        }

        [TestMethod]
        public void Constructor_RejectsANullAggregationManager()
        {
            Assert.ThrowsException<ArgumentNullException>(() => new SourceManager(null));
        }

        private static int UnusedPort()
        {
            TcpListener listener = new TcpListener(IPAddress.Loopback, 0);
            listener.Start();
            int port = ((IPEndPoint)listener.LocalEndpoint).Port;
            listener.Stop();
            return port;
        }
    }
}
