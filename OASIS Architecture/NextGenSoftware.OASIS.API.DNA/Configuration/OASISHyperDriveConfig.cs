using System;
using System.Collections.Generic;
using System.ComponentModel.DataAnnotations;
// Note: Avoid referencing Core enums here to prevent project cycles

namespace NextGenSoftware.OASIS.API.Core.Configuration
{
    public class OASISHyperDriveConfig
    {
        /// <summary>Turns this section on or off.</summary>
        [Required]
        public bool IsEnabled { get; set; } = true;

        /// <summary>
        /// Enables the client/Edge durable local store and automatic hosted synchronization. This is enabled by
        /// default. When disabled, clients use their explicitly supported remote-only execution path and cannot
        /// promise offline continuity. Disabling must be rejected while durable operations are still pending.
        /// </summary>
        public bool OfflineSyncEnabled { get; set; } = true;

        /// <summary>
        /// Enables the durable hosted synchronization API and provider fan-out worker. When enabled,
        /// startup requires the default provider to implement the complete hosted sync contracts.
        /// </summary>
        public bool EnableHostedSync { get; set; } = false;

        /// <summary>Runs retention-watermark compaction for the hosted durable change feed.</summary>
        public bool EnableSyncHistoryCompaction { get; set; } = true;

        /// <summary>How often, in minutes, the sync history is compacted.</summary>
        [Range(1, 10080)]
        public int SyncHistoryCompactionIntervalMinutes { get; set; } = 60;

        /// <summary>Devices unseen for this many days no longer hold back the retention watermark.</summary>
        [Range(1, 3650)]
        public int InactiveSyncDeviceRetentionDays { get; set; } = 30;

        /// <summary>Strategy HyperDrive uses to pick providers when no rule applies (for example Auto).</summary>
        [Required]
        public string DefaultStrategy { get; set; } = "Auto";

        /// <summary>When true failed providers are replaced automatically.</summary>
        [Required]
        public bool AutoFailoverEnabled { get; set; } = true;

        /// <summary>When true data is replicated automatically.</summary>
        [Required]
        public bool AutoReplicationEnabled { get; set; } = true;

        /// <summary>When true requests are balanced across providers automatically.</summary>
        [Required]
        public bool AutoLoadBalancingEnabled { get; set; } = true;

        /// <summary>How many times a failed request is retried.</summary>
        [Required]
        [Range(1, 100)]
        public int MaxRetryAttempts { get; set; } = 3;

        /// <summary>Longest wait, in milliseconds, for one request.</summary>
        [Required]
        [Range(100, 30000)]
        public int RequestTimeoutMs { get; set; } = 5000;

        /// <summary>How often, in milliseconds, provider health is checked.</summary>
        [Required]
        [Range(1000, 3600000)]
        public int HealthCheckIntervalMs { get; set; } = 30000;

        /// <summary>Most requests handled at once.</summary>
        [Required]
        [Range(1, 100)]
        public int MaxConcurrentRequests { get; set; } = 100;

        /// <summary>Weight of performance when scoring providers.</summary>
        [Required]
        [Range(0.1, 10.0)]
        public double PerformanceWeight { get; set; } = 0.4;

        /// <summary>Weight of cost when scoring providers.</summary>
        [Required]
        [Range(0.1, 10.0)]
        public double CostWeight { get; set; } = 0.3;

        /// <summary>Weight of geographic closeness when scoring providers.</summary>
        [Required]
        [Range(0.1, 10.0)]
        public double GeographicWeight { get; set; } = 0.2;

        /// <summary>Weight of availability when scoring providers.</summary>
        [Required]
        [Range(0.1, 10.0)]
        public double AvailabilityWeight { get; set; } = 0.1;

        /// <summary>Weight of latency when scoring providers.</summary>
        [Required]
        [Range(0.1, 10.0)]
        public double LatencyWeight { get; set; } = 0.5;

        /// <summary>Weight of throughput when scoring providers.</summary>
        [Required]
        [Range(0.1, 10.0)]
        public double ThroughputWeight { get; set; } = 0.3;

        /// <summary>Weight of reliability when scoring providers.</summary>
        [Required]
        [Range(0.1, 10.0)]
        public double ReliabilityWeight { get; set; } = 0.2;

        /// <summary>Latency, in milliseconds, above which a provider counts as slow.</summary>
        [Required]
        [Range(1, 1000)]
        public int MaxLatencyThresholdMs { get; set; } = 200;

        /// <summary>Error rate above which a provider counts as unhealthy.</summary>
        [Required]
        [Range(0.0, 1.0)]
        public double MaxErrorRateThreshold { get; set; } = 0.05;

        /// <summary>Uptime below which a provider counts as unhealthy.</summary>
        [Required]
        [Range(0.0, 100.0)]
        public double MinUptimeThreshold { get; set; } = 99.0;

        /// <summary>Providers HyperDrive may use.</summary>
        [Required]
        public List<string> EnabledProviders { get; set; } = new List<string>();

        /// <summary>Providers failover may switch to.</summary>
        [Required]
        public List<string> AutoFailoverProviders { get; set; } = new List<string>();

        /// <summary>Providers data is replicated to.</summary>
        [Required]
        public List<string> AutoReplicationProviders { get; set; } = new List<string>();

        /// <summary>Providers requests are balanced across.</summary>
        [Required]
        public List<string> LoadBalancingProviders { get; set; } = new List<string>();

        public Dictionary<string, ProviderConfig> ProviderConfigs { get; set; } = new Dictionary<string, ProviderConfig>();

        public GeographicConfig GeographicConfig { get; set; } = new GeographicConfig();

        public CostConfig CostConfig { get; set; } = new CostConfig();

        public PerformanceConfig PerformanceConfig { get; set; } = new PerformanceConfig();

        public SecurityConfig SecurityConfig { get; set; } = new SecurityConfig();

        public MonitoringConfig MonitoringConfig { get; set; } = new MonitoringConfig();
    }

    public class ProviderConfig
    {
        /// <summary>Type of the provider this entry configures.</summary>
        [Required]
        public string ProviderType { get; set; }

        /// <summary>Turns this section on or off.</summary>
        [Required]
        public bool IsEnabled { get; set; } = true;

        /// <summary>Weight of this provider when providers are chosen.</summary>
        [Required]
        [Range(1, 100)]
        public int Weight { get; set; } = 50;

        /// <summary>Longest wait, in milliseconds, for this provider.</summary>
        [Required]
        [Range(100, 30000)]
        public int TimeoutMs { get; set; } = 5000;

        /// <summary>Most connections opened to this provider.</summary>
        [Required]
        [Range(1, 1000)]
        public int MaxConnections { get; set; } = 100;

        /// <summary>Error rate above which this provider counts as unhealthy.</summary>
        [Required]
        [Range(0.0, 1.0)]
        public double ErrorThreshold { get; set; } = 0.05;

        /// <summary>Uptime below which this provider counts as unhealthy.</summary>
        [Required]
        [Range(0.0, 100.0)]
        public double MinUptime { get; set; } = 99.0;

        /// <summary>Latency, in milliseconds, above which this provider counts as slow.</summary>
        [Required]
        [Range(1, 1000)]
        public int MaxLatencyMs { get; set; } = 200;

        /// <summary>Endpoint of this provider.</summary>
        public string Endpoint { get; set; }
        /// <summary>API key the ProviderConfig provider authenticates with. Secret: set per environment; never commit a real value.</summary>
        public string ApiKey { get; set; }
        /// <summary>Secret key (or secret access key) the ProviderConfig provider authenticates with. Secret: set per environment; never commit a real value.</summary>
        public string SecretKey { get; set; }
        public Dictionary<string, string> CustomSettings { get; set; } = new Dictionary<string, string>();
    }

    public class GeographicConfig
    {
        /// <summary>Turns this section on or off.</summary>
        [Required]
        public bool IsEnabled { get; set; } = true;

        /// <summary>Region used when the caller location is unknown.</summary>
        [Required]
        public string DefaultRegion { get; set; } = "Global";

        /// <summary>Location assumed for the caller.</summary>
        [Required]
        public string UserLocation { get; set; } = "Unknown";

        /// <summary>Furthest distance, in km, a provider may be from the caller.</summary>
        [Required]
        [Range(0.0, 1000.0)]
        public double MaxDistanceKm { get; set; } = 500.0;

        /// <summary>Most network hops allowed to a provider.</summary>
        [Required]
        [Range(1, 100)]
        public int MaxNetworkHops { get; set; } = 10;

        /// <summary>Longest latency, in milliseconds, allowed to a provider.</summary>
        [Required]
        [Range(1, 1000)]
        public int MaxLatencyMs { get; set; } = 200;

        public Dictionary<string, GeographicRegion> Regions { get; set; } = new Dictionary<string, GeographicRegion>();
    }

    public class GeographicRegion
    {
        /// <summary>Name of the region.</summary>
        [Required]
        public string Name { get; set; }

        /// <summary>Country of the region.</summary>
        [Required]
        public string Country { get; set; }

        /// <summary>City of the region.</summary>
        [Required]
        public string City { get; set; }

        /// <summary>Latitude of the region.</summary>
        [Required]
        public double Latitude { get; set; }

        /// <summary>Longitude of the region.</summary>
        [Required]
        public double Longitude { get; set; }

        /// <summary>Time zone of the region.</summary>
        [Required]
        public string TimeZone { get; set; }

        /// <summary>Longest latency, in milliseconds, allowed for this region.</summary>
        [Required]
        [Range(0.0, 1000.0)]
        public double MaxLatencyMs { get; set; } = 100.0;

        /// <summary>Most network hops allowed for this region.</summary>
        [Required]
        [Range(1, 100)]
        public int MaxNetworkHops { get; set; } = 5;
    }

    public class CostConfig
    {
        /// <summary>Turns this section on or off.</summary>
        [Required]
        public bool IsEnabled { get; set; } = true;

        /// <summary>Currency the costs are in.</summary>
        [Required]
        public string Currency { get; set; } = "USD";

        /// <summary>Most one operation may cost.</summary>
        [Required]
        [Range(0.0, 1000.0)]
        public double MaxCostPerOperation { get; set; } = 1.0;

        /// <summary>Most storage may cost per GB.</summary>
        [Required]
        [Range(0.0, 1000.0)]
        public double MaxStorageCostPerGB { get; set; } = 0.1;

        /// <summary>Most compute may cost per hour.</summary>
        [Required]
        [Range(0.0, 1000.0)]
        public double MaxComputeCostPerHour { get; set; } = 0.5;

        /// <summary>Most network transfer may cost per GB.</summary>
        [Required]
        [Range(0.0, 1000.0)]
        public double MaxNetworkCostPerGB { get; set; } = 0.05;

        public Dictionary<string, CostAnalysisDNA> ProviderCosts { get; set; } = new Dictionary<string, CostAnalysisDNA>();
    }

    public class CostAnalysisDNA
    {
        /// <summary>Provider these costs are for.</summary>
        public string ProviderType { get; set; }
        /// <summary>Storage cost per GB.</summary>
        public double StorageCostPerGB { get; set; }
        /// <summary>Compute cost per hour.</summary>
        public double ComputeCostPerHour { get; set; }
        /// <summary>Network transfer cost per GB.</summary>
        public double NetworkCostPerGB { get; set; }
        /// <summary>Cost of one transaction.</summary>
        public double TransactionCost { get; set; }
        /// <summary>Cost of one API call.</summary>
        public double ApiCallCost { get; set; }
        /// <summary>Total cost.</summary>
        public double TotalCost { get; set; }
        /// <summary>Currency the costs are in.</summary>
        public string Currency { get; set; }
        /// <summary>When these costs were last updated.</summary>
        public DateTime LastUpdated { get; set; }
        /// <summary>Score of how cost-efficient the provider is.</summary>
        public int CostEfficiencyScore { get; set; }
    }

    public class PerformanceConfig
    {
        /// <summary>Turns this section on or off.</summary>
        [Required]
        public bool IsEnabled { get; set; } = true;

        /// <summary>Longest response time, in milliseconds, allowed.</summary>
        [Required]
        [Range(1, 10000)]
        public int MaxResponseTimeMs { get; set; } = 1000;

        /// <summary>Highest error rate allowed.</summary>
        [Required]
        [Range(0.0, 1.0)]
        public double MaxErrorRate { get; set; } = 0.05;

        /// <summary>Lowest uptime allowed.</summary>
        [Required]
        [Range(0.0, 100.0)]
        public double MinUptime { get; set; } = 99.0;

        /// <summary>Lowest throughput, in Mbps, allowed.</summary>
        [Required]
        [Range(1, 1000)]
        public int MinThroughputMbps { get; set; } = 10;

        /// <summary>Most concurrent connections allowed.</summary>
        [Required]
        [Range(1, 100)]
        public int MaxConcurrentConnections { get; set; } = 100;

        /// <summary>Queue depth above which a provider counts as overloaded.</summary>
        [Required]
        [Range(1, 1000)]
        public int QueueDepthThreshold { get; set; } = 50;

        /// <summary>Highest CPU usage allowed.</summary>
        [Required]
        [Range(0.0, 100.0)]
        public double MaxCpuUsage { get; set; } = 80.0;

        /// <summary>Highest memory usage allowed.</summary>
        [Required]
        [Range(0.0, 100.0)]
        public double MaxMemoryUsage { get; set; } = 80.0;
    }

    public class SecurityConfig
    {
        /// <summary>Turns this section on or off.</summary>
        [Required]
        public bool IsEnabled { get; set; } = true;

        /// <summary>When true encryption is required.</summary>
        [Required]
        public bool RequireEncryption { get; set; } = true;

        /// <summary>When true authentication is required.</summary>
        [Required]
        public bool RequireAuthentication { get; set; } = true;

        /// <summary>When true authorization is required.</summary>
        [Required]
        public bool RequireAuthorization { get; set; } = true;

        /// <summary>Most retry attempts allowed.</summary>
        [Required]
        [Range(1, 1000)]
        public int MaxRetryAttempts { get; set; } = 3;

        /// <summary>How long, in milliseconds, a session lasts.</summary>
        [Required]
        [Range(1000, 3600000)]
        public int SessionTimeoutMs { get; set; } = 300000;

        /// <summary>Most sessions allowed at once.</summary>
        [Required]
        [Range(1, 100)]
        public int MaxConcurrentSessions { get; set; } = 10;

        /// <summary>IP addresses that are allowed.</summary>
        public List<string> AllowedIPs { get; set; } = new List<string>();
        /// <summary>IP addresses that are blocked.</summary>
        public List<string> BlockedIPs { get; set; } = new List<string>();
        /// <summary>HTTP security headers to send, by header name (for example X-Frame-Options).</summary>
        public Dictionary<string, string> SecurityHeaders { get; set; } = new Dictionary<string, string>();
    }

    public class MonitoringConfig
    {
        /// <summary>Turns this section on or off.</summary>
        [Required]
        public bool IsEnabled { get; set; } = true;

        /// <summary>How often, in milliseconds, metrics are collected.</summary>
        [Required]
        [Range(1000, 3600000)]
        public int MetricsCollectionIntervalMs { get; set; } = 30000;

        /// <summary>How many metric samples are kept.</summary>
        [Required]
        [Range(1, 1000)]
        public int MaxMetricsHistory { get; set; } = 100;

        /// <summary>Value above which an alert is raised.</summary>
        [Required]
        [Range(1, 100)]
        public int AlertThreshold { get; set; } = 5;

        /// <summary>When true monitoring runs in real time.</summary>
        [Required]
        public bool EnableRealTimeMonitoring { get; set; } = true;

        /// <summary>When true performance is profiled.</summary>
        [Required]
        public bool EnablePerformanceProfiling { get; set; } = true;

        /// <summary>When true costs are tracked.</summary>
        [Required]
        public bool EnableCostTracking { get; set; } = true;

        /// <summary>When true geographic data is tracked.</summary>
        [Required]
        public bool EnableGeographicTracking { get; set; } = true;

        /// <summary>Endpoints that receive monitoring data.</summary>
        public List<string> MonitoringEndpoints { get; set; } = new List<string>();
        public Dictionary<string, string> CustomMetrics { get; set; } = new Dictionary<string, string>();
    }

    public class LoadBalancingWeights
    {
        [Required]
        [Range(0.0, 1.0)]
        public double LatencyWeight { get; set; } = 0.5;

        [Required]
        [Range(0.0, 1.0)]
        public double PerformanceWeight { get; set; } = 0.3;

        [Required]
        [Range(0.0, 1.0)]
        public double CostWeight { get; set; } = 0.1;

        [Required]
        [Range(0.0, 1.0)]
        public double GeographicWeight { get; set; } = 0.1;

        [Required]
        [Range(0.0, 1.0)]
        public double AvailabilityWeight { get; set; } = 0.0;

        [Required]
        [Range(0.0, 1.0)]
        public double ReliabilityWeight { get; set; } = 0.0;

        [Required]
        [Range(0.0, 1.0)]
        public double ThroughputWeight { get; set; } = 0.0;

        [Required]
        [Range(0.0, 1.0)]
        public double ConnectionWeight { get; set; } = 0.0;
    }
}


