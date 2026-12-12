using System;
using System.Collections.Generic;
using System.Linq;
using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using NextGenSoftware.OASIS.Web9.Core.Managers;
using NextGenSoftware.OASIS.Web9.Core.Models;

namespace NextGenSoftware.OASIS.Web9.Core.UnitTests
{
    /// <summary>
    /// SingularityAggregationManager against real HTTP servers on loopback: each layer is a small HttpListener that serves the
    /// routes the manager probes, so the real HTTP, status and JSON code paths run. Signed: Tess (Claude).
    /// </summary>
    [TestClass]
    public class SingularityAggregationManagerTests
    {
        private readonly List<LoopbackLayer> _layers = new List<LoopbackLayer>();

        [TestCleanup]
        public void StopLayers()
        {
            foreach (LoopbackLayer layer in _layers)
                layer.Dispose();
        }

        private LoopbackLayer Layer(int swaggerStatus, Dictionary<string, string> jsonRoutes = null)
        {
            LoopbackLayer layer = new LoopbackLayer(swaggerStatus, jsonRoutes ?? new Dictionary<string, string>());
            _layers.Add(layer);
            return layer;
        }

        private static int UnusedPort()
        {
            TcpListener listener = new TcpListener(IPAddress.Loopback, 0);
            listener.Start();
            int port = ((IPEndPoint)listener.LocalEndpoint).Port;
            listener.Stop();
            return port;
        }

        [TestMethod]
        public async Task AllLayersReachable_ReportsHealthyAndCollectsTheWeb6AndWeb8Metrics()
        {
            SingularityAggregationManager manager = new SingularityAggregationManager
            {
                LayerBaseUrls = new Dictionary<string, string>
                {
                    ["WEB4"] = Layer(200).BaseUrl,
                    ["WEB6"] = Layer(200, new Dictionary<string, string> { ["/v1/reasoning-network/agents"] = "{\"result\":[{},{}]}" }).BaseUrl,
                    ["WEB8"] = Layer(200, new Dictionary<string, string> { ["/v1/mesh/nodes"] = "{\"result\":[1,2,3]}" }).BaseUrl + "/"
                }
            };

            UnifiedStatusReport report = await manager.GetUnifiedStatusAsync();

            Assert.IsTrue(report.AllLayersHealthy);
            Assert.AreEqual(3, report.TotalLayerCount);
            Assert.AreEqual(3, report.HealthyLayerCount);
            CollectionAssert.AreEqual(new[] { "WEB4", "WEB6", "WEB8" }, report.Layers.Select(l => l.LayerName).ToArray());
            Assert.AreEqual("2", report.Layers.Single(l => l.LayerName == "WEB6").Metrics["registeredReasoningAgents"]);
            Assert.AreEqual("3", report.Layers.Single(l => l.LayerName == "WEB8").Metrics["registeredMeshNodes"]);
            Assert.AreEqual(0, report.Layers.Single(l => l.LayerName == "WEB4").Metrics.Count);
            Assert.IsTrue(report.Layers.All(l => l.Error == null && l.ResponseTimeMs >= 0));
        }

        [TestMethod]
        public async Task LayerReturningAnErrorStatus_IsUnreachableWithItsHttpStatus()
        {
            SingularityAggregationManager manager = new SingularityAggregationManager
            {
                LayerBaseUrls = new Dictionary<string, string> { ["WEB5"] = Layer(500).BaseUrl, ["WEB4"] = Layer(200).BaseUrl }
            };

            UnifiedStatusReport report = await manager.GetUnifiedStatusAsync();

            LayerStatus web5 = report.Layers.Single(l => l.LayerName == "WEB5");
            Assert.IsFalse(web5.IsReachable);
            Assert.AreEqual("HTTP 500", web5.Error);
            Assert.IsFalse(report.AllLayersHealthy);
            Assert.AreEqual(1, report.HealthyLayerCount);
            Assert.AreEqual(2, report.TotalLayerCount);
        }

        [TestMethod]
        public async Task LayerWithNothingListening_IsUnreachableWithTheConnectionError()
        {
            SingularityAggregationManager manager = new SingularityAggregationManager
            {
                LayerBaseUrls = new Dictionary<string, string> { ["WEB7"] = $"http://127.0.0.1:{UnusedPort()}" }
            };

            UnifiedStatusReport report = await manager.GetUnifiedStatusAsync();

            LayerStatus web7 = report.Layers.Single();
            Assert.IsFalse(web7.IsReachable);
            Assert.IsFalse(string.IsNullOrEmpty(web7.Error));
            Assert.IsFalse(report.AllLayersHealthy);
            Assert.AreEqual(0, report.HealthyLayerCount);
        }

        [TestMethod]
        public async Task ReachableLayerWithoutTheMetricEndpoint_StaysHealthyWithNoMetric()
        {
            SingularityAggregationManager manager = new SingularityAggregationManager
            {
                LayerBaseUrls = new Dictionary<string, string>
                {
                    ["WEB6"] = Layer(200).BaseUrl,
                    ["WEB8"] = Layer(200, new Dictionary<string, string> { ["/v1/mesh/nodes"] = "{\"result\":{}}" }).BaseUrl
                }
            };

            UnifiedStatusReport report = await manager.GetUnifiedStatusAsync();

            Assert.IsTrue(report.AllLayersHealthy);
            Assert.IsTrue(report.Layers.All(l => l.Metrics.Count == 0));
        }

        [TestMethod]
        public void DefaultLayerUrls_CoverWeb4ToWeb8()
        {
            CollectionAssert.AreEquivalent(new[] { "WEB4", "WEB5", "WEB6", "WEB7", "WEB8" },
                new SingularityAggregationManager().LayerBaseUrls.Keys.ToArray());
        }

        /// <summary>A real HTTP server on 127.0.0.1 serving the swagger probe with a chosen status and fixed JSON routes.</summary>
        private sealed class LoopbackLayer : IDisposable
        {
            private readonly HttpListener _listener = new HttpListener();
            private readonly CancellationTokenSource _stop = new CancellationTokenSource();

            public string BaseUrl { get; }

            public LoopbackLayer(int swaggerStatus, Dictionary<string, string> jsonRoutes)
            {
                BaseUrl = $"http://127.0.0.1:{UnusedPort()}";
                _listener.Prefixes.Add(BaseUrl + "/");
                _listener.Start();
                _ = Task.Run(async () =>
                {
                    while (!_stop.IsCancellationRequested)
                    {
                        HttpListenerContext context;
                        try { context = await _listener.GetContextAsync(); }
                        catch (Exception) when (_stop.IsCancellationRequested || !_listener.IsListening) { return; }

                        string path = context.Request.Url.AbsolutePath;
                        int status = path == "/swagger/v1/swagger.json" ? swaggerStatus : jsonRoutes.ContainsKey(path) ? 200 : 404;
                        string body = path == "/swagger/v1/swagger.json" ? "{\"openapi\":\"3.0.1\"}" : jsonRoutes.TryGetValue(path, out string json) ? json : "";
                        byte[] bytes = Encoding.UTF8.GetBytes(body);
                        context.Response.StatusCode = status;
                        context.Response.ContentType = "application/json";
                        await context.Response.OutputStream.WriteAsync(bytes, 0, bytes.Length);
                        context.Response.Close();
                    }
                });
            }

            public void Dispose()
            {
                _stop.Cancel();
                _listener.Stop();
                _listener.Close();
            }
        }
    }
}
