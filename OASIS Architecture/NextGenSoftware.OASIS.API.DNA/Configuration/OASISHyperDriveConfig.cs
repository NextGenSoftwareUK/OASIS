using System;
using System.Collections.Generic;
using System.ComponentModel.DataAnnotations;
// Note: Avoid referencing Core enums here to prevent project cycles

namespace NextGenSoftware.OASIS.API.Core.Configuration
{
    public class OASISHyperDriveConfig
    {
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

        [Range(1, 10080)]
        public int SyncHistoryCompactionIntervalMinutes { get; set; } = 60;

        /// <summary>Devices unseen for this many days no longer hold back the retention watermark.</summary>
        [Range(1, 3650)]
        public int InactiveSyncDeviceRetentionDays { get; set; } = 30;

        /// <summary>
        /// Off at 0 (the default): a replication route whose first unfinished delivery is held stays stopped. Above 0,
        /// unrelated records pass a held delivery, but only on routes whose first unfinished delivery has this sequence or
        /// a later one. Set it above every existing sequence so deliveries held before it, and all behind them, stay put.
        /// </summary>
        public long PerRecordDeliveryFromSequence { get; set; } = 0;

        /// <summary>
        /// Off (the default) until it is approved for live. On: while the main store is unavailable a replica serves a record, to its creator, when it was
        /// confirmed as caught up shortly before the outage, and the answer says it is from a copy. Off: the replica
        /// refuses every request. The rule covers stores in the
        /// replication set: a store taken out of replication must also be taken out of the failover list, or its old
        /// copy is used without these checks.
        /// </summary>
        public bool ServeFromReplicaInOutage { get; set; } = false;

        /// <summary>"Auto", "On" or "Off". On: while this node's main store is down it starts on no other store and saves
        /// nowhere else, and it takes the main store up again by itself. Auto: On for hosted services, Off for a node on
        /// someone's own machine.</summary>
        public string WaitForMainStore { get; set; } = "Auto";

        /// <summary>Off (the default): a change made while the main store is unavailable is refused. On: a replica accepts
        /// it and queues it for the main store. The queue lives in the replica, so switch on only where the replica's
        /// storage outlives the process (for SQLite, a persistent volume).</summary>
        public bool AcceptWritesOnReplicaInOutage { get; set; }

        /// <summary>How long before an outage a replica's last confirmation may have been taken for it still to serve.</summary>
        [Range(1, 3600)]
        public int ReplicaCaughtUpWindowSeconds { get; set; } = 60;

        /// <summary>With <see cref="ReplicaFileSingleInstanceHost"/> on, a replica file that the same host has replaced is
        /// retired once unseen for this many seconds: nothing more is queued for it and it is never marked complete again.
        /// Being unseen alone never retires a file.</summary>
        [Range(60, 31536000)]
        public int ReplicaFileRetireAfterSeconds { get; set; } = 86400;

        /// <summary>Declares that only one instance of this service runs under its ONET.InstanceId. Only then is a replica
        /// file retired automatically, after that instance enrols another in its place and the old one has been unseen for
        /// ReplicaFileRetireAfterSeconds. Leave false for any service that can run two or more replicas.</summary>
        public bool ReplicaFileSingleInstanceHost { get; set; }

        /// <summary>Off (the default): a replica file added to a main store that already holds records stays incomplete.
        /// On: the host that owns the file copies the main store into it while running, and delivers nothing to it until
        /// it is complete. If it cannot be completed, deliveries to it stay queued; switching this off resumes them.</summary>
        public bool ReplicaRefillEnabled { get; set; } = false;

        /// <summary>Records a refill reads from the main store each second at most.</summary>
        [Range(1, 50)]
        public int ReplicaRefillRecordsPerSecond { get; set; } = 5;

        /// <summary>How long a refill that could not verify every record waits before it goes through them again.</summary>
        [Range(1, 604800)]
        public int ReplicaRefillRetrySeconds { get; set; } = 3600;

        [Required]
        public string DefaultStrategy { get; set; } = "Auto";

        [Required]
        public bool AutoFailoverEnabled { get; set; } = true;

        [Required]
        public bool AutoReplicationEnabled { get; set; } = false;

        [Required]
        public bool AutoLoadBalancingEnabled { get; set; } = true;

        [Required]
        [Range(1, 100)]
        public int MaxRetryAttempts { get; set; } = 3;

        [Required]
        [Range(100, 30000)]
        public int RequestTimeoutMs { get; set; } = 5000;

        [Required]
        [Range(1000, 3600000)]
        public int HealthCheckIntervalMs { get; set; } = 30000;

        [Required]
        [Range(1, 100)]
        public int MaxConcurrentRequests { get; set; } = 100;

        [Required]
        [Range(0.1, 10.0)]
        public double PerformanceWeight { get; set; } = 0.4;

        [Required]
        [Range(0.1, 10.0)]
        public double CostWeight { get; set; } = 0.3;

        [Required]
        [Range(0.1, 10.0)]
        public double GeographicWeight { get; set; } = 0.2;

        [Required]
        [Range(0.1, 10.0)]
        public double AvailabilityWeight { get; set; } = 0.1;

        [Required]
        [Range(0.1, 10.0)]
        public double LatencyWeight { get; set; } = 0.5;

        [Required]
        [Range(0.1, 10.0)]
        public double ThroughputWeight { get; set; } = 0.3;

        [Required]
        [Range(0.1, 10.0)]
        public double ReliabilityWeight { get; set; } = 0.2;

        [Required]
        [Range(1, 1000)]
        public int MaxLatencyThresholdMs { get; set; } = 200;

        [Required]
        [Range(0.0, 1.0)]
        public double MaxErrorRateThreshold { get; set; } = 0.05;

        [Required]
        [Range(0.0, 100.0)]
        public double MinUptimeThreshold { get; set; } = 99.0;

        [Required]
        public List<string> EnabledProviders { get; set; } = new List<string>();

        [Required]
        [Newtonsoft.Json.JsonProperty(ObjectCreationHandling = Newtonsoft.Json.ObjectCreationHandling.Replace)]
        public List<string> AutoFailoverProviders { get; set; } = new List<string> { "SQLLiteDBOASIS" };

        [Required]
        public List<string> AutoReplicationProviders { get; set; } = new List<string>();

        [Required]
        [Newtonsoft.Json.JsonProperty(ObjectCreationHandling = Newtonsoft.Json.ObjectCreationHandling.Replace)]
        public List<string> LoadBalancingProviders { get; set; } = new List<string> { "SQLLiteDBOASIS" };

        public Dictionary<string, ProviderConfig> ProviderConfigs { get; set; } = new Dictionary<string, ProviderConfig>();

        public GeographicConfig GeographicConfig { get; set; } = new GeographicConfig();

        public CostConfig CostConfig { get; set; } = new CostConfig();

        public PerformanceConfig PerformanceConfig { get; set; } = new PerformanceConfig();

        public SecurityConfig SecurityConfig { get; set; } = new SecurityConfig();

        public MonitoringConfig MonitoringConfig { get; set; } = new MonitoringConfig();
    }

    public class ProviderConfig
    {
        [Required]
        public string ProviderType { get; set; }

        [Required]
        public bool IsEnabled { get; set; } = true;

        [Required]
        [Range(1, 100)]
        public int Weight { get; set; } = 50;

        [Required]
        [Range(100, 30000)]
        public int TimeoutMs { get; set; } = 5000;

        [Required]
        [Range(1, 1000)]
        public int MaxConnections { get; set; } = 100;

        [Required]
        [Range(0.0, 1.0)]
        public double ErrorThreshold { get; set; } = 0.05;

        [Required]
        [Range(0.0, 100.0)]
        public double MinUptime { get; set; } = 99.0;

        [Required]
        [Range(1, 1000)]
        public int MaxLatencyMs { get; set; } = 200;

        public string Endpoint { get; set; }
        public string ApiKey { get; set; }
        public string SecretKey { get; set; }
        public Dictionary<string, string> CustomSettings { get; set; } = new Dictionary<string, string>();
    }

    public class GeographicConfig
    {
        [Required]
        public bool IsEnabled { get; set; } = true;

        [Required]
        public string DefaultRegion { get; set; } = "Global";

        [Required]
        public string UserLocation { get; set; } = "Unknown";

        [Required]
        [Range(0.0, 1000.0)]
        public double MaxDistanceKm { get; set; } = 500.0;

        [Required]
        [Range(1, 100)]
        public int MaxNetworkHops { get; set; } = 10;

        [Required]
        [Range(1, 1000)]
        public int MaxLatencyMs { get; set; } = 200;

        public Dictionary<string, GeographicRegion> Regions { get; set; } = new Dictionary<string, GeographicRegion>();
    }

    public class GeographicRegion
    {
        [Required]
        public string Name { get; set; }

        [Required]
        public string Country { get; set; }

        [Required]
        public string City { get; set; }

        [Required]
        public double Latitude { get; set; }

        [Required]
        public double Longitude { get; set; }

        [Required]
        public string TimeZone { get; set; }

        [Required]
        [Range(0.0, 1000.0)]
        public double MaxLatencyMs { get; set; } = 100.0;

        [Required]
        [Range(1, 100)]
        public int MaxNetworkHops { get; set; } = 5;
    }

    public class CostConfig
    {
        [Required]
        public bool IsEnabled { get; set; } = true;

        [Required]
        public string Currency { get; set; } = "USD";

        [Required]
        [Range(0.0, 1000.0)]
        public double MaxCostPerOperation { get; set; } = 1.0;

        [Required]
        [Range(0.0, 1000.0)]
        public double MaxStorageCostPerGB { get; set; } = 0.1;

        [Required]
        [Range(0.0, 1000.0)]
        public double MaxComputeCostPerHour { get; set; } = 0.5;

        [Required]
        [Range(0.0, 1000.0)]
        public double MaxNetworkCostPerGB { get; set; } = 0.05;

        public Dictionary<string, CostAnalysisDNA> ProviderCosts { get; set; } = new Dictionary<string, CostAnalysisDNA>();
    }

    public class CostAnalysisDNA
    {
        public string ProviderType { get; set; }
        public double StorageCostPerGB { get; set; }
        public double ComputeCostPerHour { get; set; }
        public double NetworkCostPerGB { get; set; }
        public double TransactionCost { get; set; }
        public double ApiCallCost { get; set; }
        public double TotalCost { get; set; }
        public string Currency { get; set; }
        public DateTime LastUpdated { get; set; }
        public int CostEfficiencyScore { get; set; }
    }

    public class PerformanceConfig
    {
        [Required]
        public bool IsEnabled { get; set; } = true;

        [Required]
        [Range(1, 10000)]
        public int MaxResponseTimeMs { get; set; } = 1000;

        [Required]
        [Range(0.0, 1.0)]
        public double MaxErrorRate { get; set; } = 0.05;

        [Required]
        [Range(0.0, 100.0)]
        public double MinUptime { get; set; } = 99.0;

        [Required]
        [Range(1, 1000)]
        public int MinThroughputMbps { get; set; } = 10;

        [Required]
        [Range(1, 100)]
        public int MaxConcurrentConnections { get; set; } = 100;

        [Required]
        [Range(1, 1000)]
        public int QueueDepthThreshold { get; set; } = 50;

        [Required]
        [Range(0.0, 100.0)]
        public double MaxCpuUsage { get; set; } = 80.0;

        [Required]
        [Range(0.0, 100.0)]
        public double MaxMemoryUsage { get; set; } = 80.0;
    }

    public class SecurityConfig
    {
        [Required]
        public bool IsEnabled { get; set; } = true;

        [Required]
        public bool RequireEncryption { get; set; } = true;

        [Required]
        public bool RequireAuthentication { get; set; } = true;

        [Required]
        public bool RequireAuthorization { get; set; } = true;

        [Required]
        [Range(1, 1000)]
        public int MaxRetryAttempts { get; set; } = 3;

        [Required]
        [Range(1000, 3600000)]
        public int SessionTimeoutMs { get; set; } = 300000;

        [Required]
        [Range(1, 100)]
        public int MaxConcurrentSessions { get; set; } = 10;

        public List<string> AllowedIPs { get; set; } = new List<string>();
        public List<string> BlockedIPs { get; set; } = new List<string>();
        public Dictionary<string, string> SecurityHeaders { get; set; } = new Dictionary<string, string>();
    }

    public class MonitoringConfig
    {
        [Required]
        public bool IsEnabled { get; set; } = true;

        [Required]
        [Range(1000, 3600000)]
        public int MetricsCollectionIntervalMs { get; set; } = 30000;

        [Required]
        [Range(1, 1000)]
        public int MaxMetricsHistory { get; set; } = 100;

        [Required]
        [Range(1, 100)]
        public int AlertThreshold { get; set; } = 5;

        [Required]
        public bool EnableRealTimeMonitoring { get; set; } = true;

        [Required]
        public bool EnablePerformanceProfiling { get; set; } = true;

        [Required]
        public bool EnableCostTracking { get; set; } = true;

        [Required]
        public bool EnableGeographicTracking { get; set; } = true;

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


