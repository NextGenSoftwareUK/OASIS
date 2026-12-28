using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Linq;
using System.Net.Http;
using System.Threading.Tasks;
using NextGenSoftware.OASIS.Common;
using NextGenSoftware.OASIS.Web9.Core.Models;

namespace NextGenSoftware.OASIS.Web9.Core.Managers
{
    /// <summary>
    /// WEB9, made literal: every layer below it (WEB4 OASIS API/ONODE, WEB5 STAR API, WEB6 AI abstraction, WEB7
    /// Symbiotic, WEB8 Inter-Galactic mesh) is polled via real HTTP, and the result is folded into one unified
    /// status report - "the network becomes aware that it IS the universe" implemented honestly as cross-service
    /// health aggregation and live metric collection, not fabricated metaphysics.
    /// </summary>
    public class SingularityAggregationManager
    {
        /// <summary>How long one unified report is reused. Concurrent callers inside the window share one probe.</summary>
        public static readonly TimeSpan CacheWindow = TimeSpan.FromSeconds(15);

        /// <summary>The fixed reply for a layer that did not answer; the probe's detail goes to the log only.</summary>
        public const string NotReachableMessage = "Not reachable.";

        private static readonly HttpClient _httpClient = new HttpClient { Timeout = TimeSpan.FromSeconds(8) };
        private static readonly object CacheGate = new object();
        private static readonly Dictionary<string, (DateTime ExpiresUtc, Task<UnifiedStatusReport> Probe)> Cache =
            new Dictionary<string, (DateTime ExpiresUtc, Task<UnifiedStatusReport> Probe)>();

        /// <summary>The base URL for each layer this aggregator probes, resolved from environment variables with sensible defaults.</summary>
        public Dictionary<string, string> LayerBaseUrls { get; set; } = DefaultLayers.ToDictionary(layer => layer.Key, layer => LayerAddress(layer.Key));

        private static readonly Dictionary<string, string> DefaultLayers = new Dictionary<string, string>
        {
            ["WEB4"] = "https://api.web4.oasisomniverse.one",
            ["WEB5"] = "https://api.starnet.oasisomniverse.one",
            ["WEB6"] = "https://api.web6.oasisomniverse.one",
            ["WEB7"] = "https://api.web7.oasisomniverse.one",
            ["WEB8"] = "https://api.web8.oasisomniverse.one"
        };

        /// <summary>The one rule for a layer's address: its {layer}_API_BASE_URL setting, else the built-in default.</summary>
        public static string LayerAddress(string layer)
        {
            string set = Environment.GetEnvironmentVariable(layer + "_API_BASE_URL");
            return string.IsNullOrWhiteSpace(set) ? DefaultLayers[layer] : set.Trim().TrimEnd('/');
        }

        /// <summary>
        /// Probes every registered layer in parallel and folds the results into one unified report. A report is reused for
        /// <see cref="CacheWindow"/>, and callers that arrive while a probe is running wait for that probe instead of starting
        /// another, so the outbound requests per window stay at one per layer however often this is called.
        /// </summary>
        public Task<UnifiedStatusReport> GetUnifiedStatusAsync()
        {
            string key = string.Join("|", LayerBaseUrls.OrderBy(kv => kv.Key, StringComparer.Ordinal).Select(kv => kv.Key + "=" + kv.Value));
            DateTime now = DateTime.UtcNow;

            lock (CacheGate)
            {
                if (Cache.TryGetValue(key, out var entry) && (!entry.Probe.IsCompleted || entry.ExpiresUtc > now))
                    return entry.Probe;

                foreach (string expired in Cache.Where(kv => kv.Value.Probe.IsCompleted && kv.Value.ExpiresUtc <= now).Select(kv => kv.Key).ToList())
                    Cache.Remove(expired);

                Task<UnifiedStatusReport> probe = ProbeAllAsync(new Dictionary<string, string>(LayerBaseUrls));
                Cache[key] = (now + CacheWindow, probe);
                return probe;
            }
        }

        private static async Task<UnifiedStatusReport> ProbeAllAsync(Dictionary<string, string> layers)
        {
            LayerStatus[] results = await Task.WhenAll(layers.Select(kv => ProbeLayerAsync(kv.Key, kv.Value)));

            UnifiedStatusReport report = new UnifiedStatusReport
            {
                Layers = results.OrderBy(r => r.LayerName).ToList(),
                TotalLayerCount = results.Length,
                HealthyLayerCount = results.Count(r => r.IsReachable)
            };

            report.AllLayersHealthy = report.HealthyLayerCount == report.TotalLayerCount;
            return report;
        }

        /// <summary>
        /// One layer's reachability and latency. The reply carries no URL or error detail. Layer metrics are not collected:
        /// the listing routes they would read need a signed-in avatar, and the aggregator has no service credential for them.
        /// </summary>
        private static async Task<LayerStatus> ProbeLayerAsync(string layerName, string baseUrl)
        {
            LayerStatus status = new LayerStatus { LayerName = layerName };
            Stopwatch sw = Stopwatch.StartNew();

            try
            {
                using HttpResponseMessage response = await _httpClient.GetAsync($"{baseUrl.TrimEnd('/')}/swagger/v1/swagger.json", HttpCompletionOption.ResponseHeadersRead);
                sw.Stop();
                status.ResponseTimeMs = sw.Elapsed.TotalMilliseconds;
                status.IsReachable = response.IsSuccessStatusCode;

                if (!response.IsSuccessStatusCode)
                {
                    OASISErrorHandling.HandleError($"WEB9 probe of {layerName} returned HTTP {(int)response.StatusCode}.");
                    status.Error = NotReachableMessage;
                }
            }
            catch (Exception ex)
            {
                sw.Stop();
                status.ResponseTimeMs = sw.Elapsed.TotalMilliseconds;
                status.IsReachable = false;
                OASISErrorHandling.HandleError($"WEB9 probe of {layerName} failed: {ex.Message}");
                status.Error = NotReachableMessage;
            }

            return status;
        }
    }
}
