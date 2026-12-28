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
        public async Task AllLayersReachable_ReportsHealthyWithoutCallingTheSignedInListingRoutes()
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
            Assert.IsTrue(report.Layers.All(l => l.Metrics.Count == 0));
            Assert.IsTrue(report.Layers.All(l => l.Error == null && l.ResponseTimeMs >= 0));
            // The listing routes need a signed-in avatar and the aggregator has no service credential, so it does not call them.
            Assert.IsTrue(_layers.SelectMany(l => l.RequestedPaths).All(path => path == "/swagger/v1/swagger.json"),
                string.Join(", ", _layers.SelectMany(l => l.RequestedPaths)));
        }

        [TestMethod]
        public async Task AReportIsReusedWithinTheCacheWindowAndProbedAgainAfterIt()
        {
            LoopbackLayer layer = Layer(200);
            SingularityAggregationManager manager = new SingularityAggregationManager
            {
                LayerBaseUrls = new Dictionary<string, string> { ["WEB4"] = layer.BaseUrl }
            };

            UnifiedStatusReport first = await manager.GetUnifiedStatusAsync();
            Assert.AreSame(first, await manager.GetUnifiedStatusAsync());
            Assert.AreEqual(1, layer.RequestedPaths.Count());

            await Task.Delay(SingularityAggregationManager.CacheWindow + TimeSpan.FromSeconds(1));

            Assert.AreNotSame(first, await manager.GetUnifiedStatusAsync());
            Assert.AreEqual(2, layer.RequestedPaths.Count());
        }

        [TestMethod]
        public async Task LayerReturningAnErrorStatus_IsUnreachableWithTheFixedText()
        {
            SingularityAggregationManager manager = new SingularityAggregationManager
            {
                LayerBaseUrls = new Dictionary<string, string> { ["WEB5"] = Layer(500).BaseUrl, ["WEB4"] = Layer(200).BaseUrl }
            };

            UnifiedStatusReport report = await manager.GetUnifiedStatusAsync();

            LayerStatus web5 = report.Layers.Single(l => l.LayerName == "WEB5");
            Assert.IsFalse(web5.IsReachable);
            Assert.AreEqual("Not reachable.", web5.Error);
            Assert.IsFalse(report.AllLayersHealthy);
            Assert.AreEqual(1, report.HealthyLayerCount);
            Assert.AreEqual(2, report.TotalLayerCount);
        }

        [TestMethod]
        public async Task LayerWithNothingListening_IsUnreachableWithTheFixedText()
        {
            SingularityAggregationManager manager = new SingularityAggregationManager
            {
                LayerBaseUrls = new Dictionary<string, string> { ["WEB7"] = $"http://127.0.0.1:{UnusedPort()}" }
            };

            UnifiedStatusReport report = await manager.GetUnifiedStatusAsync();

            LayerStatus web7 = report.Layers.Single();
            Assert.IsFalse(web7.IsReachable);
            Assert.AreEqual("Not reachable.", web7.Error);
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
        public async Task Report_CarriesNoLayerUrl()
        {
            LoopbackLayer layer = Layer(200);
            SingularityAggregationManager manager = new SingularityAggregationManager
            {
                LayerBaseUrls = new Dictionary<string, string> { ["WEB4"] = layer.BaseUrl, ["WEB7"] = $"http://127.0.0.1:{UnusedPort()}" }
            };

            string json = System.Text.Json.JsonSerializer.Serialize(await manager.GetUnifiedStatusAsync());

            StringAssert.DoesNotMatch(json, new System.Text.RegularExpressions.Regex("127\\.0\\.0\\.1|BaseUrl"));
        }

        [TestMethod]
        public async Task CallsWithinTheCacheWindow_ProbeEachLayerOnce()
        {
            LoopbackLayer layer = Layer(200);
            SingularityAggregationManager first = new SingularityAggregationManager { LayerBaseUrls = new Dictionary<string, string> { ["WEB4"] = layer.BaseUrl } };
            SingularityAggregationManager second = new SingularityAggregationManager { LayerBaseUrls = new Dictionary<string, string> { ["WEB4"] = layer.BaseUrl } };

            UnifiedStatusReport[] concurrent = await Task.WhenAll(Enumerable.Range(0, 5).Select(_ => first.GetUnifiedStatusAsync()));
            UnifiedStatusReport later = await second.GetUnifiedStatusAsync();

            Assert.AreEqual(1, layer.RequestedPaths.Count, string.Join(", ", layer.RequestedPaths));
            Assert.IsTrue(concurrent.All(r => r.AllLayersHealthy) && later.AllLayersHealthy);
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

            /// <summary>Every path requested from this layer, in order.</summary>
            public System.Collections.Concurrent.ConcurrentQueue<string> RequestedPaths { get; } = new System.Collections.Concurrent.ConcurrentQueue<string>();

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
                        RequestedPaths.Enqueue(path);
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

namespace NextGenSoftware.OASIS.Web9.Core.UnitTests
{
    /// <summary>A probe still running for one layer set is kept while another set is probed. Signed: Tess (Claude).</summary>
    [TestClass]
    public class SingularityAggregationPendingProbeTests
    {
        [TestMethod]
        public async Task APendingProbeIsKeptWhileAnotherLayerSetIsProbed()
        {
            // Accepts the connection into its backlog and answers only when told to, so the first probe stays pending.
            TcpListener silent = new TcpListener(IPAddress.Loopback, 0);
            silent.Start();
            try
            {
                string slow = $"http://127.0.0.1:{((IPEndPoint)silent.LocalEndpoint).Port}";
                SingularityAggregationManager pendingManager = new SingularityAggregationManager
                {
                    LayerBaseUrls = new Dictionary<string, string> { ["WEB4"] = slow }
                };
                Task<UnifiedStatusReport> pending = pendingManager.GetUnifiedStatusAsync();

                UnifiedStatusReport other = await new SingularityAggregationManager
                {
                    LayerBaseUrls = new Dictionary<string, string> { ["WEB7"] = "http://127.0.0.1:1" }
                }.GetUnifiedStatusAsync();

                Assert.AreEqual(1, other.TotalLayerCount);
                Assert.IsFalse(pending.IsCompleted);
                Assert.AreSame(pending, pendingManager.GetUnifiedStatusAsync());

                using (TcpClient connection = await silent.AcceptTcpClientAsync())
                    connection.Client.LingerState = new LingerOption(true, 0);
                silent.Stop();
                Assert.IsFalse((await pending).AllLayersHealthy);
            }
            finally
            {
                silent.Stop();
            }
        }
    }
}
