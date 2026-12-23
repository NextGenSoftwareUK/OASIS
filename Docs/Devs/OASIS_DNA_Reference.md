# OASIS DNA Reference Guide

Complete documentation for every setting in `OASIS_DNA.json`. Status column indicates whether the setting is actively wired up and taking effect in the current codebase.

**Status key:**
- ✅ Wired up and active
- ⚠️ Partially wired / read but logic incomplete
- 🔧 Config read, feature not yet fully implemented
- ❌ Not wired up / placeholder / null

---

## Top-Level Fields

| Setting | Current Value | Status | Description |
|---|---|---|---|
| `IsProduction` | `false` | ✅ | Switches between dev and production behaviour throughout the API. Set `true` on Railway live. |
| `Terms` | Lorem ipsum | ⚠️ | Terms of service text served to clients. Currently placeholder — replace with real terms before launch. |
| `OASISSystemAccountId` | empty | ❌ | GUID of the OASIS system/admin avatar. Boot finds that account by its email and sets this value every boot, discarding any configured value, so leave it empty. |
| `OASISAPIURL` | `https://dev.api...` | ✅ | The base URL of this API instance. Used in email verification links, redirect URLs, and ONET registration. **Must be the live URL in production.** |
| `NetworkId` | `onet-network` | ✅ | Identifier for the ONET peer-to-peer network this node belongs to. |
| `SettingsLookupHolonId` | `00000000-...` | 🔧 | Future: load DNA settings from a Holon stored on the network instead of from the file. All zeros = disabled, use file. |
| `StatsCacheEnabled` | `false` | ✅ | Caches global stats (avatar count, karma totals etc.) to reduce DB hits. |
| `StatsCacheTtlSeconds` | `45` | ✅ | How long cached stats are considered fresh (seconds). |

---

## Logging

| Setting | Current Value | Status | Description |
|---|---|---|---|
| `LoggingFramework` | `Default` | ✅ | Logging backend to use. Options: `Default`, `NLog`, `Serilog`. |
| `AlsoUseDefaultLogProvider` | `false` | ✅ | When using a third-party framework, also pipe output to the built-in .NET logger. |
| `FileLoggingMode` | `0` | ✅ | `0` = Off, `1` = Errors only, `2` = All. |
| `ConsoleLoggingMode` | `1` | ✅ | `0` = Off, `1` = All. Currently logging everything to console. |
| `LogToConsole` | `true` | ✅ | Master switch for console output. |
| `ShowColouredLogs` | `true` | ✅ | ANSI colour codes on console output. |
| `DebugColour` / `InfoColour` / `WarningColour` / `ErrorColour` | `15/10/14/12` | ✅ | Console colour codes (Windows ANSI). |
| `LogToFile` | `false` | ✅ | Master switch for file logging. Disable in Railway (use console → log aggregator instead). |
| `LogPath` / `LogFileName` | `C:\Users\USER\...` | ⚠️ | Local dev path only — irrelevant when `LogToFile` is false. Update if enabling file logging. |
| `MaxLogFileSize` | `1000000` | ✅ | Max bytes before log file rotates (1 MB). |
| `NumberOfRetriesToLogToFile` | `3` | ✅ | Retries on file write failure before giving up. |
| `RetryLoggingToFileEverySeconds` | `1` | ✅ | Delay between file write retries. |
| `InsertExtraNewLineAfterLogMessage` | `false` | ✅ | Adds blank line between log entries for readability. |
| `IndentLogMessagesBy` | `1` | ✅ | Number of spaces to indent log message body. |

---

## ErrorHandling

| Setting | Current Value | Status | Description |
|---|---|---|---|
| `ShowStackTrace` | `false` | ✅ | Include stack traces in error responses. **Keep false in production** — exposes internals. |
| `ThrowExceptionsOnErrors` | `false` | ✅ | Re-throw exceptions after logging. False = swallow and return error result. |
| `ThrowExceptionsOnWarnings` | `false` | ✅ | Re-throw on warnings. |
| `LogAllErrors` | `true` | ✅ | Log every error regardless of caller handling. |
| `LogAllWarnings` | `true` | ✅ | Log every warning. |
| `ErrorHandlingBehaviour` | `1` | ✅ | `0` = Silent, `1` = Log only, `2` = Throw. |
| `WarningHandlingBehaviour` | `1` | ✅ | Same enum as above, applied to warnings. |

---

## Security

| Setting | Current Value | Status | Description |
|---|---|---|---|
| `HideVerificationToken` | `true` | ✅ | Strips email verification token from API responses. Token is sent by email only. |
| `StrictAvatarAvailabilityCheck` | `false` | ⚠️ | Off: sign-up and username/email changes ask the current provider only, and a failed lookup counts as free. On: the current provider and every provider in `AutoFailOverProvidersForCheckIfEmailAlreadyInUse` / `...UsernameAlreadyInUse` must answer; if one cannot, the request is refused with "please try again" and nothing is created. Turn on only when each of those providers reports a missing avatar as not found. |
| `HideRefreshTokens` | `true` | ✅ | Strips refresh token from most responses. Prevents token leakage in logs/responses. |
| `SecretKey` | set only in the deployed DNA, never in a committed file | ✅ | JWT signing secret. **Never share or commit the live value.** Rotate if compromised. |
| `RemoveOldRefreshTokensAfterXDays` | `0` | ⚠️ | Purge expired refresh tokens from storage after N days. `0` = never purge automatically. Should be set (e.g. `7`). |
| `JwtTokenExpirationMinutes` | `15` | ✅ | Access token lifetime. 15 min is standard — short enough to limit blast radius if stolen. |
| `RefreshTokenExpirationDays` | `7` | ✅ | Refresh token lifetime. User stays logged in for 7 days without re-authenticating. |
| `AvatarPassword.BCryptEncryptionEnabled` | `true` | ✅ | BCrypt hash applied to avatar passwords. |
| `AvatarPassword.Rijndael256EncryptionEnabled` | `true` | ✅ | AES-256 layer on top of BCrypt. |
| `AvatarPassword.Rijndael256Key` | set only in the deployed DNA, never in a committed file | ✅ | AES encryption key for passwords. **Must be kept secret and rotated if compromised.** |
| `AvatarPassword.QuantumEncryptionEnabled` | `true` | 🔧 | Quantum-resistant layer — wired up but algorithm implementation is in progress. |
| `OASISProviderPrivateKeys.BCryptEncryptionEnabled` | `true` | ✅ | BCrypt applied to stored provider private keys (Solana, Ethereum etc.). |
| `OASISProviderPrivateKeys.Rijndael256EncryptionEnabled` | `true` | ✅ | AES-256 applied to provider private keys. |
| `OASISProviderPrivateKeys.Rijndael256Key` | set only in the deployed DNA, never in a committed file | ✅ | AES key for provider private key encryption. **Keep secret.** |
| `OASISProviderPrivateKeys.QuantumEncryptionEnabled` | `true` | 🔧 | As above — partially implemented. |
| `RequireApiKey` | `false` | ⚠️ | When `true`, every request must include a valid API key header. Currently disabled — consider enabling per-route for WEB6 endpoints. |
| `ApiKey` | `""` | ⚠️ | The API key value to validate against when `RequireApiKey` is true. Empty = not set. |
| `RateLimiting.Enabled` | `true` | ✅ | Global rate limiting on all endpoints. |
| `RateLimiting.RequestsPerWindow` | `100` | ✅ | Maximum requests allowed per time window per client. |
| `RateLimiting.WindowSeconds` | `60` | ✅ | Duration of the rate limit window in seconds. So: 100 requests per minute. |
| `RateLimiting.WindowSegments` | `6` | ✅ | Sliding window subdivisions (smoother than fixed window). 6 segments × 10 sec each. |
| `RateLimiting.QueueLimit` | `0` | ✅ | Requests beyond the limit are queued up to this count. `0` = reject immediately (429). |

---

## Email

| Setting | Current Value | Status | Description |
|---|---|---|---|
| `EmailFrom` | `anorak@oasisomniverse.one` | ✅ | Sender address for all system emails. |
| `SmtpHost` | `mailuk2.promailserver.com` | ✅ | SMTP relay host. |
| `SmtpPort` | `25` | ✅ | SMTP port (25 = unauthenticated relay — check if TLS/587 is available on this host). |
| `SmtpUser` | `anorak@oasisomniverse.one` | ✅ | SMTP login username. |
| `SmtpPass` | `` `ipmq0...` `` | ✅ | SMTP password. Stored in plain text here — consider moving to env var. |
| `ResendKey` | set only in the deployed DNA, never in a committed file | ✅ | Resend.com API key — used as the modern email path. Takes priority over SMTP when configured. |
| `DisableAllEmails` | `false` | ✅ | Master kill switch — disables all outbound email without removing config. Useful for testing. |
| `SendVerificationEmail` | `true` | ✅ | Whether to send email address verification on registration. |
| `OASISWebSiteURL` | `https://dev.oportal...` | ✅ | Base URL embedded in email links (verify, reset password etc.). **Must be live URL in production.** |
| `PasswordResetReturnHosts` | `["oportal.oasisomniverse.one", "dev.oportal.oasisomniverse.one", "portal.oasisomniverse.one", "piper.oasisomniverse.one"]` | ✅ | Hosts a password-reset link may point at when the caller passes its own reset page, besides the host of `OASISWebSiteURL`. Lists the OASIS portals and partner apps that keep their own reset page (PIPER). The address must also be https on the default port with no query. A configured list replaces the default; to allow a new partner domain, add it here. |

---

## StorageProviders

### Global switches

| Setting | Current Value | Status | Description |
|---|---|---|---|
| `LogSwitchingProviders` | `true` | ✅ | Logs every time the active provider changes (failover/load balance). |
| `ProviderMethodCallTimeOutSeconds` | `99` | ✅ | Max seconds to wait for any provider operation before timing out. |
| `ActivateProviderTimeOutSeconds` | `10` | ✅ | Max seconds to wait when activating a new provider connection. |
| `DectivateProviderTimeOutSeconds` | `10` | ✅ | Max seconds to wait when gracefully closing a provider connection. |
| `AutoReplicationEnabled` | `false` | ✅ | When `true`, writes are replicated to all providers in `AutoReplicationProviders`. Currently off — enabling will increase write latency and cost. |
| `AutoFailOverEnabled` | `true` | ✅ | When a provider fails, automatically switches to the next available one. |
| `AutoLoadBalanceEnabled` | `false` | ✅ | Distributes read requests across providers based on performance/availability. **Development enabled for testing by David on 21 Nov 2026; staging/production saved DNA remain false.** Root shared defaults/full templates and isolated test fixtures retain false; the canonical Development override is true. STAR app-generation templates retain their pre-existing true defaults (a separate app-creation profile), without changing deployed staging/production settings. Development WEB4–WEB10 reused their existing images and their running startup DNA files were verified true. This does not certify PIPER completeness or HoloOASIS reliability; continue targeted verification. |
| `AutoLoadBalanceReadPollIntervalMins` | `10` | ✅ | How often (minutes) the load balancer re-evaluates provider health for reads. |
| `AutoLoadBalanceWritePollIntervalMins` | `10` | ✅ | Same for writes. |
| `AutoReplicationProviders` | Long list | ✅ | Comma-separated providers that participate in auto-replication (when enabled). |
| `AutoLoadBalanceProviders` | Long list | ✅ | Providers included in load balancing rotation. |
| `AutoFailOverProviders` | Long list | ✅ | Providers tried in order on failover. |
| `AutoFailOverProvidersForAvatarLogin` | `MongoDBOASIS` | ✅ | Only MongoDB for login failover — keeps auth fast and reliable. |
| `AutoFailOverProvidersForCheckIfEmailAlreadyInUse` | `MongoDBOASIS` | ✅ | Registration uniqueness check always hits MongoDB only. |
| `AutoFailOverProvidersForCheckIfUsernameAlreadyInUse` | `MongoDBOASIS` | ✅ | Same. |
| `AutoFailOverProvidersForCheckIfOASISSystemAccountExists` | `MongoDBOASIS` | ✅ | System account bootstrap check — MongoDB only. |
| `OASISProviderBootType` | `Warm` | ✅ | `Warm` = providers are pre-initialised at startup. `Cold` = lazy-init on first use. Warm reduces first-request latency. |

### Individual provider configs

| Provider | Status | Notes |
|---|---|---|
| `MongoDBOASIS` | ✅ **Primary active provider** | Currently pointing to DEV DB (`OASISAPI_DEV`). Live has `OASISAPI_LIVE` uncommented. Connection string contains credentials — move to env var. |
| `HoloOASIS` | 🔧 Points to `localhost:8888` | Holo conductor not running in prod. `UseLocalNode: true` means it will try localhost — will silently fail and be bypassed by failover. |
| `EOSIOOASIS` | ⚠️ Test keys exposed | `localhost:8888` connection — not live. Keys are labelled as needing replacement before use. |
| `TelosOASIS` | 🔧 | Configured against mainnet but no active usage in prod flows. |
| `SEEDSOASIS` | 🔧 | Hypha node configured, not actively used. |
| `ThreeFoldOASIS` | ❌ | Empty connection string — not configured. |
| `EthereumOASIS` | ⚠️ Test keys exposed | Pointing to Nethereum test chain — not mainnet. Keys labelled as needing replacement. |
| `ArbitrumOASIS` | ⚠️ Test keys exposed | Sepolia testnet. Shared private key with Rootstock/Polygon — all need new keys before mainnet. |
| `RootstockOASIS` | ⚠️ Test keys exposed | RSK testnet. Same shared private key. |
| `PolygonOASIS` | ⚠️ Test keys exposed | Amoy testnet. Same shared private key. |
| `SQLLiteDBOASIS` | ✅ | Local SQLite file — used as local fallback/test. Works in dev, not useful in Railway. |
| `IPFSOASIS` | 🔧 Points to localhost | `localhost:5001` — IPFS daemon not running in prod. Bypassed by failover. |
| `Neo4jOASIS` | 🔧 Points to localhost | Local Bolt connection — not prod. |
| `SolanaOASIS` | ⚠️ | Devnet connection string. Private/public keys differ between DEV and LIVE backups — verify which is correct before mainnet use. |
| `CargoOASIS` | ❌ | All fields empty — not configured. |
| `LocalFileOASIS` | ✅ | `wallets.json` flat file — used as lightweight local fallback. |
| `PinataOASIS` | ✅ | IPFS pinning via Pinata. JWT and API key are in the connection string — consider moving to env var. |
| `BitcoinOASIS` through `GoogleCloudOASIS` | ❌ | All `null` — providers registered but not configured. Will be skipped by all provider selection logic. |

---

### DynamoDB storage

Configure `OASIS.StorageProviders.DynamoDBOASIS` to enroll the DynamoDB provider by its own identity. Set `Region` and either `AccessKey` and `SecretKey`, with `SessionToken` when issued, or set `UseDefaultCredentials`. Add `ServiceUrl` when the host should target a dedicated endpoint such as the owned DynamoDB Local instance used in [browser CI 49192026389](https://github.com/NextGenSoftwareUK/OASIS/actions/runs/49192026389). A sandbox host also needs the provider in its routing roster and an applicable storage tariff. Sandy (GPT)

## OASISHyperDriveConfig

The HyperDrive is the intelligent multi-provider orchestration layer — it sits above the raw `StorageProviders` config and applies scoring-based provider selection.

> **Note:** `HyperDriveMode` defaults to `"Legacy"`, which uses the older manager-specific provider paths. The only other valid value is `"OASISHyperDrive2"`. DNA loading rejects unknown values instead of silently selecting a different runtime.

| Setting | Status | Description |
|---|---|---|
| `IsEnabled` | 🔧 (bypassed by Legacy mode) | Master switch for HyperDrive. |
| `EnableHostedSync` | `false` | Enables the durable v2 sync API and hosted command/change-capture workers. When true, ONODE startup fails unless its default provider implements the authoritative sync contracts. The ordered provider fan-out worker runs only when `AutoReplicationEnabled` is also true. |
| `EnableSyncHistoryCompaction` | `true` | Runs the hosted retention-watermark compactor when hosted sync is enabled. Startup fails if the authoritative provider lacks the maintenance contract. |
| `SyncHistoryCompactionIntervalMinutes` | `60` | Interval between hosted change-feed compaction passes (1–10,080 minutes). |
| `InactiveSyncDeviceRetentionDays` | `30` | Devices unseen for this period stop holding back compaction. Returning stale devices receive an authoritative snapshot before deltas resume. |
| `DefaultStrategy` | `Auto` | How to pick a provider: `Auto`, `Performance`, `Cost`, `Geographic`, `RoundRobin`. |
| `AutoFailoverEnabled` | `true` | HyperDrive-level failover (separate from StorageProviders failover). |
| `AutoReplicationEnabled` | `true` | HyperDrive-level replication. |
| `AutoLoadBalancingEnabled` | `true` | HyperDrive-level load balancing. |
| `MaxRetryAttempts` | `3` | Retries per operation before giving up. |
| `RequestTimeoutMs` | `5000` | Per-request timeout (5 sec). |
| `HealthCheckIntervalMs` | `30000` | How often providers are health-checked (30 sec). |
| `MaxConcurrentRequests` | `100` | Global concurrency cap across all providers. |
| **Scoring weights** | | Control how providers are ranked for selection. All should sum to 1.0 within each group. |
| `PerformanceWeight` | `0.4` | How much raw speed matters. |
| `CostWeight` | `0.3` | How much per-operation cost matters. |
| `GeographicWeight` | `0.2` | How much proximity to user matters. |
| `AvailabilityWeight` | `0.1` | How much historical uptime matters. |
| `LatencyWeight` | `0.5` | Within performance scoring — latency vs throughput. |
| `ThroughputWeight` | `0.3` | Within performance scoring. |
| `ReliabilityWeight` | `0.2` | Within performance scoring. |
| `MaxLatencyThresholdMs` | `200` | Providers over this latency are deprioritised. |
| `MaxErrorRateThreshold` | `0.05` | Providers with >5% errors are deprioritised. |
| `MinUptimeThreshold` | `99.0` | Providers below 99% uptime are deprioritised. |
| `EnabledProviders` | MongoDB, SQLite, Ethereum, IPFS | Which providers HyperDrive manages. |
| **PerProviderConfigs** | | Per-provider weight, timeout, error threshold. MongoDB=80, SQLite=90 (highest priority), Ethereum=70, IPFS=75. |
| **GeographicConfig** | | Regions defined: US-East, US-West, Europe, London, Asia/Tokyo. Used to route reads to nearest provider. Currently `IsEnabled: true` but bypassed by Legacy mode. |
| **CostConfig** | | Per-provider cost per GB/hour/transaction. SQLite cheapest (0.06/op), Ethereum most expensive (0.81/op). Used for cost-optimised routing. |
| **PerformanceConfig** | | Thresholds: max 1000ms response, max 5% error rate, min 99% uptime, min 10 Mbps. |
| **SecurityConfig** | | Requires encryption, auth, and authz on all HyperDrive operations. Session timeout 5 min, max 10 concurrent sessions. `AllowedIPs`/`BlockedIPs` are empty (open). |
| **MonitoringConfig** | | Metrics collected every 30 sec, real-time monitoring enabled, cost tracking enabled. No monitoring endpoints configured (`MonitoringEndpoints: []`). |

---

## HyperDriveMode

| Value | Effect |
|---|---|
| `"Legacy"` | **Current setting.** Uses the StorageProviders auto-failover/load-balance logic. HyperDrive config above is ignored. |
| `"OASISHyperDrive2"` | Activates the v2 direct-provider routing pipeline. Keep this opt-in until the migration and release gates in `OASIS_EDGE_RUNTIME_OFFLINE_SYNC_ARCHITECTURE.md` pass. |

---

## ReplicationRules

Controls when and how data is replicated across providers. Active when `AutoReplicationEnabled: true` in StorageProviders (currently false) or when HyperDrive mode is enabled.

| Setting | Current Value | Status | Description |
|---|---|---|---|
| `Mode` | `Auto` | ✅ | `Auto` = system decides when to replicate. `Manual` = explicit trigger only. |
| `IsEnabled` | `true` | ⚠️ | Rules are defined but replication itself is off (`AutoReplicationEnabled: false`). |
| `MaxReplicationsPerMonth` | `1000` | ✅ | Hard cap to prevent runaway costs. |
| `CostThreshold` | `0.0` | ⚠️ | Maximum cost (USD) per replication before it's skipped. `0` = no threshold (replicate regardless of cost). Should be set. |
| `FreeProvidersOnly` | `false` | ✅ | When `true`, only replicates to providers with zero gas/transaction fees. |
| `GasFeeThreshold` | `0.01` | ✅ | Skip replication to blockchain providers if gas fee exceeds $0.01. |
| `ReplicationTriggers` | Test placeholder | ⚠️ | Rules defining *when* to trigger replication (e.g. on write, on schedule). Currently just a test entry with no condition or action. |
| `ProviderRules` | `[]` | ❌ | Per-provider replication rules. Not configured. |
| `DataTypeRules` | `[]` | ❌ | Replicate only certain data types. Not configured. |
| `ScheduleRules` | Test placeholder | ⚠️ | Scheduled replication jobs. Currently just a test entry. |
| **CostOptimization** | | |
| `MaxCostPerReplication` | `$0.01` | ✅ | Hard cap per individual replication operation. |
| `MaxCostPerMonth` | `$10.00` | ✅ | Monthly replication budget. |
| `AvoidHighGasProviders` | `true` | ✅ | Skip blockchain providers with high gas. |
| **IntelligentSelection** | Algorithm: Intelligent | 🔧 | ML-style provider selection for replication targets. Weights: cost 30%, performance 30%, reliability 20%, security 10%, geography 5%, availability 5%. Learning enabled. Not fully active in Legacy mode. |

---

## FailoverRules

Controls automatic failover when a provider becomes unavailable.

| Setting | Current Value | Status | Description |
|---|---|---|---|
| `Mode` | `Auto` | ✅ | Automatic failover — no manual intervention needed. |
| `IsEnabled` | `true` | ✅ | Failover is active. |
| `MaxFailoversPerMonth` | `100` | ✅ | Cap on total failover events per month (cost protection). |
| `CostThreshold` | `0.0` | ⚠️ | Max cost per failover before declining. `0` = no limit. |
| `FreeProvidersOnly` | `false` | ✅ | Can failover to paid providers. |
| `GasFeeThreshold` | `0.01` | ✅ | Skip blockchain failover targets if gas > $0.01. |
| `FailoverTriggers` | Test placeholder | ⚠️ | Conditions that trigger failover. Currently just a test entry. Real triggers come from provider health monitoring. |
| `ProviderRules` | `[]` | ❌ | Per-provider failover routing rules. Not configured. |
| `IntelligentSelection` | Same as Replication | 🔧 | ML-style target selection for failover. Same weights as replication. |
| `EscalationRules` | `[]` | ❌ | Rules to escalate (e.g. alert a human) after N failovers. Not configured. |

---

## SubscriptionConfig

Controls billing tiers, quotas, and payment integration for OPORTAL subscribers.

| Setting | Current Value | Status | Description |
|---|---|---|---|
| `EnforceLocalQuota` | `false` | ✅ | Explicit opt-in for the legacy node-local HyperDrive counter. Leave false for hosted APIs, which must use authenticated subscription authority; the local counter has no avatar/subscription identity and must not be used as a shared hosted quota. |
| `PlanType` | `null` | ✅ | The active plan for this node/instance. Null = Free. Set dynamically per avatar by the SubscriptionService. |
| `MaxReplicationsPerMonth` | `100` | ✅ | How many cross-provider replications the free plan allows per month. |
| `MaxFailoversPerMonth` | `10` | ✅ | Free plan failover cap. |
| `MaxRequestsPerMonth` | `1000` | ✅ | Request limit used only when `EnforceLocalQuota` is explicitly enabled. Hosted enforcement belongs to the authenticated subscription authority. |
| `MaxStorageGB` | `1` | ✅ | Free plan HyperDrive storage cap (GB). |
| `PayAsYouGoEnabled` | `false` | ✅ | When `true`, requests beyond plan quota are charged at overage rates instead of blocked. |
| `CostPerReplication` | `0.0` | ⚠️ | Overage cost per replication (used when PayAsYouGo is on). Zero = not yet priced. |
| `CostPerFailover` | `0.0` | ⚠️ | Overage cost per failover. Zero = not priced. |
| `CostPerGB` | `0.0` | ⚠️ | Overage cost per GB over limit. Zero = not priced. |
| `Currency` | `USD` | ✅ | Currency for all billing figures. |
| `BillingCycle` | `Monthly` | ✅ | Billing period. Monthly is the only implemented cycle. |
| `UsageAlerts` | Test entry | ⚠️ | Alerts fired when usage crosses a percentage threshold. Infrastructure is wired; the test entry has `Threshold: 0` and no notification channels — not actually alerting anything yet. |
| `QuotaNotifications` | Test entry | ⚠️ | Notifications when quota types are reached. Same situation — test placeholder, no channels configured. |
| **Stripe** | All empty | ⚠️ | Payment integration. Keys must be set via Railway env vars (`STRIPE_SECRET_KEY` etc.) for checkout to work. See env var names below. |
| `Stripe.SecretKey` | `""` | ⚠️ | Set via `STRIPE_SECRET_KEY` env var. Server-side only — never expose to frontend. |
| `Stripe.PublishableKey` | `""` | ⚠️ | Set via `STRIPE_PUBLISHABLE_KEY` env var. Safe to expose to frontend for Stripe.js. |
| `Stripe.WebhookSecret` | `""` | ⚠️ | Set via `STRIPE_WEBHOOK_SECRET` env var. Used to verify Stripe webhook signatures. |
| `Stripe.PriceBronze` | `""` | ⚠️ | Set via `STRIPE_PRICE_BRONZE`. Get from Stripe Dashboard → Products → Bronze → price_xxx. |
| `Stripe.PriceSilver` | `""` | ⚠️ | Set via `STRIPE_PRICE_SILVER`. |
| `Stripe.PriceGold` | `""` | ⚠️ | Set via `STRIPE_PRICE_GOLD`. |
| `Stripe.PriceEnterprise` | `""` | ⚠️ | Set via `STRIPE_PRICE_ENTERPRISE`. |

**Plan limits** are not DNA settings. WEB4 owns them in code, in `ONODE/NextGenSoftware.OASIS.API.ONODE.WebAPI/Services/Subscription/SubscriptionUsagePolicyProvider.cs`:

| Plan | Requests/month | Daily calls (before karma) | Daily tokens | Monthly budget |
|---|---:|---:|---:|---:|
| Free | 30,000 | 1,000 | 50,000 | $1 |
| Bronze | 300,000 | 10,000 | 250,000 | $10 |
| Silver | 3,000,000 | 100,000 | 1,000,000 | $50 |
| Gold | 30,000,000 | 1,000,000 | 5,000,000 | $250 |
| Enterprise | Unlimited | Unlimited | Unlimited | Unlimited |

### SubscriptionConfig.PlatformExposure

What happens when a metered call's provider outcome stays unknown. After the hold period the reservation leaves the user's budget and delegated grant and becomes a platform-exposure record: never recorded as zero cost, and later provider evidence settles it against the platform, not the user. Administrators read `GET /api/subscription/usage/admin/platform-exposure`.

| Key | Default | Meaning |
|---|---|---|
| `UnknownOutcomeHoldHours` | `24` | Hours after the execution lease expired before the hold moves. At least 1. |
| `MonthlyUserCapPercentOfAiBudget` | `25` | Most that can move per user per month, as a percentage of the plan's monthly AI budget. Above it the hold stays and is flagged for an administrator. |
| `UnlimitedPlanMonthlyUserCapUsd` | `50` | The cap for plans without a monthly AI budget (Enterprise), where a percentage of 0 would mean nothing. |
| `MonthlyAlertThresholdUsd` | `100` | WEB4 logs a warning when one month's total platform exposure passes this. |
| `ApplyToExistingHolds` | `false` | When false, holds authorized before this policy first ran are only reported (dry run), never changed. |

---

## DataPermissions

Controls what data avatars and holons can read/write, and which providers can see it.

> **Note:** All `IsEnabled` flags are `true` and `AuthenticationRequired` is `true`, but the `Fields`, `HolonTypes`, `Providers`, `Rules`, and `AccessPolicies` arrays are all empty. The framework is wired up and enforces authentication, but no fine-grained field/holon/provider restrictions have been configured yet.

| Setting | Current Value | Status | Description |
|---|---|---|---|
| `AvatarPermissions.IsEnabled` | `true` | ✅ | Avatar data permission layer is active. |
| `AvatarPermissions.Fields` | `[]` | ⚠️ | Which avatar fields are restricted. Empty = all fields accessible to authenticated users. Add entries to lock down e.g. `PrivateKey`, `Email`. |
| `AvatarPermissions.DefaultPermission` | `Read` | ✅ | Unauthenticated or unconfigured avatars default to read-only access. |
| `AvatarPermissions.ProviderOverrides` | `{}` | ❌ | Override permissions per storage provider. Not configured. |
| `HolonPermissions.IsEnabled` | `true` | ✅ | Holon data permission layer is active. |
| `HolonPermissions.HolonTypes` | `[]` | ⚠️ | Which holon types have restrictions. Empty = no per-type restrictions. |
| `HolonPermissions.DefaultPermission` | `Read` | ✅ | Default to read-only. |
| `HolonPermissions.ProviderOverrides` | `{}` | ❌ | Not configured. |
| `ProviderPermissions.IsEnabled` | `true` | ✅ | Provider-level permission layer active. |
| `ProviderPermissions.Providers` | `[]` | ❌ | Which providers have access to what. Empty = no restrictions beyond auth. |
| `FieldLevelPermissions.IsEnabled` | `true` | ✅ | Field-level encryption/access layer active. |
| `FieldLevelPermissions.Rules` | `[]` | ❌ | No field-level rules defined. Should eventually contain rules like "encrypt `Email` at rest" or "only admin can read `PrivateKey`". |
| `AccessControl.IsEnabled` | `true` | ✅ | Access control layer enforced. |
| `AccessControl.AuthenticationRequired` | `true` | ✅ | All data operations require a valid JWT. |
| `AccessControl.AuthorizationLevel` | `Authenticated` | ✅ | Any authenticated user can access data. Options likely include `Admin`, `Owner`, `Role`. |
| `AccessControl.EncryptionLevel` | `Standard` | ✅ | Data encrypted at standard level in transit and at rest. Options: `None`, `Standard`, `High`, `Quantum`. |
| `AccessControl.AuditLogging` | `true` | ✅ | All data access events are logged for audit trails. |
| `AccessControl.AccessPolicies` | `[]` | ❌ | Named access policies (e.g. "AdminOnly", "OwnerOnly"). None configured — everything falls back to `AuthorizationLevel`. |

---

## IntelligentMode

Cross-cutting AI/ML optimisation layer that learns from usage patterns to improve provider selection, cost, and performance over time.

| Setting | Current Value | Status | Description |
|---|---|---|---|
| `IsEnabled` | `true` | 🔧 | Master switch. Read by the system but full learning pipeline not yet complete. |
| `AutoOptimization` | `true` | 🔧 | Automatically adjusts weights and strategies based on observed outcomes. |
| `CostAwareness` | `true` | 🔧 | Feeds cost data into optimisation decisions. |
| `PerformanceOptimization` | `true` | 🔧 | Feeds latency/throughput data in. |
| `SecurityOptimization` | `true` | 🔧 | Prefers providers with better security posture. |
| `LearningEnabled` | `true` | 🔧 | Enables the reinforcement learning loop. |
| `AdaptationSpeed` | `Medium` | 🔧 | How quickly the system shifts weights. Options: `Slow`, `Medium`, `Fast`. |
| `OptimizationGoals` | `[]` | ❌ | Named goals (e.g. "MinimiseCost", "MaximiseUptime"). None configured — uses defaults. |

---

## Keeping the DNA copies in sync

There is one key set: `OASIS Architecture/NextGenSoftware.OASIS.API.DNA/Default/OASIS_DNA.json`. Every key in it binds to a
typed property of the DNA classes (`DnaKeySetTests`), and the generated key index at the end of this page lists every key.
Every other copy carries exactly the same setting names (values differ per environment):

| Copy | Rule |
|---|---|
| `OASIS_DNA.Development.json`, the Native EndPoint and ONODE.Core test harness copies | exact key set |
| STAR ODK `STARDNA/DNA/Default/OASIS_DNA.json` and the NuGet OAPP template `OASIS_DNA.json` (STAR ODK submodule) | exact key set |
| Provider test projects under `Providers/` (`OASIS_DNA.json`, `OASIS_DNA.Development.json`) | every key, plus settings of their own that their tests read |
| Railway `OASIS_DNA_JSON` of WEB4-WEB10 in dev, staging and production | exact key set |
| The local backups `C:\Source\BACKUP\DEV` and `LIVE` (JSON with `//` comments) | exact key set |
| `OASIS_DNA_SYSTEM.json` | not compared: it is the encrypted system DNA |
| `Core.TestHarness/OASIS_DNA_Override.json` | not compared: a partial override by design |

Check (names only, never values): `python3 Scripts/check_dna_key_sync.py` (the repo copies; CI runs it in
`.github/workflows/dna-key-sync.yml`), with `--railway` for the Railway copies and `--backups C:/Source/BACKUP` for the
backups, `--list` to see the key names that differ, and `--write-doc` to regenerate the key index after changing the template.

When the template gains keys: add the typed property and its default in the DNA classes, add the key to the template, run
`--write-doc`, then bring the copies up to date without touching existing values. `node Scripts/DnaSync/sync-dna-copies.js`
does the file copies (it keeps comments). `node Scripts/DnaSync/railway-dna-sync.js --env dev` does Railway: a dry run by
default; `--apply` inserts only the missing keys as compact JSON beside the existing text (every existing value stays
byte-for-byte the same, secret-named keys are inserted empty), reads the result back and compares it, and `--redeploy`
redeploys each service. Go dev, then staging, then production.

Railway refuses a variable longer than 32,768 characters, and the full key set is about 34,000 characters. So the DNA may be
split into `OASIS_DNA_JSON`, `OASIS_DNA_JSON_2`, `OASIS_DNA_JSON_3` ...: the Docker entrypoints (`Docker/entrypoint*.sh`) join
them in order into `/app/OASIS_DNA.json` and log `OASIS_DNA.json written (N bytes from M part(s))`. They then hand the whole DNA to the
process they start as `OASIS_DNA_JSON` and remove the part variables, so code inside the container (the API, the sandbox
hosts in `Docker/host-sandbox-*.cjs`) always reads one complete `OASIS_DNA_JSON`. Code outside the container that reads
Railway variables must join the parts itself (`Scripts/railway_release_gate.py` `joined_dna`, `Scripts/DnaSync/railway-dna-sync.js`).
The hosted-sandbox publish scripts in `Scripts/Sandbox/` (shared `variables()`/`apply_values` in
`Publish-HostedSolidConfiguration.py`) still read and write `OASIS_DNA_JSON` as one value, so WEB4 keeps a single-part DNA
until they join and split parts. The sync script splits
only when given `--image-joins-parts`, which must be true for the environment: an image without the joining entrypoint would
read the first part alone and fail to start. When editing the DNA by hand in the Railway UI, edit the part that holds the key
and keep the parts in order.

## NativeImport

Native data import (see [NATIVE_DATA_IMPORT.md](NATIVE_DATA_IMPORT.md)). Every limit and timeout is here; the same defaults are written once in `NativeImportSettings` and listed in `Default/OASIS_DNA.json`. A value below 1 fails and names the setting.

| Key | Default | Meaning |
|---|---|---|
| `AllowPrivateAddresses` | `false` | Lets imports reach loopback/private addresses. Leave false on any hosted node; enable only on a dev machine |
| `SandboxMaximumRecordsPerSource` / `UserMaximumRecordsPerSource` | `500` / `5000` | Records per source for sandbox avatars / signed-in non-Wizard avatars (Wizards are uncapped) |
| `DefaultPreviewRecords` / `MaximumPreviewRecords` | `5` / `20` | Preview size when unspecified / the most a preview may ask for |
| `DefaultPageSize` / `MaximumPageSize` | `200` / `1000` | Records per page |
| `DefaultMaximumRecordsPerSource` | `10000` | Records per source when a request does not say |
| `ConnectTimeoutSeconds` / `ReadTimeoutSeconds` / `DnsTimeoutSeconds` | `10` / `30` / `5` | Timeouts against a caller's system |
| `MaximumSqliteUploadMegabytes` | `8` | Largest uploaded SQLite file |
| `MaximumSolanaAccountsPerProgram` / `SolanaSnapshotSeconds` | `10000` / `60` | Solana account cap / snapshot reuse time |
| `MaximumIpfsListingMegabytes` / `MaximumSolidResourceMegabytes` | `4` / `1` | Largest IPFS listing / SOLID resource |
| `MaximumNeo4jDiscoveredLabels` | `200` | Labels listed when a Neo4j connection names none |
| `ConnectionEncryptionKey` | empty | ⚠️ **Secret.** Encrypts connections avatars save (AES-256-GCM). Empty means saving is refused. Use a long random value; changing it makes existing saved connections unreadable. Dev and live must use different keys |
| `MaximumSavedConnectionsPerAvatar` | `10` | Saved connections per avatar |

## Sandbox

The public sandbox (see [SANDBOX_DEMO_AVATARS.md](SANDBOX_DEMO_AVATARS.md)). Set `Enabled` only on the sandbox deployment; with it false the sandbox endpoints answer 404 and nothing is ever deleted.

| Key | Default | Meaning |
|---|---|---|
| `Enabled` | `false` | Turns on the sandbox endpoints and demo-avatar cleanup |
| `Providers` | `MongoDBOASIS, SQLLiteDBOASIS, Neo4jOASIS` | Providers a demo avatar's HyperDrive routes across |
| `DemoAvatarUsernamePrefix` / `DemoAvatarEmailDomain` | `sandbox-` / `sandbox.oasisomniverse.one` | How demo avatars are named; cleanup requires both to match |
| `DemoAvatarRetentionMinutes` | `1440` | Age at which a demo avatar and all its data are removed |
| `CleanupIntervalMinutes` / `CleanupInitialDelayMinutes` | `15` / `1` | Sweep interval / delay after start-up |
| `MaximumAvatarsRemovedPerSweep` | `50` | Avatars one sweep removes |
| `ProviderOfflineDefaultSeconds` / `ProviderOfflineMinimumSeconds` / `ProviderOfflineMaximumSeconds` | `60` / `5` / `120` | How long a visitor may take a provider offline |
| `DemoNeo4jLabel` | `ShopLoyaltyMember` | Neo4j label of the demo shop's loyalty members |
| `MaximumSessionsPerAddressPerHour` / `MaximumSessionsPerDay` | `20` / `1000` | Demo avatars one address / the whole sandbox may create |

## ONET

ONET is the OASIS peer-to-peer network that allows ONODE instances to discover and communicate with each other.

| Setting | Current Value | Status | Description |
|---|---|---|---|
| `BootstrapServers` | `["https://dev.api.web4..."]` | ✅ | Known nodes used to bootstrap P2P discovery. Must point to live API in production. |
| `NetworkType` | `Internal` | ✅ | `Internal` uses the built-in Kademlia/mDNS/TCP transport; `HoloNET` uses the configured Holochain conductor. |
| `NodeId` | `""` | ⚠️ | Unique identifier for this node. Empty = auto-generated at startup. Set explicitly for stable node identity. |
| `NodePublicKey` | `""` | ⚠️ | This node's public key for P2P authentication. Empty = auto-generated. |
| `NodePrivateKey` | `""` | ⚠️ | This node's private key. Empty = auto-generated. **If set, keep secret.** |
| `TcpPort` | `38470` | ✅ | Port for direct node-to-node TCP connections. Must be open in firewall/Railway. |
| `EnableMDNS` | `true` | ✅ | Local network discovery via mDNS (useful on LAN, no effect in Railway/cloud). |
| `AutoRegisterOnBootstrap` | `true` | ✅ | Automatically announces this node to bootstrap servers on startup. |
| `EnableHyperDriveSyncHost` | `false` | 🔧 | Hosts authenticated HyperDrive v3 synchronization over ONET. Enable only when the default provider implements the hosted sync and durable peer-binding contracts. |
| `RemotelyAdvertisedProviderTypes` | `[]` | 🔒 | Explicit allow-list of `ProviderType` names eligible for signed ONET capability advertisements. A listed provider is emitted only while registered and activated, and is suppressed when HyperDrive measurements exceed the health error-rate policy; empty advertises no provider routing capability. |
| `CapabilityRegistryNodeIds` | `[]` | 🔒 | Authenticated peer ONET node IDs from which a Full ONODE pulls independently signed capability leases. This node's own `NodeId` is invalid because the quorum counts peer responses only. Empty disables server-to-server registry reconciliation. |
| `CapabilityRegistryQuorum` | `1` | 🔒 | Minimum peer registries that must answer each reconciliation cycle. DNA loading rejects zero or a value larger than the configured peer set. |
| `CapabilityRegistryReconciliationSeconds` | `30` | ✅ | Signed-lease reconciliation interval; values below five seconds are rejected. |

---

## Web6

WEB6 is the unified AI gateway — the intelligence layer that routes requests across AI providers.

| Setting | Current Value | Status | Description |
|---|---|---|---|
| `DefaultProvider` | `Auto` | ✅ | Default AI routing target. `Auto` = FAHRN picks the best provider per request. |
| `DefaultOpenServModel` | `gpt-5.4` | ✅ | Default model used when routing through OpenServ. |
| `DefaultRoutingPriority` | `cost` | ✅ | Primary optimisation objective: `cost`, `speed`, `quality`. |
| `DefaultRoutingFallbackEnabled` | `true` | ✅ | Try next provider if primary fails. |
| `PreferOpenServ` | `false` | ✅ | When `true`, always routes through OpenServ aggregator. When `false`, direct provider calls are preferred. |
| `EnableFAHRN` | `false` | ⚠️ | FAHRN (Federated Adaptive Holonic Routing Network) — the intelligent decomposition and routing engine. Currently disabled. Enable to activate multi-agent problem decomposition. |
| `EnableHolonicBraid` | `false` | ⚠️ | Holonic Braid — multi-model consensus voting. Currently disabled. Enable to have multiple models vote on answers and pick the best. |

### Web6.OpenServ

| Setting | Status | Description |
|---|---|---|
| `BaseUrl` | ✅ | OpenServ inference API endpoint. |
| `DefaultModel` | ✅ | `gpt-5.4` — current default via OpenServ aggregation. |
| `AvailableModels` | ✅ | Full list of models available through OpenServ (GPT, Claude, Gemini, Grok, Qwen, DeepSeek etc.). |

### Web6.FAHRN

| Setting | Current Value | Status | Description |
|---|---|---|
| `EMAAlpha` | `0.2` | 🔧 | Exponential moving average decay for performance scoring. Lower = slower to adapt. |
| `DefaultDispatchMode` | `Serial` | 🔧 | `Serial` = one sub-problem at a time. `Parallel` = concurrent. Serial when FAHRN is enabled. |
| `AutoSeedOpenServAgentsOnStartup` | `true` | 🔧 | Pre-register OASIS agents into OpenServ on boot. |
| `MaxDecomposedSubProblems` | `3` | 🔧 | Max number of sub-problems FAHRN decomposes a request into. |

### Web6.HolonicBraid

| Setting | Status | Description |
|---|---|---|
| `AutoPersistWinningPlan` | 🔧 | Saves the winning consensus response to HolonManager for future retrieval. |

### Web6.HolonicMemory

| Setting | Status | Description |
|---|---|---|
| `DefaultRetentionPolicy` | 🔧 | How long AI responses are kept in holonic memory. `Default` = system decides. |
| `RecordDispatchOutcomes` | 🔧 | Log which provider won each routing decision (feeds into FAHRN learning). |

### Web6.ApiKeys

| Provider | Status | Notes |
|---|---|---|
| `OpenAI` | ✅ Live key present | Currently the only active provider key. |
| `OpenServ` | ✅ Live key present | OpenServ aggregator key. |
| `LeelaAI` | ✅ Live key present | LeelaAI provider key. |
| `Anthropic` | ⚠️ Empty | Needed for direct Claude calls (bypassing OpenServ). |
| `Gemini` | ⚠️ Empty | Direct Gemini access. |
| `Groq` | ⚠️ Empty | |
| `Mistral` | ⚠️ Empty | |
| `Cohere` | ⚠️ Empty | |
| `XAI` | ⚠️ Empty | Grok direct access. |
| `DeepSeek` | ⚠️ Empty | |
| `HuggingFace` | ⚠️ Empty | |
| `AzureOpenAI` | ⚠️ Empty | |
| `StabilityAI` | ⚠️ Empty | Image generation. |

> **Security note:** API keys in `OASIS_DNA.json` are gitignored for the live and dev files. However, the OpenAI key is visible in this file on disk. Consider moving all WEB6 API keys to Railway env vars and loading them at runtime.

### Web6.LeelaAI

| Setting | Status | Description |
|---|---|---|
| `BaseUrl` | ✅ | Lambda function URL for LeelaAI inference. |

---

## Payments

Plans are Free, Bronze, Silver, Gold and Enterprise. `SubscriptionConfig` (above) covers the Stripe integration; this section covers how plan quotas and karma apply to WEB4 and WEB6 calls.

### Quotas and karma

WEB6 does not own quotas. Every WEB6 call is admitted by WEB4, which applies the plan limits above (`SubscriptionUsagePolicyProvider.cs`). None of these values are DNA settings.

Karma multiplies the daily call limit:

| Karma | Multiplier |
|---|---|
| 0 – 499 | 1× |
| 500 – 999 | 1.1× |
| 1,000 – 4,999 | 1.25× |
| 5,000 – 19,999 | 1.5× |
| 20,000 – 99,999 | 2× |
| 100,000+ | 3× |

A request over a limit returns HTTP 429 with `MONTHLY_REQUEST_LIMIT_EXCEEDED`, `DAILY_CALL_LIMIT_EXCEEDED`, `DAILY_TOKEN_LIMIT_EXCEEDED` or `MONTHLY_BUDGET_EXCEEDED`. Full details: [WEB6 Quotas and Tiers](API%20Documentation/WEB6/WEB6_Quotas_and_Tiers.md).

### Stripe Env Vars Required for WEB6 Checkout

These must be set in Railway (or local `.env`) — never commit real values:

```
STRIPE_SECRET_KEY=sk_live_...
STRIPE_PUBLISHABLE_KEY=pk_live_...
STRIPE_WEBHOOK_SECRET=whsec_...
STRIPE_PRICE_BRONZE=price_...
STRIPE_PRICE_SILVER=price_...
STRIPE_PRICE_GOLD=price_...
STRIPE_PRICE_ENTERPRISE=price_...
```

Checkout creates a Stripe Checkout session; Stripe's `checkout.session.completed` webhook (verified with `STRIPE_WEBHOOK_SECRET`) activates the subscription on the avatar.

---

## Summary: Things That Need Attention

| Priority | Issue |
|---|---|
| 🔴 High | **Stripe keys not set** — subscription checkout returns 500 until Railway env vars are populated |
| 🔴 High | **MongoDB connection string contains credentials** — move to env var (`MONGODB_CONNECTION_STRING`) |
| 🔴 High | **AI API keys in DNA file on disk** — consider Railway env vars for OpenAI/OpenServ/LeelaAI keys |
| 🟡 Medium | `IsProduction: false` in the file currently loaded on live — verify Railway is loading the right DNA file or overriding this |
| 🟡 Medium | `OASISAPIURL` and `OASISWebSiteURL` still point to `dev.` URLs in the ONODE DNA file — must be live URLs in production |
| 🟡 Medium | `RemoveOldRefreshTokensAfterXDays: 0` — refresh tokens never purged, will accumulate in DB |
| 🟡 Medium | `DataPermissions` framework is wired but all permission lists are empty — no field/holon restrictions enforced |
| 🟡 Medium | Solana keys differ between LIVE and DEV backups — verify which is the canonical live keypair |
| 🟠 Low | `HyperDriveMode: Legacy` — the full intelligent HyperDrive is built but not activated |
| 🟠 Low | `EnableFAHRN: false` and `EnableHolonicBraid: false` — powerful features ready but off |
| 🟠 Low | `SettingsLookupHolonId` is all zeros — DNA-from-network feature not yet wired |
| 🟠 Low | Ethereum/Arbitrum/Rootstock/Polygon all use shared test private keys — need separate mainnet keys before going live on those chains |
### `OASIS.OfflineSessionGrants`

Controls signed, device-bound authorization for Edge Runtime offline sessions. `Enabled` activates issuance;
`AllowedScopes` is an explicit allow-list; `MaximumLifetimeMinutes` caps every request;
`SigningPrivateKeyEnvironmentVariable` names the environment variable containing a base64 PKCS#8 ECDSA P-256
private key; and `SigningPublicKey` is the matching base64 SubjectPublicKeyInfo pinned into Edge client releases.
The private key is never stored in DNA. When enabled, ONODE startup fails if either key is malformed, the public and
private keys do not match, the lifetime is invalid, or the scope allow-list is empty.
Include `hyperdrive.sync` only for clients that must automatically synchronize after an offline restart. The scope is
accepted solely by the HyperDrive exchange endpoint and remains bound to the signed avatar/device pair; it does not
authorize any general REST API.

### `OASIS.MessagingPush`

Web Push for `api/messaging`, so an installed OChat (PWA or desktop) is prompted while it is closed. Message text is
never in the push: the payload only says a message arrived and for which conversation.

| Key | Meaning |
|---|---|
| `Enabled` | `false` by default. When off, registering subscriptions and sending are refused. |
| `VapidSubject` | VAPID contact for the push services: a `mailto:` or https URL. Required when enabled. |
| `VapidPublicKey` | VAPID public key (base64url, 65-byte uncompressed P-256 point). Served by `GET api/messaging/push-subscriptions/vapid-public-key`. |
| `VapidPrivateKey` | VAPID private key (base64url, 32 bytes). Set it only in the live DNA (Railway `OASIS_DNA_JSON`); keep it empty in every file in Git. |
| `MaximumSubscriptionsPerAvatar` | Most browsers or devices per avatar (default 20). |
| `TimeToLiveSeconds` | How long a push service holds an undelivered push (default 86400). |
| `AllowedEndpointHostSuffixes` | Push services the server may call. A subscription endpoint must be https and its host must equal, or be under, one of these names (defaults: Chrome/Edge via `fcm.googleapis.com`, Firefox `push.services.mozilla.com`, Safari `push.apple.com`, Windows `notify.windows.com`). This stops a registered endpoint being used to make the server call internal addresses. |

Create a key pair once with `npx web-push generate-vapid-keys` and put the three values in the live DNA. Rotating the
keys invalidates every existing subscription (browsers re-subscribe on their next sign-in).

## Full key index

<!-- dna-key-index:begin (generated by Scripts/check_dna_key_sync.py --write-doc; do not edit by hand) -->

1153 keys. Type `section` is an object holding the keys below it. Descriptions come from the comment above each property in the typed DNA classes: 364/1011 settings documented.

| Key | Type | Default | Description |
|---|---|---|---|
| `OASIS` | section |  |  |
| `OASIS.VersionPurge` | section |  | Opt-in purge of earlier saved versions of deleted holons (master switch, default off). See . |
| `OASIS.VersionPurge.Enabled` | bool | `false` | Master switch. Default false: no scheduled purge, no purge operation, no overhead. |
| `OASIS.VersionPurge.ApplyToAll` | bool | `false` | When true (and Enabled), deleted holons are purged unless their owner or app chose off. Default false: only avatars and apps that opted in. |
| `OASIS.VersionPurge.PurgeAfterDays` | number | `30` | Days after the deletion before earlier versions are purged. 0 = as soon as the worker next runs. Default 30. Fixed per holon when it is deleted. |
| `OASIS.VersionPurge.BatchSize` | number | `25` | Most holons one worker cycle will purge. Default 25. Each cycle makes one query for due entries. |
| `OASIS.VersionPurge.CycleSeconds` | number | `300` | Seconds between worker cycles (also the refresh interval of the in-memory avatar and app switches). Default 300. |
| `OASIS.VersionPurge.BackupRetentionDays` | number | `0` | Days the database host keeps backups, quoted in purge results because OASIS cannot purge backups. 0 (default) = unknown: the result says backups are outside OASIS control. |
| `OASIS.HolonSeal` | section |  | Opt-in tamper-evident holon version history: master switch and key. Off by default; avatars and apps choose per owner/app. |
| `OASIS.HolonSeal.Enabled` | bool | `false` | Master switch. Default false: no sealing, no checks, no overhead, even if avatars or apps have switched it on. |
| `OASIS.HolonSeal.Key` | string | `""` | Secret used to make seals. Empty (the default) = sealing unavailable and verify reports "unavailable". Use a long random value (at least 32 characters) and keep it out of source control. |
| `OASIS.HolonSeal.KeyId` | string | `"k1"` | Identifier of the current Key, stored with each seal so keys can be rotated. Change it whenever Key changes and move the old key to RetiredKeys. |
| `OASIS.HolonSeal.RetiredKeys` | section |  | Earlier keys by id, kept only so old seals still verify after a rotation. Never used to make new seals. |
| `OASIS.HolonSeal.RefreshIntervalSeconds` | number | `30` | Seconds between refreshes of the in-memory avatar and app switches (changes made on another node show up within this time). Default 30. |
| `OASIS.UsageVisibility` | section |  | Owner usage views, usage warnings (with email) and app pay-as-you-go. Node defaults; people and apps can override. |
| `OASIS.UsageVisibility.OwnerViewEnabled` | bool | `true` | Lets avatars linked as owners of an app account open usage for ONLY that app. Admin owner assignment works regardless. |
| `OASIS.UsageVisibility.WarningsEnabled` | bool | `true` | Lets people and app owners choose warning thresholds and see in-portal usage alerts. |
| `OASIS.UsageVisibility.EmailEnabled` | bool | `true` | Email usage warnings (once per threshold per month) through the existing OASIS.Email settings. Nothing is sent unless email is configured there, and anyone can opt out. |
| `OASIS.UsageVisibility.DefaultWarningPercents` | list | `[80, 100]` | Warning thresholds (percent of the monthly limit) used until someone chooses their own. |
| `OASIS.UsageVisibility.AppPayAsYouGoEnabled` | bool | `true` | App pay-as-you-go: lets an app owner consent to a monthly cap so the pool keeps serving requests above its allowance, billed monthly to the owner\'s Stripe account. It also needs a price for the plan in app-overage-prices.json and a verified owner payment method. |
| `OASIS.Terms` | string | `"Please be kind and respectful to everyone including anim...` |  |
| `OASIS.Logging` | section |  |  |
| `OASIS.Logging.LoggingFramework` | string | `"Default"` |  |
| `OASIS.Logging.AlsoUseDefaultLogProvider` | bool | `false` | If the LoggingFramework is set to anything other than 'Default' then you can set this flag to true to also log to the Default LogProvider below. |
| `OASIS.Logging.FileLoggingMode` | number | `0` | This passes through to the static LogConfig.FileLoggingMode property in [NextGenSoftware.Logging](https://www.nuget.org/packages/NextGenSoftware.Logging) package. It can be either `WarningsErrorsInfoAndDebug`, `WarningsErrorsAndInfo`, `WarningsAndErrors` or `ErrorsOnly`. |
| `OASIS.Logging.ConsoleLoggingMode` | number | `1` | This passes through to the static LogConfig.ConsoleLoggingMode property in [NextGenSoftware.Logging](https://www.nuget.org/packages/NextGenSoftware.Logging) package. It can be either `WarningsErrorsInfoAndDebug`, `WarningsErrorsAndInfo`, `WarningsAndErrors` or `ErrorsOnly`. |
| `OASIS.Logging.LogToConsole` | bool | `true` | Set this to true (default) if you wish HoloNET to log to the console. NOTE: This is only relevant if the built-in DefaultLogger is used. |
| `OASIS.Logging.ShowColouredLogs` | bool | `true` | Set this to true to enable coloured logs in the console. NOTE: This is only relevant if the built-in DefaultLogger is used. |
| `OASIS.Logging.DebugColour` | number | `15` | The colour to use for `Debug` log entries to the console NOTE: This is only relevant if the built-in DefaultLogger is used. |
| `OASIS.Logging.InfoColour` | number | `10` | The colour to use for `Info` log entries to the console. NOTE: This is only relevant if the built-in DefaultLogger is used. |
| `OASIS.Logging.WarningColour` | number | `14` | The colour to use for `Warning` log entries to the console. NOTE: This is only relevant if the built-in DefaultLogger is used. |
| `OASIS.Logging.ErrorColour` | number | `12` | The colour to use for `Error` log entries to the console. NOTE: This is only relevant if the built-in DefaultLogger is used. |
| `OASIS.Logging.LogToFile` | bool | `false` | Set this to true (default) if you wish HoloNET to log a log file. NOTE: This is only relevant if the built-in DefaultLogger is used. |
| `OASIS.Logging.LogPath` | string | `"C:\\Users\\USER\\AppData\\Roaming\\NextGenSoftware\\OASIS"` | The logging path (will defualt to AppData\Roaming\NextGenSoftware\OASIS\Logs). NOTE: This is only relevant if the built-in DefaultLogger is used. |
| `OASIS.Logging.LogFileName` | string | `"C:\\Users\\USER\\AppData\\Roaming\\NextGenSoftware\\OASIS"` | The log file name (default is OASIS.log). NOTE: This is only relevant if the built-in DefaultLogger is used. |
| `OASIS.Logging.MaxLogFileSize` | number | `1000000` | This is the max file size the log file can be (in bytes) before it creates a new file. The default is 1000000 bytes (1 MB). |
| `OASIS.Logging.NumberOfRetriesToLogToFile` | number | `3` | The number of attempts to attempt to log to the file if the first attempt fails. NOTE: This is only relevant if the built-in DefaultLogger is used. |
| `OASIS.Logging.RetryLoggingToFileEverySeconds` | number | `1` | The amount of time to wait in seconds between each attempt to log to the file. NOTE: This is only relevant if the built-in DefaultLogger is used. |
| `OASIS.Logging.InsertExtraNewLineAfterLogMessage` | bool | `false` | Set this to true to add additional space after the end of each log entry. NOTE: This is only relevant if the built-in DefaultLogger is used. |
| `OASIS.Logging.IndentLogMessagesBy` | number | `1` | The amount of space to indent the log message by. NOTE: This is only relevant if the built-in DefaultLogger is used. |
| `OASIS.ErrorHandling` | section |  |  |
| `OASIS.ErrorHandling.ShowStackTrace` | bool | `false` |  |
| `OASIS.ErrorHandling.ThrowExceptionsOnErrors` | bool | `false` |  |
| `OASIS.ErrorHandling.ThrowExceptionsOnWarnings` | bool | `false` |  |
| `OASIS.ErrorHandling.LogAllErrors` | bool | `true` |  |
| `OASIS.ErrorHandling.LogAllWarnings` | bool | `true` |  |
| `OASIS.ErrorHandling.ErrorHandlingBehaviour` | number | `1` | An enum that specifies what to do when an error occurs. The options are: `AlwaysThrowExceptionOnError`, `OnlyThrowExceptionIfNoErrorHandlerSubscribedToOnErrorEvent` & `NeverThrowExceptions`). The default is `OnlyThrowExceptionIfNoErrorHandlerSubscribedToOnErrorEvent` meaning it will only throw an error if the `OnError` event has not been subscribed to. This delegates error handling to the caller. If no event has been subscribed then OASIS will throw an error. `AlwaysThrowExceptionOnError` will always throw an error even if the `OnError` event has been subscribed to. The `NeverThrowException` enum option will never throw an error even if the `OnError` event has not been subscribed to. Regardless of what enum is selected, the error will always be logged using whatever ILogProvider's have been injected into the constructor or set on the static Logging.LogProviders property. |
| `OASIS.ErrorHandling.WarningHandlingBehaviour` | number | `1` | An enum that specifies what to do when an warning occurs. The options are: `AlwaysThrowExceptionOnWarning`, `OnlyThrowExceptionIfNoWarningHandlerSubscribedToOnWarningEvent` & `NeverThrowExceptions`). The default is `OnlyThrowExceptionIfNoWarningHandlerSubscribedToOnWarningEvent` meaning it will only throw an error if the `OnWarning` event has not been subscribed to. This delegates error handling to the caller. If no event has been subscribed then OASIS will throw an error. `AlwaysThrowExceptionOnWarning` will always throw an error even if the `OnWarning` event has been subscribed to. The `NeverThrowException` enum option will never throw an error even if the `OnWarning` event has not been subscribed to. Regardless of what enum is selected, the error will always be logged using whatever ILogProvider`s have been injected into the constructor or set on the static Logging.LogProviders property. |
| `OASIS.Security` | section |  |  |
| `OASIS.Security.HideVerificationToken` | bool | `true` |  |
| `OASIS.Security.StrictAvatarAvailabilityCheck` | bool | `false` | When true, a username or email counts as free only when the current provider and every provider named in AutoFailOverProvidersForCheckIf...AlreadyInUse answered "not found"; any other answer refuses the sign-up or change with "please try again". When false (default), only the current provider is asked and a failed lookup counts as free. Turn it on only once each of those providers reports a missing avatar as not found. |
| `OASIS.Security.HideRefreshTokens` | bool | `true` |  |
| `OASIS.Security.SecretKey` | string | `""` |  |
| `OASIS.Security.RemoveOldRefreshTokensAfterXDays` | number | `0` |  |
| `OASIS.Security.JwtTokenExpirationMinutes` | number | `15` | JWT (access token) expiration in minutes. Industry standard 5–60; default 15. Used when issuing tokens on authenticate/refresh. |
| `OASIS.Security.RefreshTokenExpirationDays` | number | `7` | Refresh token expiration in days. Industry standard 1–30; default 7. Used when issuing refresh tokens and setting auth cookie expiry. |
| `OASIS.Security.DIDEnabled` | bool | `false` | When true each avatar is assigned a W3C DID (did:oasis:&lt;avatarId&gt;) and the DID is included in issued JWT tokens. |
| `OASIS.Security.DIDChallengeStore` | section |  | DID challenge nonce store configuration. |
| `OASIS.Security.DIDChallengeStore.Provider` | string | `"InMemory"` | Which backing store to use for DID challenge nonces. "InMemory" (default) — single-node, zero dependencies. "Redis" — multi-node; requires . |
| `OASIS.Security.DIDChallengeStore.RedisConnectionString` | string | `""` | StackExchange.Redis connection string, e.g. "localhost:6379" or "redis.myhost.com:6379,password=secret". |
| `OASIS.Security.DIDChallengeStore.RedisKeyPrefix` | string | `"oasis:did:challenge:"` | Redis key prefix to namespace OASIS nonces. Defaults to "oasis:did:challenge:". |
| `OASIS.Security.DIDChallengeStore.NonceTtlSeconds` | number | `300` | Nonce TTL in seconds. Defaults to 300 (5 minutes). |
| `OASIS.Security.AvatarPassword` | section |  |  |
| `OASIS.Security.AvatarPassword.BCryptEncryptionEnabled` | bool | `true` |  |
| `OASIS.Security.AvatarPassword.Rijndael256EncryptionEnabled` | bool | `false` |  |
| `OASIS.Security.AvatarPassword.Rijndael256Key` | string | `""` |  |
| `OASIS.Security.AvatarPassword.QuantumEncryptionEnabled` | bool | `false` | Enables AES-256-GCM post-quantum symmetric encryption as the outermost password layer. |
| `OASIS.Security.AvatarPassword.QuantumEncryptionKey` | string | `""` | Passphrase used to derive the AES-256-GCM key for the quantum encryption layer. Generate a long random string. |
| `OASIS.Security.AvatarPassword.AdditionalQueryableKeys` | list | `[]` | Extra MetaData keys that must remain in plain text so they can be used in LoadHolonsByMetaData queries. Add any [CustomOASISProperty] key names or application-level MetaData keys your app queries on. The built-in system keys (CreatedByAvatarId, Active, HolonType, _versionStamp, data) are always exempt and do not need to be listed here. |
| `OASIS.Security.OASISProviderPrivateKeys` | section |  |  |
| `OASIS.Security.OASISProviderPrivateKeys.BCryptEncryptionEnabled` | bool | `true` |  |
| `OASIS.Security.OASISProviderPrivateKeys.Rijndael256EncryptionEnabled` | bool | `false` |  |
| `OASIS.Security.OASISProviderPrivateKeys.Rijndael256Key` | string | `""` |  |
| `OASIS.Security.OASISProviderPrivateKeys.QuantumEncryptionEnabled` | bool | `false` | Enables AES-256-GCM post-quantum symmetric encryption as the outermost password layer. |
| `OASIS.Security.OASISProviderPrivateKeys.QuantumEncryptionKey` | string | `""` | Passphrase used to derive the AES-256-GCM key for the quantum encryption layer. Generate a long random string. |
| `OASIS.Security.OASISProviderPrivateKeys.AdditionalQueryableKeys` | list | `[]` | Extra MetaData keys that must remain in plain text so they can be used in LoadHolonsByMetaData queries. Add any [CustomOASISProperty] key names or application-level MetaData keys your app queries on. The built-in system keys (CreatedByAvatarId, Active, HolonType, _versionStamp, data) are always exempt and do not need to be listed here. |
| `OASIS.Security.HolonDataEncryption` | section |  | Encryption settings applied to holon MetaData at rest. All layers are reversible (no BCrypt). Overridable per SaveHolon call via Holon.DataEncryptionOverride. |
| `OASIS.Security.HolonDataEncryption.BCryptEncryptionEnabled` | bool | `false` |  |
| `OASIS.Security.HolonDataEncryption.Rijndael256EncryptionEnabled` | bool | `false` |  |
| `OASIS.Security.HolonDataEncryption.Rijndael256Key` | string | `""` |  |
| `OASIS.Security.HolonDataEncryption.QuantumEncryptionEnabled` | bool | `false` | Enables AES-256-GCM post-quantum symmetric encryption as the outermost password layer. |
| `OASIS.Security.HolonDataEncryption.QuantumEncryptionKey` | string | `""` | Passphrase used to derive the AES-256-GCM key for the quantum encryption layer. Generate a long random string. |
| `OASIS.Security.HolonDataEncryption.AdditionalQueryableKeys` | list | `[]` | Extra MetaData keys that must remain in plain text so they can be used in LoadHolonsByMetaData queries. Add any [CustomOASISProperty] key names or application-level MetaData keys your app queries on. The built-in system keys (CreatedByAvatarId, Active, HolonType, _versionStamp, data) are always exempt and do not need to be listed here. |
| `OASIS.Security.Oidc` | section |  | OIDC / OAuth 2.0 provider settings for HerzID white-label SSO. |
| `OASIS.Security.Oidc.Enabled` | bool | `false` | When true the /.well-known/openid-configuration, /oauth/jwks, /oauth/userinfo, /oauth/authorize and /oauth/token endpoints are active. |
| `OASIS.Security.Oidc.Issuer` | string | `""` | Base URL of this OASIS instance as published to OIDC clients (e.g. "https://oasisomniverse.one"). Auto-detected from request host when empty. |
| `OASIS.Security.Oidc.ProviderName` | string | `"OASIS"` | Display name returned in the OIDC discovery document. |
| `OASIS.Security.Oidc.AccessTokenLifetimeSeconds` | number | `0` | Access token lifetime in seconds for OAuth authorisation-code grants (defaults to JwtTokenExpirationMinutes × 60). |
| `OASIS.Security.HerzId` | section |  | HerzID registration, vouching, QEA seal and voice biometric settings. |
| `OASIS.Security.HerzId.Enabled` | bool | `false` | When true, HerzID registration, vouching and QEA seal endpoints are active. |
| `OASIS.Security.HerzId.QeaPrivateSeed` | string | (secret: set per environment) | Server-side private seed used to compute the QEA seal (14th HerzID character) via HMAC-SHA256. Keep this secret — it is the Wiccian root authority equivalent on the OASIS side. Set via OASIS_HERZID_QEA_SEED environment variable in production. |
| `OASIS.Security.HerzId.WiccianRegistryUrl` | string | `""` | Optional URL of the Wiccian QEA Registry REST API (e.g. "https://registry.wiccian.io"). When set, OASIS calls the registry to issue/verify QEA certificates in addition to local computation. Leave empty to use local HMAC computation only (sufficient for Phase 1). |
| `OASIS.Security.HerzId.WiccianApiKey` | string | `""` | API key for the Wiccian QEA Registry. Set via OASIS_WICCIAN_API_KEY environment variable. |
| `OASIS.Security.HerzId.AzureSpeakerRecognitionEndpoint` | string | `""` | Optional URL of the Azure Cognitive Services Speech endpoint for voice biometric enrollment/verification. Format: "https://&lt;region&gt;.api.cognitive.microsoft.com". Leave empty to skip voice biometric integration. |
| `OASIS.Security.HerzId.AzureSpeakerRecognitionKey` | string | `""` | Azure Cognitive Services subscription key. Set via OASIS_AZURE_SPEECH_KEY environment variable. |
| `OASIS.Security.HerzId.NewMemberVouches` | number | `12` | Vouches gifted to every new HerzID member on assignment (default 12, per the 369 Principle). |
| `OASIS.Security.HerzId.SequentialDigits` | number | `10` | Number of sequential ID digits (default 10, giving capacity for 9,999,999,999 members). |
| `OASIS.Security.HerzId.QeaSealDisplayGlyph` | string | `"\u2726"` | QEA seal symbols shown in the HerzID display string. The stored character is always alphanumeric; this maps it to the display glyph. |
| `OASIS.Security.Biometric` | section |  | General biometric authentication settings for all OASIS Avatars (independent of HerzID). |
| `OASIS.Security.Biometric.Enabled` | bool | `false` | Master switch — when false all biometric endpoints return 404 and biometric checks are skipped. |
| `OASIS.Security.Biometric.VoiceEnabled` | bool | `false` | Enable voice biometric enrollment and verification via Azure Speaker Recognition. |
| `OASIS.Security.Biometric.RequireForLogin` | bool | `false` | When true, biometric verification is required in addition to password on login. |
| `OASIS.Security.Biometric.RequireForSensitiveOps` | bool | `false` | When true, sensitive operations (e.g. wallet transfers, clearance changes) require biometric confirmation. |
| `OASIS.Security.Biometric.AzureSpeakerRecognitionEndpoint` | string | `""` | Azure Cognitive Services Speech endpoint. Format: "https://&lt;region&gt;.api.cognitive.microsoft.com" Set via OASIS_AZURE_SPEECH_ENDPOINT environment variable in production. |
| `OASIS.Security.Biometric.AzureSpeakerRecognitionKey` | string | `""` | Azure Cognitive Services subscription key. Set via OASIS_AZURE_SPEECH_KEY environment variable. |
| `OASIS.Security.Biometric.VoiceVerificationMinScore` | number | `0.5` | Minimum Azure Speaker Recognition score (0.0–1.0) to accept a voice verification (default 0.5). |
| `OASIS.Security.RequireApiKey` | bool | `false` | When true, all non-exempt requests must include the X-OASIS-API-Key header. Toggle on when you want to lock down the API to known clients only. Defaults to false so existing deployments are unaffected. |
| `OASIS.Security.ApiKey` | string | `""` | The expected value of the X-OASIS-API-Key header when RequireApiKey is true. OASIS_API_KEY environment variable takes priority over this at runtime (use for Railway secrets). Leave empty to disable the key check even when RequireApiKey is true. |
| `OASIS.Security.RateLimiting` | section |  | Per-IP rate limiting. Configurable per deployment; defaults provide sensible protection out of the box. |
| `OASIS.Security.RateLimiting.Enabled` | bool | `true` | When false, rate limiting is completely disabled regardless of other settings. |
| `OASIS.Security.RateLimiting.RequestsPerWindow` | number | `100` | Maximum requests allowed per IP within the sliding window. |
| `OASIS.Security.RateLimiting.WindowSeconds` | number | `60` | Sliding window size in seconds. |
| `OASIS.Security.RateLimiting.WindowSegments` | number | `6` | Number of segments the window is divided into (higher = smoother limiting). |
| `OASIS.Security.RateLimiting.QueueLimit` | number | `0` | Requests that exceed the limit are queued up to this depth; 0 = reject immediately with 429. |
| `OASIS.Security.Mfa` | section |  | Optional second sign-in step (authenticator app). Off by default. |
| `OASIS.Security.Mfa.Enabled` | bool | `false` | Master switch. Default false: no MFA endpoints work, no sign-in path asks for a second step. |
| `OASIS.Security.Mfa.Issuer` | string | `"OASIS"` | Name shown in the authenticator app. |
| `OASIS.Security.Mfa.AvatarTypesThatCannotDisable` | list | `[]` | Avatar types that cannot turn MFA off themselves once enrolled (e.g. ["Wizard"]); an administrator reset is needed. Empty = anyone can disable their own. |
| `OASIS.Security.Mfa.Apps` | list | `[]` | App ids (X-OASIS-App-Id) whose sign-ins require MFA for every avatar that has enrolled. Empty = all apps. |
| `OASIS.Security.Mfa.CodeDigits` | number | `6` |  |
| `OASIS.Security.Mfa.TimeStepSeconds` | number | `30` |  |
| `OASIS.Security.Mfa.AllowedDriftSteps` | number | `1` | Accepted clock drift in time-steps either side of now. |
| `OASIS.Security.Mfa.ChallengeTtlSeconds` | number | `300` | Seconds a second-step challenge stays valid after the password check. |
| `OASIS.Security.Mfa.MaxChallengeAttempts` | number | `5` | Wrong codes allowed on one challenge before it is destroyed. |
| `OASIS.Security.Mfa.MaxFailedCodes` | number | `5` | Consecutive wrong codes for one avatar before a cool-down starts. |
| `OASIS.Security.Mfa.CooldownSeconds` | number | `60` | First cool-down in seconds; doubles for each further failure up to MaxCooldownSeconds. |
| `OASIS.Security.Mfa.MaxCooldownSeconds` | number | `3600` |  |
| `OASIS.Security.Mfa.RecoveryCodeCount` | number | `10` |  |
| `OASIS.Security.Mfa.EventRetentionDays` | number | `730` | Days audit events (enrol, confirm, disable, recovery use, failures, resets) are kept. 0 = forever. |
| `OASIS.Email` | section |  |  |
| `OASIS.Email.EmailFrom` | string | `""` |  |
| `OASIS.Email.SmtpHost` | string | `""` |  |
| `OASIS.Email.SmtpPort` | number | `25` |  |
| `OASIS.Email.SmtpUser` | string | `""` |  |
| `OASIS.Email.SmtpPass` | string | `""` |  |
| `OASIS.Email.DisableAllEmails` | bool | `true` |  |
| `OASIS.Email.SendVerificationEmail` | bool | `true` |  |
| `OASIS.Email.OASISWebSiteURL` | string | `"https://oportal.oasisomniverse.one"` |  |
| `OASIS.Email.PasswordResetReturnHosts` | list | `["oportal.oasisomniverse.one", "dev.oportal.oasisomnivers...` | Hosts a password-reset link may point at, besides the host of OASISWebSiteURL: the OASIS portals and approved partner apps that keep their own reset page (for example PIPER). A caller-supplied return address must also be https on the default port with no query; anything else gets no reset token. |
| `OASIS.Email.ResendKey` | string | `""` |  |
| `OASIS.ONODE` | section |  | The host this node runs on. Decides which providers it can use. |
| `OASIS.ONODE.HostProfile` | section |  |  |
| `OASIS.ONODE.HostProfile.Name` | string | `""` | Label only, for example Railway, Holo or RaspberryPi. |
| `OASIS.ONODE.HostProfile.CanRunSidecars` | bool | `true` | Whether the host can run local helper processes. |
| `OASIS.ONODE.HostProfile.AllowedSidecars` | list | `[]` | Providers whose helper process may run here. Empty allows all. |
| `OASIS.ONODE.HostProfile.MaxMemoryMB` | number | `0` | Memory the node should stay within, in MB. 0 means no stated limit. Informational. |
| `OASIS.ONODE.HostProfile.Architecture` | string | `"x64"` | x64 or arm64. Informational. |
| `OASIS.ONODE.HostProfile.IdleSleep` | section |  | Lets the host go quiet when nobody is using it, so a platform such as Railway can put it to sleep. |
| `OASIS.ONODE.HostProfile.IdleSleep.Enabled` | bool | `false` | Off by default. When on, background workers pause and database connections close after IdleMinutes without a request; the next request wakes them. Leave off where billing expiry, schedules or replication must run on time. |
| `OASIS.ONODE.HostProfile.IdleSleep.IdleMinutes` | number | `5` | Minutes without a request before going quiet. Values below 1 are treated as 1. |
| `OASIS.StorageProviders` | section |  |  |
| `OASIS.StorageProviders.LogSwitchingProviders` | bool | `true` | public bool LogSwitchingProvidersToConsole { get; set; } = true; public bool LogSwitchingProvidersToFile { get; set; } = true; |
| `OASIS.StorageProviders.ProviderMethodCallTimeOutSeconds` | number | `99` |  |
| `OASIS.StorageProviders.AvatarLoginTimeoutSeconds` | number | `10` | Seconds a sign-in may wait for the login scope and for its avatar lookup before it fails fast, so one slow provider cannot hang or queue every login. |
| `OASIS.StorageProviders.ActivateProviderTimeOutSeconds` | number | `10` |  |
| `OASIS.StorageProviders.DectivateProviderTimeOutSeconds` | number | `10` |  |
| `OASIS.StorageProviders.AutoReplicationEnabled` | bool | `false` |  |
| `OASIS.StorageProviders.AutoFailOverEnabled` | bool | `true` |  |
| `OASIS.StorageProviders.AutoLoadBalanceEnabled` | bool | `false` | public bool AutoFailOverEnabledForAvatarLogin { get; set; } public bool AutoFailOverEnabledForCheckIfEmailAlreadyInUse { get; set; } public bool AutoFailOverEnabledForCheckIfUsernameAlreadyInUse { get; set; } |
| `OASIS.StorageProviders.AutoLoadBalanceReadPollIntervalMins` | number | `10` |  |
| `OASIS.StorageProviders.AutoLoadBalanceWritePollIntervalMins` | number | `10` |  |
| `OASIS.StorageProviders.AutoReplicationProviders` | string | `"MongoDBOASIS, ArbitrumOASIS, PolygonOASIS, RootstockOASI...` |  |
| `OASIS.StorageProviders.AutoLoadBalanceProviders` | string | `"MongoDBOASIS, ArbitrumOASIS, PolygonOASIS, RootstockOASI...` |  |
| `OASIS.StorageProviders.AutoFailOverProviders` | string | `"MongoDBOASIS, ArbitrumOASIS, LocalFileOASIS, SQLLiteDBOA...` |  |
| `OASIS.StorageProviders.AutoFailOverProvidersForAvatarLogin` | string | `"MongoDBOASIS"` |  |
| `OASIS.StorageProviders.AutoFailOverProvidersForCheckIfEmailAlreadyInUse` | string | `"MongoDBOASIS"` |  |
| `OASIS.StorageProviders.AutoFailOverProvidersForCheckIfUsernameAlreadyInUse` | string | `"MongoDBOASIS"` |  |
| `OASIS.StorageProviders.AutoFailOverProvidersForCheckIfOASISSystemAccountExists` | string | `"MongoDBOASIS"` |  |
| `OASIS.StorageProviders.AutoFailOverLocalProvidersEnabled` | bool | `true` | When true, is used by native/offline-first hosts to walk local-capable storage providers (e.g. SQLite, MongoDB, LocalFile, HoloOASIS) without treating remote APIs as the next hop. |
| `OASIS.StorageProviders.AutoFailOverLocalProviders` | string | `"SQLLiteDBOASIS, MongoDBOASIS, LocalFileOASIS, HoloOASIS"` | Comma-separated names tried in order when switching to offline-first / local storage failover (HyperDrive native path). |
| `OASIS.StorageProviders.OASISProviderBootType` | string | `"Warm"` |  |
| `OASIS.StorageProviders.AzureCosmosDBOASIS` | section |  |  |
| `OASIS.StorageProviders.AzureCosmosDBOASIS.ConnectionMode` | string | `"External"` | How this node reaches the provider. External (default) uses the settings as they are. |
| `OASIS.StorageProviders.AzureCosmosDBOASIS.LocalAddress` | string | `""` | Address used when ConnectionMode is Local. |
| `OASIS.StorageProviders.AzureCosmosDBOASIS.ServiceEndpoint` | string | `""` |  |
| `OASIS.StorageProviders.AzureCosmosDBOASIS.AuthKey` | string | `""` |  |
| `OASIS.StorageProviders.AzureCosmosDBOASIS.DBName` | string | `""` |  |
| `OASIS.StorageProviders.AzureCosmosDBOASIS.CollectionNames` | string | `"avatars, avatarDetails, holons"` |  |
| `OASIS.StorageProviders.AzureCosmosDBOASIS.IsVersionControlEnabled` | bool | `false` | Retain record versions in the same Cosmos item. Existing archives remain retained when disabled. |
| `OASIS.StorageProviders.AzureCosmosDBOASIS.NativeImportDatabaseName` | string | `""` | Database other applications own, which native data import may read (Cosmos only). |
| `OASIS.StorageProviders.AzureCosmosDBOASIS.NativeImportContainers` | string | `""` | Comma-separated containers in native import may read (Cosmos only). |
| `OASIS.StorageProviders.HoloOASIS` | section |  |  |
| `OASIS.StorageProviders.HoloOASIS.ConnectionMode` | string | `"External"` | How this node reaches the provider. External (default) uses the settings as they are. |
| `OASIS.StorageProviders.HoloOASIS.LocalAddress` | string | `""` | Address used when ConnectionMode is Local. |
| `OASIS.StorageProviders.HoloOASIS.UseLocalNode` | bool | `true` | public HolochainVersion HolochainVersion { get; set; } public string HolochainVersion { get; set; } |
| `OASIS.StorageProviders.HoloOASIS.UseHoloNetwork` | bool | `true` |  |
| `OASIS.StorageProviders.HoloOASIS.HoloNetworkURI` | string | `"https://holo.host/"` |  |
| `OASIS.StorageProviders.HoloOASIS.LocalNodeURI` | string | `"ws://localhost:8888"` |  |
| `OASIS.StorageProviders.HoloOASIS.HoloNETORMUseReflection` | bool | `false` |  |
| `OASIS.StorageProviders.HoloOASIS.STARBasePath` | string | `""` |  |
| `OASIS.StorageProviders.HoloOASIS.RustDNARSMTemplateFolder` | string | `"DNATemplates/RustDNATemplates/RSM"` |  |
| `OASIS.StorageProviders.HoloOASIS.RustTemplateLib` | string | `"core/lib.rs"` |  |
| `OASIS.StorageProviders.HoloOASIS.RustTemplateHolon` | string | `"core/holon.rs"` |  |
| `OASIS.StorageProviders.HoloOASIS.RustTemplateValidation` | string | `"core/validation.rs"` |  |
| `OASIS.StorageProviders.HoloOASIS.RustTemplateCreate` | string | `"crud/create.rs"` |  |
| `OASIS.StorageProviders.HoloOASIS.RustTemplateRead` | string | `"crud/read.rs"` |  |
| `OASIS.StorageProviders.HoloOASIS.RustTemplateUpdate` | string | `"crud/update.rs"` |  |
| `OASIS.StorageProviders.HoloOASIS.RustTemplateDelete` | string | `"crud/delete.rs"` |  |
| `OASIS.StorageProviders.HoloOASIS.RustTemplateList` | string | `"crud/list.rs"` |  |
| `OASIS.StorageProviders.HoloOASIS.RustTemplateInt` | string | `"types/int.rs"` |  |
| `OASIS.StorageProviders.HoloOASIS.RustTemplateString` | string | `"types/string.rs"` |  |
| `OASIS.StorageProviders.HoloOASIS.RustTemplateBool` | string | `"types/bool.rs"` |  |
| `OASIS.StorageProviders.HoloOASIS.RustDNAHolochain07TemplateFolder` | string | `"DNATemplates/RustDNATemplates/Holochain07"` | Holochain 0.7.0 / 0.7.1 hApp templates (what STAR generates hApps from now; the RSM templates above are for the old hdk 0.0.50). |
| `OASIS.StorageProviders.HoloOASIS.HolochainVersion` | string | `"0.7.1"` |  |
| `OASIS.StorageProviders.HoloOASIS.BaseSTARPath` | string | `""` | Legacy name of STARBasePath, still present in the deployed Railway DNA. Not read by code; set STARBasePath instead. |
| `OASIS.StorageProviders.MongoDBOASIS` | section |  |  |
| `OASIS.StorageProviders.MongoDBOASIS.ConnectionMode` | string | `"External"` | How this node reaches the provider. External (default) uses the settings as they are. |
| `OASIS.StorageProviders.MongoDBOASIS.LocalAddress` | string | `""` | Address used when ConnectionMode is Local. |
| `OASIS.StorageProviders.MongoDBOASIS.DBName` | string | `"OASISAPI_DEV"` |  |
| `OASIS.StorageProviders.MongoDBOASIS.ConnectionString` | string | (secret: set per environment) |  |
| `OASIS.StorageProviders.MongoDBOASIS.NativeImportDBName` | string | `""` | Database on the same deployment holding other applications' data for native import; must differ from DBName. |
| `OASIS.StorageProviders.EOSIOOASIS` | section |  |  |
| `OASIS.StorageProviders.EOSIOOASIS.ConnectionMode` | string | `"External"` | How this node reaches the provider. External (default) uses the settings as they are. |
| `OASIS.StorageProviders.EOSIOOASIS.LocalAddress` | string | `""` | Address used when ConnectionMode is Local. |
| `OASIS.StorageProviders.EOSIOOASIS.AccountName` | string | `"oasis"` |  |
| `OASIS.StorageProviders.EOSIOOASIS.AccountPrivateKey` | string | `""` |  |
| `OASIS.StorageProviders.EOSIOOASIS.ChainId` | string | `""` |  |
| `OASIS.StorageProviders.EOSIOOASIS.ConnectionString` | string | (secret: set per environment) |  |
| `OASIS.StorageProviders.SEEDSOASIS` | section |  |  |
| `OASIS.StorageProviders.SEEDSOASIS.ConnectionMode` | string | `"External"` | How this node reaches the provider. External (default) uses the settings as they are. |
| `OASIS.StorageProviders.SEEDSOASIS.LocalAddress` | string | `""` | Address used when ConnectionMode is Local. |
| `OASIS.StorageProviders.SEEDSOASIS.ConnectionString` | string | (secret: set per environment) |  |
| `OASIS.StorageProviders.ThreeFoldOASIS` | section |  |  |
| `OASIS.StorageProviders.ThreeFoldOASIS.ConnectionMode` | string | `"External"` | How this node reaches the provider. External (default) uses the settings as they are. |
| `OASIS.StorageProviders.ThreeFoldOASIS.LocalAddress` | string | `""` | Address used when ConnectionMode is Local. |
| `OASIS.StorageProviders.ThreeFoldOASIS.ConnectionString` | string | `""` |  |
| `OASIS.StorageProviders.EthereumOASIS` | section |  |  |
| `OASIS.StorageProviders.EthereumOASIS.ConnectionMode` | string | `"External"` | How this node reaches the provider. External (default) uses the settings as they are. |
| `OASIS.StorageProviders.EthereumOASIS.LocalAddress` | string | `""` | Address used when ConnectionMode is Local. |
| `OASIS.StorageProviders.EthereumOASIS.ChainPrivateKey` | string | `""` |  |
| `OASIS.StorageProviders.EthereumOASIS.ChainId` | number | `0` |  |
| `OASIS.StorageProviders.EthereumOASIS.ContractAddress` | string | `""` |  |
| `OASIS.StorageProviders.EthereumOASIS.ConnectionString` | string | (secret: set per environment) |  |
| `OASIS.StorageProviders.EthereumOASIS.IsVersionControlEnabled` | bool | `false` |  |
| `OASIS.StorageProviders.EthereumOASIS.TokenEscrowContractAddress` | string | `""` |  |
| `OASIS.StorageProviders.ArbitrumOASIS` | section |  |  |
| `OASIS.StorageProviders.ArbitrumOASIS.ConnectionMode` | string | `"External"` | How this node reaches the provider. External (default) uses the settings as they are. |
| `OASIS.StorageProviders.ArbitrumOASIS.LocalAddress` | string | `""` | Address used when ConnectionMode is Local. |
| `OASIS.StorageProviders.ArbitrumOASIS.ChainPrivateKey` | string | `""` |  |
| `OASIS.StorageProviders.ArbitrumOASIS.ChainId` | number | `421614` |  |
| `OASIS.StorageProviders.ArbitrumOASIS.ContractAddress` | string | `"0xd56B495571Ea5793fC3960D6af86420dF161c50a"` |  |
| `OASIS.StorageProviders.ArbitrumOASIS.ConnectionString` | string | (secret: set per environment) |  |
| `OASIS.StorageProviders.ArbitrumOASIS.IsVersionControlEnabled` | bool | `false` |  |
| `OASIS.StorageProviders.ArbitrumOASIS.TokenEscrowContractAddress` | string | `""` |  |
| `OASIS.StorageProviders.RootstockOASIS` | section |  |  |
| `OASIS.StorageProviders.RootstockOASIS.ConnectionMode` | string | `"External"` | How this node reaches the provider. External (default) uses the settings as they are. |
| `OASIS.StorageProviders.RootstockOASIS.LocalAddress` | string | `""` | Address used when ConnectionMode is Local. |
| `OASIS.StorageProviders.RootstockOASIS.ChainPrivateKey` | string | `""` |  |
| `OASIS.StorageProviders.RootstockOASIS.ContractAddress` | string | `""` |  |
| `OASIS.StorageProviders.RootstockOASIS.Abi` | null | `null` |  |
| `OASIS.StorageProviders.RootstockOASIS.ConnectionString` | string | (secret: set per environment) |  |
| `OASIS.StorageProviders.RootstockOASIS.ChainId` | number | `30` |  |
| `OASIS.StorageProviders.PolygonOASIS` | section |  |  |
| `OASIS.StorageProviders.PolygonOASIS.ConnectionMode` | string | `"External"` | How this node reaches the provider. External (default) uses the settings as they are. |
| `OASIS.StorageProviders.PolygonOASIS.LocalAddress` | string | `""` | Address used when ConnectionMode is Local. |
| `OASIS.StorageProviders.PolygonOASIS.ChainPrivateKey` | string | `""` |  |
| `OASIS.StorageProviders.PolygonOASIS.ContractAddress` | string | `""` |  |
| `OASIS.StorageProviders.PolygonOASIS.Abi` | null | `null` |  |
| `OASIS.StorageProviders.PolygonOASIS.ConnectionString` | string | (secret: set per environment) |  |
| `OASIS.StorageProviders.PolygonOASIS.IsVersionControlEnabled` | bool | `false` |  |
| `OASIS.StorageProviders.PolygonOASIS.ChainId` | number | `137` |  |
| `OASIS.StorageProviders.PolygonOASIS.TokenEscrowContractAddress` | string | `""` |  |
| `OASIS.StorageProviders.SQLLiteDBOASIS` | section |  |  |
| `OASIS.StorageProviders.SQLLiteDBOASIS.ConnectionMode` | string | `"External"` | How this node reaches the provider. External (default) uses the settings as they are. |
| `OASIS.StorageProviders.SQLLiteDBOASIS.LocalAddress` | string | `""` | Address used when ConnectionMode is Local. |
| `OASIS.StorageProviders.SQLLiteDBOASIS.ConnectionString` | string | (secret: set per environment) |  |
| `OASIS.StorageProviders.SQLLiteDBOASIS.NativeImportConnectionString` | string | `""` | SQLite database (another application's file) to read for native import; must not be the OASIS database. |
| `OASIS.StorageProviders.IPFSOASIS` | section |  |  |
| `OASIS.StorageProviders.IPFSOASIS.ConnectionMode` | string | `"External"` | How this node reaches the provider. External (default) uses the settings as they are. |
| `OASIS.StorageProviders.IPFSOASIS.LocalAddress` | string | `""` | Address used when ConnectionMode is Local. |
| `OASIS.StorageProviders.IPFSOASIS.LookUpIPFSAddress` | string | `"QmV7AwEXdAG8r7CTjXRYpDk55aaSbWuNR9kpyycLkjLFE9"` |  |
| `OASIS.StorageProviders.IPFSOASIS.CatalogueRootPointerPath` | string | `""` | Durable file that holds the current catalogue root CID. When set, it is authoritative over (which then only seeds a store whose pointer file does not exist yet) and every catalogue publication writes it atomically. Set it on hosts whose DNA file is regenerated at boot (Railway writes OASIS_DNA_JSON to /app/OASIS_DNA.json on every start), e.g. /data/IPFS/catalogue-root. Empty keeps the root in the DNA file, which must then be durable. |
| `OASIS.StorageProviders.IPFSOASIS.ConnectionString` | string | (secret: set per environment) |  |
| `OASIS.StorageProviders.IPFSOASIS.EnableCqlCidKeySets` | bool | `false` | Explicitly enroll bounded CID membership over the configured authenticated catalogue. |
| `OASIS.StorageProviders.IPFSOASIS.NativeImportPaths` | string | `""` | Comma-separated /ipfs/&lt;cid&gt; or /ipns/&lt;name&gt; directories native data import may read. |
| `OASIS.StorageProviders.Neo4jOASIS` | section |  |  |
| `OASIS.StorageProviders.Neo4jOASIS.ConnectionMode` | string | `"External"` | How this node reaches the provider. External (default) uses the settings as they are. |
| `OASIS.StorageProviders.Neo4jOASIS.LocalAddress` | string | `""` | Address used when ConnectionMode is Local. |
| `OASIS.StorageProviders.Neo4jOASIS.Username` | string | `"neo4j"` |  |
| `OASIS.StorageProviders.Neo4jOASIS.Password` | string | `""` |  |
| `OASIS.StorageProviders.Neo4jOASIS.ConnectionString` | string | (secret: set per environment) |  |
| `OASIS.StorageProviders.Neo4jOASIS.NativeImportLabels` | string | `""` | Comma-separated node labels other applications own that native import may read. Nothing else is exposed. |
| `OASIS.StorageProviders.SolanaOASIS` | section |  |  |
| `OASIS.StorageProviders.SolanaOASIS.ConnectionMode` | string | `"External"` | How this node reaches the provider. External (default) uses the settings as they are. |
| `OASIS.StorageProviders.SolanaOASIS.LocalAddress` | string | `""` | Address used when ConnectionMode is Local. |
| `OASIS.StorageProviders.SolanaOASIS.WalletMnemonicWords` | string | `""` |  |
| `OASIS.StorageProviders.SolanaOASIS.PrivateKey` | string | `""` |  |
| `OASIS.StorageProviders.SolanaOASIS.PublicKey` | string | `""` |  |
| `OASIS.StorageProviders.SolanaOASIS.ConnectionString` | string | (secret: set per environment) |  |
| `OASIS.StorageProviders.SolanaOASIS.NativeImportPrograms` | string | `""` | Comma-separated program addresses whose accounts native data import may read. |
| `OASIS.StorageProviders.CargoOASIS` | section |  |  |
| `OASIS.StorageProviders.CargoOASIS.ConnectionMode` | string | `"External"` | How this node reaches the provider. External (default) uses the settings as they are. |
| `OASIS.StorageProviders.CargoOASIS.LocalAddress` | string | `""` | Address used when ConnectionMode is Local. |
| `OASIS.StorageProviders.CargoOASIS.SingingMessage` | string | `""` |  |
| `OASIS.StorageProviders.CargoOASIS.PrivateKey` | string | `""` |  |
| `OASIS.StorageProviders.CargoOASIS.HostUrl` | string | `""` |  |
| `OASIS.StorageProviders.CargoOASIS.ConnectionString` | string | `""` |  |
| `OASIS.StorageProviders.LocalFileOASIS` | section |  |  |
| `OASIS.StorageProviders.LocalFileOASIS.ConnectionMode` | string | `"External"` | How this node reaches the provider. External (default) uses the settings as they are. |
| `OASIS.StorageProviders.LocalFileOASIS.LocalAddress` | string | `""` | Address used when ConnectionMode is Local. |
| `OASIS.StorageProviders.LocalFileOASIS.FilePath` | string | `"wallets.json"` |  |
| `OASIS.StorageProviders.LocalFileOASIS.StorageDirectory` | string | `""` |  |
| `OASIS.StorageProviders.PinataOASIS` | section |  |  |
| `OASIS.StorageProviders.PinataOASIS.ConnectionMode` | string | `"External"` | How this node reaches the provider. External (default) uses the settings as they are. |
| `OASIS.StorageProviders.PinataOASIS.LocalAddress` | string | `""` | Address used when ConnectionMode is Local. |
| `OASIS.StorageProviders.PinataOASIS.ConnectionString` | string | (secret: set per environment) |  |
| `OASIS.StorageProviders.BitcoinOASIS` | section |  |  |
| `OASIS.StorageProviders.BitcoinOASIS.ConnectionMode` | string | `"External"` | How this node reaches the provider. External (default) uses the settings as they are. |
| `OASIS.StorageProviders.BitcoinOASIS.LocalAddress` | string | `""` | Address used when ConnectionMode is Local. |
| `OASIS.StorageProviders.BitcoinOASIS.RpcEndpoint` | string | `"https://api.blockcypher.com/v1/btc/main"` |  |
| `OASIS.StorageProviders.BitcoinOASIS.Network` | string | `"mainnet"` |  |
| `OASIS.StorageProviders.BitcoinOASIS.ConnectionString` | string | `""` |  |
| `OASIS.StorageProviders.CardanoOASIS` | section |  |  |
| `OASIS.StorageProviders.CardanoOASIS.ConnectionMode` | string | `"External"` | How this node reaches the provider. External (default) uses the settings as they are. |
| `OASIS.StorageProviders.CardanoOASIS.LocalAddress` | string | `""` | Address used when ConnectionMode is Local. |
| `OASIS.StorageProviders.CardanoOASIS.RpcEndpoint` | string | `"https://cardano-mainnet.blockfrost.io/api/v0"` |  |
| `OASIS.StorageProviders.CardanoOASIS.NetworkId` | string | `"mainnet"` |  |
| `OASIS.StorageProviders.CardanoOASIS.ProjectId` | string | `""` |  |
| `OASIS.StorageProviders.CardanoOASIS.ConnectionString` | string | `""` |  |
| `OASIS.StorageProviders.PolkadotOASIS` | section |  |  |
| `OASIS.StorageProviders.PolkadotOASIS.ConnectionMode` | string | `"External"` | How this node reaches the provider. External (default) uses the settings as they are. |
| `OASIS.StorageProviders.PolkadotOASIS.LocalAddress` | string | `""` | Address used when ConnectionMode is Local. |
| `OASIS.StorageProviders.PolkadotOASIS.RpcEndpoint` | string | `"wss://rpc.polkadot.io"` |  |
| `OASIS.StorageProviders.PolkadotOASIS.Network` | string | `"mainnet"` |  |
| `OASIS.StorageProviders.PolkadotOASIS.ConnectionString` | string | `""` |  |
| `OASIS.StorageProviders.PolkadotOASIS.GenesisHash` | string | `""` |  |
| `OASIS.StorageProviders.PolkadotOASIS.ChainPrivateKey` | string | `""` |  |
| `OASIS.StorageProviders.PolkadotOASIS.StorageContractAccountId` | string | `""` |  |
| `OASIS.StorageProviders.PolkadotOASIS.StorageCodeHash` | string | `""` |  |
| `OASIS.StorageProviders.PolkadotOASIS.StorageOwnerAccountId` | string | `""` |  |
| `OASIS.StorageProviders.BNBChainOASIS` | section |  |  |
| `OASIS.StorageProviders.BNBChainOASIS.ConnectionMode` | string | `"External"` | How this node reaches the provider. External (default) uses the settings as they are. |
| `OASIS.StorageProviders.BNBChainOASIS.LocalAddress` | string | `""` | Address used when ConnectionMode is Local. |
| `OASIS.StorageProviders.BNBChainOASIS.RpcEndpoint` | string | `"https://bsc-dataseed.binance.org"` |  |
| `OASIS.StorageProviders.BNBChainOASIS.NetworkId` | string | `"mainnet"` |  |
| `OASIS.StorageProviders.BNBChainOASIS.ChainId` | string | `"0x38"` |  |
| `OASIS.StorageProviders.BNBChainOASIS.ConnectionString` | string | `""` |  |
| `OASIS.StorageProviders.BNBChainOASIS.ChainPrivateKey` | string | `""` |  |
| `OASIS.StorageProviders.BNBChainOASIS.ContractAddress` | string | `""` |  |
| `OASIS.StorageProviders.FantomOASIS` | section |  |  |
| `OASIS.StorageProviders.FantomOASIS.ConnectionMode` | string | `"External"` | How this node reaches the provider. External (default) uses the settings as they are. |
| `OASIS.StorageProviders.FantomOASIS.LocalAddress` | string | `""` | Address used when ConnectionMode is Local. |
| `OASIS.StorageProviders.FantomOASIS.RpcEndpoint` | string | `"https://rpc.ftm.tools"` |  |
| `OASIS.StorageProviders.FantomOASIS.NetworkId` | string | `"mainnet"` |  |
| `OASIS.StorageProviders.FantomOASIS.ChainId` | string | `"0xfa"` |  |
| `OASIS.StorageProviders.FantomOASIS.ConnectionString` | string | `""` |  |
| `OASIS.StorageProviders.OptimismOASIS` | section |  |  |
| `OASIS.StorageProviders.OptimismOASIS.ConnectionMode` | string | `"External"` | How this node reaches the provider. External (default) uses the settings as they are. |
| `OASIS.StorageProviders.OptimismOASIS.LocalAddress` | string | `""` | Address used when ConnectionMode is Local. |
| `OASIS.StorageProviders.OptimismOASIS.RpcEndpoint` | string | `"https://mainnet.optimism.io"` |  |
| `OASIS.StorageProviders.OptimismOASIS.NetworkId` | string | `"mainnet"` |  |
| `OASIS.StorageProviders.OptimismOASIS.ChainId` | string | `"0xa"` |  |
| `OASIS.StorageProviders.OptimismOASIS.ConnectionString` | string | `""` |  |
| `OASIS.StorageProviders.ChainLinkOASIS` | section |  |  |
| `OASIS.StorageProviders.ChainLinkOASIS.ConnectionMode` | string | `"External"` | How this node reaches the provider. External (default) uses the settings as they are. |
| `OASIS.StorageProviders.ChainLinkOASIS.LocalAddress` | string | `""` | Address used when ConnectionMode is Local. |
| `OASIS.StorageProviders.ChainLinkOASIS.RpcEndpoint` | string | `"https://mainnet.infura.io/v3/YOUR_PROJECT_ID"` |  |
| `OASIS.StorageProviders.ChainLinkOASIS.NetworkId` | string | `"mainnet"` |  |
| `OASIS.StorageProviders.ChainLinkOASIS.ChainId` | string | `"0x1"` |  |
| `OASIS.StorageProviders.ChainLinkOASIS.ConnectionString` | string | `""` |  |
| `OASIS.StorageProviders.ElrondOASIS` | section |  |  |
| `OASIS.StorageProviders.ElrondOASIS.ConnectionMode` | string | `"External"` | How this node reaches the provider. External (default) uses the settings as they are. |
| `OASIS.StorageProviders.ElrondOASIS.LocalAddress` | string | `""` | Address used when ConnectionMode is Local. |
| `OASIS.StorageProviders.ElrondOASIS.RpcEndpoint` | string | `"https://api.elrond.com"` |  |
| `OASIS.StorageProviders.ElrondOASIS.Network` | string | `"mainnet"` |  |
| `OASIS.StorageProviders.ElrondOASIS.ChainId` | string | `"1"` |  |
| `OASIS.StorageProviders.ElrondOASIS.ConnectionString` | string | `""` |  |
| `OASIS.StorageProviders.AptosOASIS` | section |  |  |
| `OASIS.StorageProviders.AptosOASIS.ConnectionMode` | string | `"External"` | How this node reaches the provider. External (default) uses the settings as they are. |
| `OASIS.StorageProviders.AptosOASIS.LocalAddress` | string | `""` | Address used when ConnectionMode is Local. |
| `OASIS.StorageProviders.AptosOASIS.RpcEndpoint` | string | `"https://fullnode.mainnet.aptoslabs.com"` |  |
| `OASIS.StorageProviders.AptosOASIS.Network` | string | `"mainnet"` |  |
| `OASIS.StorageProviders.AptosOASIS.ChainId` | string | `"1"` |  |
| `OASIS.StorageProviders.AptosOASIS.PrivateKey` | string | `""` |  |
| `OASIS.StorageProviders.AptosOASIS.ContractAddress` | string | `"0x1"` |  |
| `OASIS.StorageProviders.AptosOASIS.ConnectionString` | string | `""` |  |
| `OASIS.StorageProviders.TRONOASIS` | section |  |  |
| `OASIS.StorageProviders.TRONOASIS.ConnectionMode` | string | `"External"` | How this node reaches the provider. External (default) uses the settings as they are. |
| `OASIS.StorageProviders.TRONOASIS.LocalAddress` | string | `""` | Address used when ConnectionMode is Local. |
| `OASIS.StorageProviders.TRONOASIS.RpcEndpoint` | string | `"https://api.trongrid.io"` |  |
| `OASIS.StorageProviders.TRONOASIS.Network` | string | `"mainnet"` |  |
| `OASIS.StorageProviders.TRONOASIS.ChainId` | string | `"0x2b6653dc"` |  |
| `OASIS.StorageProviders.TRONOASIS.ConnectionString` | string | `""` |  |
| `OASIS.StorageProviders.TRONOASIS.StorageContractAddress` | string | `""` |  |
| `OASIS.StorageProviders.TRONOASIS.StorageOwnerAddress` | string | `""` |  |
| `OASIS.StorageProviders.TRONOASIS.StorageSigningKeyEnvironmentVariable` | string | `"OASIS_TRON_STORAGE_PRIVATE_KEY"` |  |
| `OASIS.StorageProviders.TRONOASIS.StorageEncryptionKeyEnvironmentVariable` | string | `"OASIS_TRON_STORAGE_ENCRYPTION_KEY"` |  |
| `OASIS.StorageProviders.TRONOASIS.ContractFeeLimitSun` | number | `100000000` |  |
| `OASIS.StorageProviders.TRONOASIS.ContractAddress` | string | `""` |  |
| `OASIS.StorageProviders.TRONOASIS.BridgePoolWalletAddress` | string | `""` |  |
| `OASIS.StorageProviders.TRONOASIS.EscrowContractAddress` | string | `""` |  |
| `OASIS.StorageProviders.TRONOASIS.IdBoundTokenEscrow` | section |  |  |
| `OASIS.StorageProviders.TRONOASIS.IdBoundTokenEscrow.ContractAddress` | string | `""` |  |
| `OASIS.StorageProviders.TRONOASIS.IdBoundTokenEscrow.RuntimeSha256` | string | `""` |  |
| `OASIS.StorageProviders.TRONOASIS.FullNodeGrpcEndpoint` | string | `""` |  |
| `OASIS.StorageProviders.TRONOASIS.SolidityNodeGrpcEndpoint` | string | `""` |  |
| `OASIS.StorageProviders.TRONOASIS.GenesisBlockId` | string | `""` |  |
| `OASIS.StorageProviders.TRONOASIS.SigningKeyEnvironmentVariable` | string | `"OASIS_TRON_PRIVATE_KEY"` |  |
| `OASIS.StorageProviders.TRONOASIS.ApiKeyEnvironmentVariable` | string | `"OASIS_TRON_API_KEY"` |  |
| `OASIS.StorageProviders.HashgraphOASIS` | section |  |  |
| `OASIS.StorageProviders.HashgraphOASIS.ConnectionMode` | string | `"External"` | How this node reaches the provider. External (default) uses the settings as they are. |
| `OASIS.StorageProviders.HashgraphOASIS.LocalAddress` | string | `""` | Address used when ConnectionMode is Local. |
| `OASIS.StorageProviders.HashgraphOASIS.RpcEndpoint` | string | `"https://mainnet-public.mirrornode.hedera.com"` |  |
| `OASIS.StorageProviders.HashgraphOASIS.Network` | string | `"mainnet"` |  |
| `OASIS.StorageProviders.HashgraphOASIS.ChainId` | string | `"0"` |  |
| `OASIS.StorageProviders.HashgraphOASIS.ConnectionString` | string | `""` |  |
| `OASIS.StorageProviders.HashgraphOASIS.BridgePoolAccountId` | string | `""` |  |
| `OASIS.StorageProviders.HashgraphOASIS.BridgePoolSigningKeyEnvironmentVariable` | string | `"OASIS_HEDERA_BRIDGE_POOL_PRIVATE_KEY"` |  |
| `OASIS.StorageProviders.HashgraphOASIS.RawTransferAccountId` | string | `""` |  |
| `OASIS.StorageProviders.HashgraphOASIS.RawTransferSigningKeyEnvironmentVariable` | string | `"OASIS_HEDERA_RAW_TRANSFER_PRIVATE_KEY"` |  |
| `OASIS.StorageProviders.HashgraphOASIS.NftEscrowContractId` | string | `""` |  |
| `OASIS.StorageProviders.HashgraphOASIS.NftEscrowRuntimeCodeHash` | string | `""` |  |
| `OASIS.StorageProviders.HashgraphOASIS.NftEscrowGasLimit` | number | `0` |  |
| `OASIS.StorageProviders.HashgraphOASIS.NftEscrowMaxFeeTinybars` | number | `0` |  |
| `OASIS.StorageProviders.HashgraphOASIS.TokenEscrowContractId` | string | `""` |  |
| `OASIS.StorageProviders.HashgraphOASIS.TokenEscrowProtocol` | string | `"aggregate-v1"` |  |
| `OASIS.StorageProviders.HashgraphOASIS.TokenEscrowRuntimeCodeHash` | string | `""` |  |
| `OASIS.StorageProviders.HashgraphOASIS.TokenEscrowGasLimit` | number | `0` |  |
| `OASIS.StorageProviders.HashgraphOASIS.TokenEscrowMaxFeeTinybars` | number | `0` |  |
| `OASIS.StorageProviders.HashgraphOASIS.StorageContractId` | string | `""` |  |
| `OASIS.StorageProviders.HashgraphOASIS.StorageOperatorAccountId` | string | `""` |  |
| `OASIS.StorageProviders.HashgraphOASIS.StorageSigningKeyType` | string | `"der"` |  |
| `OASIS.StorageProviders.HashgraphOASIS.StorageSigningKeyEnvironmentVariable` | string | `"OASIS_HEDERA_STORAGE_PRIVATE_KEY"` |  |
| `OASIS.StorageProviders.HashgraphOASIS.StorageEncryptionKeyEnvironmentVariable` | string | `"OASIS_HEDERA_STORAGE_ENCRYPTION_KEY"` |  |
| `OASIS.StorageProviders.HashgraphOASIS.StorageGasLimit` | number | `0` |  |
| `OASIS.StorageProviders.HashgraphOASIS.StorageMaxFeeTinybars` | number | `0` |  |
| `OASIS.StorageProviders.HashgraphOASIS.StorageQueryPreparation` | section |  | Optional admission ceilings; absence must not implicitly enable sponsored paid queries. |
| `OASIS.StorageProviders.HashgraphOASIS.StorageQueryPreparation.AuthorizedNodeAccountIds` | null | `null` |  |
| `OASIS.StorageProviders.HashgraphOASIS.StorageQueryPreparation.MaxPaymentTinybars` | number | `0` |  |
| `OASIS.StorageProviders.HashgraphOASIS.StorageQueryPreparation.MaxTransactionFeeTinybars` | number | `0` |  |
| `OASIS.StorageProviders.HashgraphOASIS.StorageQueryPreparation.MaximumRequestsPerInvocation` | number | `64` |  |
| `OASIS.StorageProviders.HashgraphOASIS.StorageQueryPreparation.PersistenceTimeoutMs` | number | `10000` |  |
| `OASIS.StorageProviders.HashgraphOASIS.ConsensusNodes` | section |  |  |
| `OASIS.StorageProviders.AvalancheOASIS` | section |  |  |
| `OASIS.StorageProviders.AvalancheOASIS.ConnectionMode` | string | `"External"` | How this node reaches the provider. External (default) uses the settings as they are. |
| `OASIS.StorageProviders.AvalancheOASIS.LocalAddress` | string | `""` | Address used when ConnectionMode is Local. |
| `OASIS.StorageProviders.AvalancheOASIS.RpcEndpoint` | string | `"https://api.avax.network/ext/bc/C/rpc"` |  |
| `OASIS.StorageProviders.AvalancheOASIS.ChainPrivateKey` | string | `""` |  |
| `OASIS.StorageProviders.AvalancheOASIS.ChainId` | string | `"0xa86a"` |  |
| `OASIS.StorageProviders.AvalancheOASIS.ContractAddress` | string | `""` |  |
| `OASIS.StorageProviders.AvalancheOASIS.NetworkId` | string | `"43114"` |  |
| `OASIS.StorageProviders.AvalancheOASIS.ConnectionString` | string | `""` |  |
| `OASIS.StorageProviders.CosmosBlockChainOASIS` | section |  |  |
| `OASIS.StorageProviders.CosmosBlockChainOASIS.ConnectionMode` | string | `"External"` | How this node reaches the provider. External (default) uses the settings as they are. |
| `OASIS.StorageProviders.CosmosBlockChainOASIS.LocalAddress` | string | `""` | Address used when ConnectionMode is Local. |
| `OASIS.StorageProviders.CosmosBlockChainOASIS.StorageEncryptionKeyEnvironmentVariable` | string | `"OASIS_COSMOS_STORAGE_ENCRYPTION_KEY"` |  |
| `OASIS.StorageProviders.CosmosBlockChainOASIS.RpcEndpoint` | string | `"https://cosmos-rpc.polkachu.com"` |  |
| `OASIS.StorageProviders.CosmosBlockChainOASIS.Network` | string | `"mainnet"` |  |
| `OASIS.StorageProviders.CosmosBlockChainOASIS.ChainId` | string | `"cosmoshub-4"` |  |
| `OASIS.StorageProviders.CosmosBlockChainOASIS.ConnectionString` | string | `""` |  |
| `OASIS.StorageProviders.CosmosBlockChainOASIS.MaximumFeeUnitsByDenomination` | section |  | Optional explicit per-transaction fee+tip ceilings: denomination to positive integer unit text. Absent means unconfigured; not a USD budget or sponsorship grant. |
| `OASIS.StorageProviders.CosmosBlockChainOASIS.IdBoundTokenEscrow` | section |  |  |
| `OASIS.StorageProviders.CosmosBlockChainOASIS.IdBoundTokenEscrow.ContractAddress` | string | `""` |  |
| `OASIS.StorageProviders.CosmosBlockChainOASIS.IdBoundTokenEscrow.CodeSha256` | string | `""` |  |
| `OASIS.StorageProviders.CosmosBlockChainOASIS.PrivateKey` | string | `""` |  |
| `OASIS.StorageProviders.CosmosBlockChainOASIS.ContractAddress` | string | `""` |  |
| `OASIS.StorageProviders.CosmosBlockChainOASIS.AddressPrefix` | string | `"cosmos"` |  |
| `OASIS.StorageProviders.CosmosBlockChainOASIS.GasPrice` | string | `"0.025uatom"` |  |
| `OASIS.StorageProviders.CosmosBlockChainOASIS.NativeDenom` | string | `"uatom"` |  |
| `OASIS.StorageProviders.CosmosBlockChainOASIS.NativeDecimals` | number | `6` |  |
| `OASIS.StorageProviders.NEAROASIS` | section |  |  |
| `OASIS.StorageProviders.NEAROASIS.ConnectionMode` | string | `"External"` | How this node reaches the provider. External (default) uses the settings as they are. |
| `OASIS.StorageProviders.NEAROASIS.LocalAddress` | string | `""` | Address used when ConnectionMode is Local. |
| `OASIS.StorageProviders.NEAROASIS.RpcEndpoint` | string | `"https://rpc.mainnet.near.org"` |  |
| `OASIS.StorageProviders.NEAROASIS.Network` | string | `"mainnet"` |  |
| `OASIS.StorageProviders.NEAROASIS.ChainId` | string | `"mainnet"` |  |
| `OASIS.StorageProviders.NEAROASIS.ConnectionString` | string | `""` |  |
| `OASIS.StorageProviders.NEAROASIS.ContractAddress` | string | `"oasis.near"` |  |
| `OASIS.StorageProviders.NEAROASIS.AccountId` | string | `""` |  |
| `OASIS.StorageProviders.NEAROASIS.PrivateKey` | string | `""` |  |
| `OASIS.StorageProviders.BaseOASIS` | section |  |  |
| `OASIS.StorageProviders.BaseOASIS.ConnectionMode` | string | `"External"` | How this node reaches the provider. External (default) uses the settings as they are. |
| `OASIS.StorageProviders.BaseOASIS.LocalAddress` | string | `""` | Address used when ConnectionMode is Local. |
| `OASIS.StorageProviders.BaseOASIS.RpcEndpoint` | string | `"https://mainnet.base.org"` |  |
| `OASIS.StorageProviders.BaseOASIS.NetworkId` | string | `"mainnet"` |  |
| `OASIS.StorageProviders.BaseOASIS.ChainId` | string | `"0x2105"` |  |
| `OASIS.StorageProviders.BaseOASIS.ChainPrivateKey` | string | `""` |  |
| `OASIS.StorageProviders.BaseOASIS.ContractAddress` | string | `""` |  |
| `OASIS.StorageProviders.BaseOASIS.ConnectionString` | string | `""` |  |
| `OASIS.StorageProviders.SuiOASIS` | section |  |  |
| `OASIS.StorageProviders.SuiOASIS.ConnectionMode` | string | `"External"` | How this node reaches the provider. External (default) uses the settings as they are. |
| `OASIS.StorageProviders.SuiOASIS.LocalAddress` | string | `""` | Address used when ConnectionMode is Local. |
| `OASIS.StorageProviders.SuiOASIS.StorageEncryptionKeyEnvironmentVariable` | string | `"OASIS_SUI_STORAGE_ENCRYPTION_KEY"` |  |
| `OASIS.StorageProviders.SuiOASIS.RpcEndpoint` | string | `"https://fullnode.mainnet.sui.io:443"` |  |
| `OASIS.StorageProviders.SuiOASIS.Network` | string | `"mainnet"` |  |
| `OASIS.StorageProviders.SuiOASIS.ChainId` | string | `"mainnet"` |  |
| `OASIS.StorageProviders.SuiOASIS.ContractAddress` | string | `""` |  |
| `OASIS.StorageProviders.SuiOASIS.ConnectionString` | string | `""` |  |
| `OASIS.StorageProviders.SuiOASIS.MaximumGasBudgetMist` | string | `""` | Optional canonical positive u64 MIST ceiling as decimal text (precision-safe in JSON). Null leaves the provider unconfigured; this is not aggregate reservation or sponsorship authorization. |
| `OASIS.StorageProviders.SuiOASIS.IdBoundTokenEscrow` | section |  |  |
| `OASIS.StorageProviders.SuiOASIS.IdBoundTokenEscrow.EscrowObjectId` | string | `""` |  |
| `OASIS.StorageProviders.SuiOASIS.PrivateKey` | string | `""` |  |
| `OASIS.StorageProviders.SuiOASIS.StorageObjectId` | string | `""` |  |
| `OASIS.StorageProviders.SuiOASIS.CurrencyObjectId` | string | `""` |  |
| `OASIS.StorageProviders.MoralisOASIS` | section |  |  |
| `OASIS.StorageProviders.MoralisOASIS.ConnectionMode` | string | `"External"` | How this node reaches the provider. External (default) uses the settings as they are. |
| `OASIS.StorageProviders.MoralisOASIS.LocalAddress` | string | `""` | Address used when ConnectionMode is Local. |
| `OASIS.StorageProviders.MoralisOASIS.ApiKey` | string | `""` |  |
| `OASIS.StorageProviders.MoralisOASIS.RpcEndpoint` | string | `"https://speedy-nodes-nyc.moralis.io/YOUR_API_KEY/eth/mai...` |  |
| `OASIS.StorageProviders.MoralisOASIS.Network` | string | `"mainnet"` |  |
| `OASIS.StorageProviders.MoralisOASIS.ConnectionString` | string | `""` |  |
| `OASIS.StorageProviders.TelosOASIS` | section |  |  |
| `OASIS.StorageProviders.TelosOASIS.ConnectionMode` | string | `"External"` | How this node reaches the provider. External (default) uses the settings as they are. |
| `OASIS.StorageProviders.TelosOASIS.LocalAddress` | string | `""` | Address used when ConnectionMode is Local. |
| `OASIS.StorageProviders.TelosOASIS.RpcEndpoint` | string | `"https://api.telos.net"` |  |
| `OASIS.StorageProviders.TelosOASIS.Network` | string | `"mainnet"` |  |
| `OASIS.StorageProviders.TelosOASIS.ChainId` | string | `"4667b205c6838ef70ff7988f6e8257e8be0e1284a2f59699054a018f...` |  |
| `OASIS.StorageProviders.TelosOASIS.ConnectionString` | string | `""` |  |
| `OASIS.StorageProviders.TelosOASIS.AccountName` | string | `""` |  |
| `OASIS.StorageProviders.TelosOASIS.AccountPrivateKey` | string | `""` |  |
| `OASIS.StorageProviders.ActivityPubOASIS` | section |  |  |
| `OASIS.StorageProviders.ActivityPubOASIS.ConnectionMode` | string | `"External"` | How this node reaches the provider. External (default) uses the settings as they are. |
| `OASIS.StorageProviders.ActivityPubOASIS.LocalAddress` | string | `""` | Address used when ConnectionMode is Local. |
| `OASIS.StorageProviders.ActivityPubOASIS.BaseUrl` | string | `"https://mastodon.social"` |  |
| `OASIS.StorageProviders.ActivityPubOASIS.UserAgent` | string | `"OASIS/1.0"` |  |
| `OASIS.StorageProviders.ActivityPubOASIS.AcceptHeader` | string | `"application/activity+json"` |  |
| `OASIS.StorageProviders.ActivityPubOASIS.TimeoutSeconds` | number | `30` |  |
| `OASIS.StorageProviders.ActivityPubOASIS.EnableCaching` | bool | `true` |  |
| `OASIS.StorageProviders.ActivityPubOASIS.CacheExpirationMinutes` | number | `15` |  |
| `OASIS.StorageProviders.ActivityPubOASIS.ConnectionString` | string | `""` |  |
| `OASIS.StorageProviders.ActivityPubOASIS.EnableCqlStatusKeySets` | bool | `false` | Explicit instance enrollment for native multi-status CQL reads. |
| `OASIS.StorageProviders.ActivityPubOASIS.AccessTokenEnvironmentVariable` | string | `""` | Optional server-owned token reference; never a requesting avatar's JWT. |
| `OASIS.StorageProviders.GoogleCloudOASIS` | section |  |  |
| `OASIS.StorageProviders.GoogleCloudOASIS.ConnectionMode` | string | `"External"` | How this node reaches the provider. External (default) uses the settings as they are. |
| `OASIS.StorageProviders.GoogleCloudOASIS.LocalAddress` | string | `""` | Address used when ConnectionMode is Local. |
| `OASIS.StorageProviders.GoogleCloudOASIS.ProjectId` | string | `"YOUR_PROJECT_ID"` |  |
| `OASIS.StorageProviders.GoogleCloudOASIS.BucketName` | string | `"oasis-storage"` |  |
| `OASIS.StorageProviders.GoogleCloudOASIS.CredentialsPath` | string | `"path/to/credentials.json"` |  |
| `OASIS.StorageProviders.GoogleCloudOASIS.FirestoreDatabaseId` | string | `"oasis-db"` |  |
| `OASIS.StorageProviders.GoogleCloudOASIS.BigQueryDatasetId` | string | `"oasis_data"` |  |
| `OASIS.StorageProviders.GoogleCloudOASIS.EnableStorage` | bool | `true` |  |
| `OASIS.StorageProviders.GoogleCloudOASIS.EnableFirestore` | bool | `true` |  |
| `OASIS.StorageProviders.GoogleCloudOASIS.EnableBigQuery` | bool | `true` |  |
| `OASIS.StorageProviders.GoogleCloudOASIS.ConnectionString` | string | `""` |  |
| `OASIS.StorageProviders.GoogleCloudOASIS.IsVersionControlEnabled` | bool | `false` |  |
| `OASIS.StorageProviders.ZkSyncOASIS` | section |  |  |
| `OASIS.StorageProviders.ZkSyncOASIS.ConnectionMode` | string | `"External"` | How this node reaches the provider. External (default) uses the settings as they are. |
| `OASIS.StorageProviders.ZkSyncOASIS.LocalAddress` | string | `""` | Address used when ConnectionMode is Local. |
| `OASIS.StorageProviders.ZkSyncOASIS.RpcEndpoint` | string | `"https://mainnet.era.zksync.io"` |  |
| `OASIS.StorageProviders.ZkSyncOASIS.NetworkId` | string | `"mainnet"` |  |
| `OASIS.StorageProviders.ZkSyncOASIS.ChainId` | string | `"0x144"` |  |
| `OASIS.StorageProviders.ZkSyncOASIS.ChainPrivateKey` | string | `""` |  |
| `OASIS.StorageProviders.ZkSyncOASIS.ContractAddress` | string | `""` |  |
| `OASIS.StorageProviders.LineaOASIS` | section |  |  |
| `OASIS.StorageProviders.LineaOASIS.ConnectionMode` | string | `"External"` | How this node reaches the provider. External (default) uses the settings as they are. |
| `OASIS.StorageProviders.LineaOASIS.LocalAddress` | string | `""` | Address used when ConnectionMode is Local. |
| `OASIS.StorageProviders.LineaOASIS.RpcEndpoint` | string | `"https://rpc.linea.build"` |  |
| `OASIS.StorageProviders.LineaOASIS.NetworkId` | string | `"mainnet"` |  |
| `OASIS.StorageProviders.LineaOASIS.ChainId` | string | `"0xe708"` |  |
| `OASIS.StorageProviders.LineaOASIS.ChainPrivateKey` | string | `""` |  |
| `OASIS.StorageProviders.LineaOASIS.ContractAddress` | string | `""` |  |
| `OASIS.StorageProviders.ScrollOASIS` | section |  |  |
| `OASIS.StorageProviders.ScrollOASIS.ConnectionMode` | string | `"External"` | How this node reaches the provider. External (default) uses the settings as they are. |
| `OASIS.StorageProviders.ScrollOASIS.LocalAddress` | string | `""` | Address used when ConnectionMode is Local. |
| `OASIS.StorageProviders.ScrollOASIS.RpcEndpoint` | string | `"https://rpc.scroll.io"` |  |
| `OASIS.StorageProviders.ScrollOASIS.NetworkId` | string | `"mainnet"` |  |
| `OASIS.StorageProviders.ScrollOASIS.ChainId` | string | `"0x82750"` |  |
| `OASIS.StorageProviders.ScrollOASIS.ChainPrivateKey` | string | `""` |  |
| `OASIS.StorageProviders.ScrollOASIS.ContractAddress` | string | `""` |  |
| `OASIS.StorageProviders.XRPLOASIS` | section |  |  |
| `OASIS.StorageProviders.XRPLOASIS.ConnectionMode` | string | `"External"` | How this node reaches the provider. External (default) uses the settings as they are. |
| `OASIS.StorageProviders.XRPLOASIS.LocalAddress` | string | `""` | Address used when ConnectionMode is Local. |
| `OASIS.StorageProviders.XRPLOASIS.RpcEndpoint` | string | `"https://s1.ripple.com:51234"` |  |
| `OASIS.StorageProviders.XRPLOASIS.Network` | string | `"mainnet"` |  |
| `OASIS.StorageProviders.XRPLOASIS.ArchiveAccount` | string | `"rXXXXXXXXXXXXXXXXXXXXXXXXXXXXXXXX"` | XRPL account that holds archived OASIS data. The default is a placeholder, not a real account. |
| `OASIS.StorageProviders.ArweaveOASIS` | section |  |  |
| `OASIS.StorageProviders.ArweaveOASIS.ConnectionMode` | string | `"External"` | How this node reaches the provider. External (default) uses the settings as they are. |
| `OASIS.StorageProviders.ArweaveOASIS.LocalAddress` | string | `""` | Address used when ConnectionMode is Local. |
| `OASIS.StorageProviders.ArweaveOASIS.ConnectionString` | string | `""` |  |
| `OASIS.StorageProviders.AztecOASIS` | section |  |  |
| `OASIS.StorageProviders.AztecOASIS.ConnectionMode` | string | `"External"` | How this node reaches the provider. External (default) uses the settings as they are. |
| `OASIS.StorageProviders.AztecOASIS.LocalAddress` | string | `""` | Address used when ConnectionMode is Local. |
| `OASIS.StorageProviders.AztecOASIS.ApiBaseUrl` | string | `"http://localhost:8080"` | Base URL of the Aztec node API (e.g. http://localhost:8080 for sandbox or a testnet/mainnet endpoint). |
| `OASIS.StorageProviders.AztecOASIS.ApiKey` | string | `""` | Optional API key for the Aztec node. |
| `OASIS.StorageProviders.AztecOASIS.BridgeContractAddress` | string | `""` | Deployed Aztec bridge contract address. Required for Deposit/Withdraw operations. |
| `OASIS.StorageProviders.AztecOASIS.OperatorAccountAlias` | string | `"oasis_operator"` | Alias of the OASIS operator account registered in the aztec-wallet CLI. Used for deposit transactions. |
| `OASIS.StorageProviders.AztecOASIS.Network` | string | `"sandbox"` | Network name passed to aztec-wallet CLI (e.g. "sandbox", "testnet", "mainnet"). |
| `OASIS.StorageProviders.AztecOASIS.ConnectionString` | string | `""` |  |
| `OASIS.StorageProviders.AWSOASIS` | section |  |  |
| `OASIS.StorageProviders.AWSOASIS.ConnectionMode` | string | `"External"` | How this node reaches the provider. External (default) uses the settings as they are. |
| `OASIS.StorageProviders.AWSOASIS.LocalAddress` | string | `""` | Address used when ConnectionMode is Local. |
| `OASIS.StorageProviders.AWSOASIS.IsVersionControlEnabled` | bool | `false` |  |
| `OASIS.StorageProviders.AWSOASIS.Region` | string | `"us-east-1"` |  |
| `OASIS.StorageProviders.AWSOASIS.AccessKey` | string | `""` |  |
| `OASIS.StorageProviders.AWSOASIS.SecretKey` | string | `""` |  |
| `OASIS.StorageProviders.AWSOASIS.SessionToken` | string | `""` |  |
| `OASIS.StorageProviders.AWSOASIS.UseDefaultCredentials` | bool | `false` |  |
| `OASIS.StorageProviders.AWSOASIS.ServiceUrl` | string | `""` |  |
| `OASIS.StorageProviders.AWSOASIS.ConnectionString` | string | `""` |  |
| `OASIS.StorageProviders.AWSS3OASIS` | section |  |  |
| `OASIS.StorageProviders.AWSS3OASIS.ConnectionMode` | string | `"External"` | How this node reaches the provider. External (default) uses the settings as they are. |
| `OASIS.StorageProviders.AWSS3OASIS.LocalAddress` | string | `""` | Address used when ConnectionMode is Local. |
| `OASIS.StorageProviders.AWSS3OASIS.Region` | string | `""` |  |
| `OASIS.StorageProviders.AWSS3OASIS.BucketName` | string | `""` |  |
| `OASIS.StorageProviders.AWSS3OASIS.KeyPrefix` | string | `"oasis/"` |  |
| `OASIS.StorageProviders.AWSS3OASIS.AccessKey` | string | `""` |  |
| `OASIS.StorageProviders.AWSS3OASIS.SecretKey` | string | `""` |  |
| `OASIS.StorageProviders.AWSS3OASIS.SessionToken` | string | `""` |  |
| `OASIS.StorageProviders.AWSS3OASIS.UseDefaultCredentials` | bool | `false` |  |
| `OASIS.StorageProviders.AWSS3OASIS.StorageEncryptionKeyEnvironmentVariable` | string | `"OASIS_AWS_S3_STORAGE_ENCRYPTION_KEY"` |  |
| `OASIS.StorageProviders.AWSS3OASIS.IsVersionControlEnabled` | bool | `false` |  |
| `OASIS.StorageProviders.AWSS3OASIS.PublicObjectMetadataOnly` | bool | `false` | Explicit anonymous read-only object metadata profile, separate from owned-record storage. |
| `OASIS.StorageProviders.AWSS3OASIS.PublicObjectMetadataKeys` | list | `[]` |  |
| `OASIS.StorageProviders.AWSS3OASIS.PublicObjectMetadataOwner` | string | `"00000000-0000-0000-0000-000000000000"` |  |
| `OASIS.StorageProviders.AWSS3OASIS.ConnectionString` | string | `""` |  |
| `OASIS.StorageProviders.AzureStorageOASIS` | section |  |  |
| `OASIS.StorageProviders.AzureStorageOASIS.ConnectionMode` | string | `"External"` | How this node reaches the provider. External (default) uses the settings as they are. |
| `OASIS.StorageProviders.AzureStorageOASIS.LocalAddress` | string | `""` | Address used when ConnectionMode is Local. |
| `OASIS.StorageProviders.AzureStorageOASIS.IsVersionControlEnabled` | bool | `false` |  |
| `OASIS.StorageProviders.AzureStorageOASIS.HolonContainer` | string | `"oasis-holons"` |  |
| `OASIS.StorageProviders.AzureStorageOASIS.AvatarContainer` | string | `"oasis-avatars"` |  |
| `OASIS.StorageProviders.AzureStorageOASIS.AvatarDetailContainer` | string | `"oasis-avatar-details"` |  |
| `OASIS.StorageProviders.AzureStorageOASIS.ConnectionString` | string | `""` |  |
| `OASIS.StorageProviders.SQLServerDBOASIS` | section |  |  |
| `OASIS.StorageProviders.SQLServerDBOASIS.ConnectionMode` | string | `"External"` | How this node reaches the provider. External (default) uses the settings as they are. |
| `OASIS.StorageProviders.SQLServerDBOASIS.LocalAddress` | string | `""` | Address used when ConnectionMode is Local. |
| `OASIS.StorageProviders.SQLServerDBOASIS.ConnectionString` | string | `""` |  |
| `OASIS.StorageProviders.OracleDBOASIS` | section |  |  |
| `OASIS.StorageProviders.OracleDBOASIS.ConnectionMode` | string | `"External"` | How this node reaches the provider. External (default) uses the settings as they are. |
| `OASIS.StorageProviders.OracleDBOASIS.LocalAddress` | string | `""` | Address used when ConnectionMode is Local. |
| `OASIS.StorageProviders.OracleDBOASIS.IsVersionControlEnabled` | bool | `false` |  |
| `OASIS.StorageProviders.OracleDBOASIS.ConnectionString` | string | `""` |  |
| `OASIS.StorageProviders.OracleObjectStorageOASIS` | section |  |  |
| `OASIS.StorageProviders.OracleObjectStorageOASIS.ConnectionMode` | string | `"External"` | How this node reaches the provider. External (default) uses the settings as they are. |
| `OASIS.StorageProviders.OracleObjectStorageOASIS.LocalAddress` | string | `""` | Address used when ConnectionMode is Local. |
| `OASIS.StorageProviders.OracleObjectStorageOASIS.ConfigFilePath` | string | `""` |  |
| `OASIS.StorageProviders.OracleObjectStorageOASIS.ProfileName` | string | `"DEFAULT"` |  |
| `OASIS.StorageProviders.OracleObjectStorageOASIS.RegionId` | string | `""` |  |
| `OASIS.StorageProviders.OracleObjectStorageOASIS.NamespaceName` | string | `""` |  |
| `OASIS.StorageProviders.OracleObjectStorageOASIS.BucketName` | string | `""` |  |
| `OASIS.StorageProviders.OracleObjectStorageOASIS.KeyPrefix` | string | `"oasis/"` |  |
| `OASIS.StorageProviders.OracleObjectStorageOASIS.StorageEncryptionKeyEnvironmentVariable` | string | `"OASIS_ORACLE_OBJECT_STORAGE_ENCRYPTION_KEY"` |  |
| `OASIS.StorageProviders.OracleObjectStorageOASIS.IsVersionControlEnabled` | bool | `false` |  |
| `OASIS.StorageProviders.OracleObjectStorageOASIS.ConnectionString` | string | `""` |  |
| `OASIS.StorageProviders.SOLIDOASIS` | section |  | Network Providers |
| `OASIS.StorageProviders.SOLIDOASIS.ConnectionMode` | string | `"External"` | How this node reaches the provider. External (default) uses the settings as they are. |
| `OASIS.StorageProviders.SOLIDOASIS.LocalAddress` | string | `""` | Address used when ConnectionMode is Local. |
| `OASIS.StorageProviders.SOLIDOASIS.EnableCqlRecordKeySets` | bool | `false` | Explicitly enroll bounded canonical resource-key membership. |
| `OASIS.StorageProviders.SOLIDOASIS.IsVersionControlEnabled` | bool | `false` |  |
| `OASIS.StorageProviders.SOLIDOASIS.PodRoot` | string | `""` |  |
| `OASIS.StorageProviders.SOLIDOASIS.NativeImportContainers` | string | `""` | Comma-separated Pod containers, relative to the Pod root, that native data import may read (never under oasis/). |
| `OASIS.StorageProviders.SOLIDOASIS.AuthenticationMode` | string | `"DpopClientCredentials"` | Explicit selection; never infer anonymous access from missing credentials. |
| `OASIS.StorageProviders.SOLIDOASIS.TokenEndpoint` | string | `""` |  |
| `OASIS.StorageProviders.SOLIDOASIS.ClientId` | string | `""` |  |
| `OASIS.StorageProviders.SOLIDOASIS.StorageKeyEnvironmentVariable` | string | `"OASIS_SOLID_STORAGE_KEY"` |  |
| `OASIS.StorageProviders.SOLIDOASIS.ClientSecretEnvironmentVariable` | string | `"OASIS_SOLID_CLIENT_SECRET"` |  |
| `OASIS.StorageProviders.SOLIDOASIS.BearerTokenEnvironmentVariable` | string | `"OASIS_SOLID_BEARER_TOKEN"` |  |
| `OASIS.StorageProviders.SOLIDOASIS.ConnectionString` | string | `""` |  |
| `OASIS.HyperDriveMode` | string | `"Legacy"` | HyperDrive mode switch: "Legacy" or "OASISHyperDrive2" |
| `OASIS.ReplicationRules` | section |  | Enhanced HyperDrive Configuration |
| `OASIS.ReplicationRules.Mode` | string | `"Auto"` |  |
| `OASIS.ReplicationRules.IsEnabled` | bool | `true` |  |
| `OASIS.ReplicationRules.MaxReplicationsPerMonth` | number | `1000` |  |
| `OASIS.ReplicationRules.CostThreshold` | number | `10.0` |  |
| `OASIS.ReplicationRules.FreeProvidersOnly` | bool | `true` |  |
| `OASIS.ReplicationRules.GasFeeThreshold` | number | `0.01` |  |
| `OASIS.ReplicationRules.ReplicationTriggers` | list | `[]` |  |
| `OASIS.ReplicationRules.ProviderRules` | list | `[]` |  |
| `OASIS.ReplicationRules.DataTypeRules` | list | `[]` |  |
| `OASIS.ReplicationRules.ScheduleRules` | list | `[]` |  |
| `OASIS.ReplicationRules.CostOptimization` | section |  |  |
| `OASIS.ReplicationRules.CostOptimization.IsEnabled` | bool | `true` |  |
| `OASIS.ReplicationRules.CostOptimization.MaxCostPerReplication` | number | `0.01` |  |
| `OASIS.ReplicationRules.CostOptimization.MaxCostPerMonth` | number | `10.0` |  |
| `OASIS.ReplicationRules.CostOptimization.PreferredFreeProviders` | list | `[]` |  |
| `OASIS.ReplicationRules.CostOptimization.AvoidHighGasProviders` | bool | `true` |  |
| `OASIS.ReplicationRules.CostOptimization.GasFeeThreshold` | number | `0.01` |  |
| `OASIS.ReplicationRules.CostOptimization.CostAlertThreshold` | number | `5.0` |  |
| `OASIS.ReplicationRules.IntelligentSelection` | section |  |  |
| `OASIS.ReplicationRules.IntelligentSelection.IsEnabled` | bool | `true` |  |
| `OASIS.ReplicationRules.IntelligentSelection.Algorithm` | string | `"Intelligent"` |  |
| `OASIS.ReplicationRules.IntelligentSelection.Weights` | section |  |  |
| `OASIS.ReplicationRules.IntelligentSelection.Weights.Cost` | number | `0.3` |  |
| `OASIS.ReplicationRules.IntelligentSelection.Weights.Performance` | number | `0.3` |  |
| `OASIS.ReplicationRules.IntelligentSelection.Weights.Reliability` | number | `0.2` |  |
| `OASIS.ReplicationRules.IntelligentSelection.Weights.Security` | number | `0.1` |  |
| `OASIS.ReplicationRules.IntelligentSelection.Weights.Geographic` | number | `0.05` |  |
| `OASIS.ReplicationRules.IntelligentSelection.Weights.Availability` | number | `0.05` |  |
| `OASIS.ReplicationRules.IntelligentSelection.LearningEnabled` | bool | `true` |  |
| `OASIS.ReplicationRules.IntelligentSelection.AdaptationSpeed` | string | `"Medium"` |  |
| `OASIS.ReplicationRules.IntelligentSelection.OptimizationGoals` | list | `[]` |  |
| `OASIS.FailoverRules` | section |  |  |
| `OASIS.FailoverRules.Mode` | string | `"Auto"` |  |
| `OASIS.FailoverRules.IsEnabled` | bool | `true` |  |
| `OASIS.FailoverRules.MaxFailoversPerMonth` | number | `100` |  |
| `OASIS.FailoverRules.CostThreshold` | number | `5.0` |  |
| `OASIS.FailoverRules.FreeProvidersOnly` | bool | `true` |  |
| `OASIS.FailoverRules.GasFeeThreshold` | number | `0.01` |  |
| `OASIS.FailoverRules.FailoverTriggers` | list | `[]` |  |
| `OASIS.FailoverRules.ProviderRules` | list | `[]` |  |
| `OASIS.FailoverRules.IntelligentSelection` | section |  |  |
| `OASIS.FailoverRules.IntelligentSelection.IsEnabled` | bool | `true` |  |
| `OASIS.FailoverRules.IntelligentSelection.Algorithm` | string | `"Intelligent"` |  |
| `OASIS.FailoverRules.IntelligentSelection.Weights` | section |  |  |
| `OASIS.FailoverRules.IntelligentSelection.Weights.Cost` | number | `0.3` |  |
| `OASIS.FailoverRules.IntelligentSelection.Weights.Performance` | number | `0.3` |  |
| `OASIS.FailoverRules.IntelligentSelection.Weights.Reliability` | number | `0.2` |  |
| `OASIS.FailoverRules.IntelligentSelection.Weights.Security` | number | `0.1` |  |
| `OASIS.FailoverRules.IntelligentSelection.Weights.Geographic` | number | `0.05` |  |
| `OASIS.FailoverRules.IntelligentSelection.Weights.Availability` | number | `0.05` |  |
| `OASIS.FailoverRules.IntelligentSelection.LearningEnabled` | bool | `true` |  |
| `OASIS.FailoverRules.IntelligentSelection.AdaptationSpeed` | string | `"Medium"` |  |
| `OASIS.FailoverRules.IntelligentSelection.OptimizationGoals` | list | `[]` |  |
| `OASIS.FailoverRules.EscalationRules` | list | `[]` |  |
| `OASIS.SubscriptionConfig` | section |  |  |
| `OASIS.SubscriptionConfig.PlanType` | string | `"Free"` |  |
| `OASIS.SubscriptionConfig.MaxReplicationsPerMonth` | number | `100` |  |
| `OASIS.SubscriptionConfig.MaxFailoversPerMonth` | number | `10` |  |
| `OASIS.SubscriptionConfig.MaxRequestsPerMonth` | number | `1000` | Real, configurable per-month cap for general (non-replication, non-failover) requests, used by OASISHyperDrive.GetQuotaLimit's "Requests" operation type - previously hardcoded to a fixed 1000 with no DNA-configurable field to back it. |
| `OASIS.SubscriptionConfig.MaxStorageGB` | number | `1` |  |
| `OASIS.SubscriptionConfig.PayAsYouGoEnabled` | bool | `false` |  |
| `OASIS.SubscriptionConfig.CostPerReplication` | number | `0.01` |  |
| `OASIS.SubscriptionConfig.CostPerFailover` | number | `0.05` |  |
| `OASIS.SubscriptionConfig.CostPerGB` | number | `0.1` |  |
| `OASIS.SubscriptionConfig.Currency` | string | `"USD"` |  |
| `OASIS.SubscriptionConfig.BillingCycle` | string | `"Monthly"` |  |
| `OASIS.SubscriptionConfig.UsageAlerts` | list | `[]` |  |
| `OASIS.SubscriptionConfig.QuotaNotifications` | list | `[]` |  |
| `OASIS.SubscriptionConfig.Stripe` | section |  | Payment provider config for this subscription tier |
| `OASIS.SubscriptionConfig.Stripe.SecretKey` | string | `""` |  |
| `OASIS.SubscriptionConfig.Stripe.PublishableKey` | string | `""` |  |
| `OASIS.SubscriptionConfig.Stripe.WebhookSecret` | string | `""` |  |
| `OASIS.SubscriptionConfig.Stripe.PriceBronze` | string | `""` |  |
| `OASIS.SubscriptionConfig.Stripe.PriceSilver` | string | `""` |  |
| `OASIS.SubscriptionConfig.Stripe.PriceGold` | string | `""` |  |
| `OASIS.SubscriptionConfig.Stripe.PriceEnterprise` | string | `""` |  |
| `OASIS.SubscriptionConfig.EnforceLocalQuota` | bool | `false` | Enables the legacy process-local HyperDrive quota counter. Disabled by default because this counter has no authenticated subscription identity; hosted runtimes must enforce quotas through the authoritative subscription service instead of sharing one process-wide allowance. |
| `OASIS.SubscriptionConfig.PlatformExposure` | section |  | What happens to a usage reservation whose provider outcome is still unknown. |
| `OASIS.SubscriptionConfig.PlatformExposure.UnknownOutcomeHoldHours` | number | `24` | Hours after the execution lease expired before the hold moves to the platform. |
| `OASIS.SubscriptionConfig.PlatformExposure.MonthlyUserCapPercentOfAiBudget` | number | `25` | Most that can move per user per month, as a percentage of the plan's monthly AI budget. Above it the hold stays and is flagged for an administrator. |
| `OASIS.SubscriptionConfig.PlatformExposure.UnlimitedPlanMonthlyUserCapUsd` | number | `50` | The cap for plans with no monthly AI budget (Enterprise: a budget of 0 means unlimited, so a percentage cannot size it). |
| `OASIS.SubscriptionConfig.PlatformExposure.MonthlyAlertThresholdUsd` | number | `100` | A warning is logged when one month's total platform exposure passes this. |
| `OASIS.SubscriptionConfig.PlatformExposure.ApplyToExistingHolds` | bool | `false` | False: holds authorized before this policy first ran are only reported (dry run), never changed. |
| `OASIS.DataPermissions` | section |  |  |
| `OASIS.DataPermissions.AvatarPermissions` | section |  |  |
| `OASIS.DataPermissions.AvatarPermissions.IsEnabled` | bool | `true` |  |
| `OASIS.DataPermissions.AvatarPermissions.Fields` | list | `[]` |  |
| `OASIS.DataPermissions.AvatarPermissions.DefaultPermission` | string | `"Read"` |  |
| `OASIS.DataPermissions.AvatarPermissions.ProviderOverrides` | section |  |  |
| `OASIS.DataPermissions.HolonPermissions` | section |  |  |
| `OASIS.DataPermissions.HolonPermissions.IsEnabled` | bool | `true` |  |
| `OASIS.DataPermissions.HolonPermissions.HolonTypes` | list | `[]` |  |
| `OASIS.DataPermissions.HolonPermissions.DefaultPermission` | string | `"Read"` |  |
| `OASIS.DataPermissions.HolonPermissions.ProviderOverrides` | section |  |  |
| `OASIS.DataPermissions.ProviderPermissions` | section |  |  |
| `OASIS.DataPermissions.ProviderPermissions.IsEnabled` | bool | `true` |  |
| `OASIS.DataPermissions.ProviderPermissions.Providers` | list | `[]` |  |
| `OASIS.DataPermissions.FieldLevelPermissions` | section |  |  |
| `OASIS.DataPermissions.FieldLevelPermissions.IsEnabled` | bool | `true` |  |
| `OASIS.DataPermissions.FieldLevelPermissions.Rules` | list | `[]` |  |
| `OASIS.DataPermissions.AccessControl` | section |  |  |
| `OASIS.DataPermissions.AccessControl.IsEnabled` | bool | `true` |  |
| `OASIS.DataPermissions.AccessControl.AuthenticationRequired` | bool | `true` |  |
| `OASIS.DataPermissions.AccessControl.AuthorizationLevel` | string | `"Authenticated"` |  |
| `OASIS.DataPermissions.AccessControl.EncryptionLevel` | string | `"Standard"` |  |
| `OASIS.DataPermissions.AccessControl.AuditLogging` | bool | `true` |  |
| `OASIS.DataPermissions.AccessControl.AccessPolicies` | list | `[]` |  |
| `OASIS.IntelligentMode` | section |  |  |
| `OASIS.IntelligentMode.IsEnabled` | bool | `true` |  |
| `OASIS.IntelligentMode.AutoOptimization` | bool | `true` |  |
| `OASIS.IntelligentMode.CostAwareness` | bool | `true` |  |
| `OASIS.IntelligentMode.PerformanceOptimization` | bool | `true` |  |
| `OASIS.IntelligentMode.SecurityOptimization` | bool | `true` |  |
| `OASIS.IntelligentMode.LearningEnabled` | bool | `true` |  |
| `OASIS.IntelligentMode.AdaptationSpeed` | string | `"Medium"` |  |
| `OASIS.IntelligentMode.OptimizationGoals` | list | `[]` |  |
| `OASIS.ONET` | section |  |  |
| `OASIS.ONET.BootstrapServers` | list | `["https://api.web4.oasisomniverse.one"]` | Servers used to bootstrap peer discovery. ONETDiscovery calls GET {server}/api/v1/onet/network/nodes on each entry to retrieve the initial peer list. At least one entry is required for non-LAN deployments. |
| `OASIS.ONET.NetworkType` | string | `"Internal"` | P2P transport layer: "Internal" (Kademlia/mDNS/TCP) or "HoloNET" (Holochain conductor). HoloNET mode requires StorageProviders.HoloOASIS to be configured and a conductor running. |
| `OASIS.ONET.NodeId` | string | `""` | Stable node identifier — SHA-256 of NodePublicKey. Auto-generated on first run if blank. |
| `OASIS.ONET.NodePublicKey` | string | `""` | Base-64 encoded ECDSA-P256 public key for this node. Auto-generated on first run if blank. |
| `OASIS.ONET.NodePrivateKey` | string | `""` | Base-64 encoded ECDSA-P256 private key. Auto-generated on first run if blank. In User DNA this field is encrypted by DPAPI before being written to disk. In System DNA it is protected by the AES key embedded in DNALoader. Never store this in plaintext in source control. |
| `OASIS.ONET.TcpPort` | number | `38470` | TCP port ONETProtocol listens on for peer connections. Default matches the hardcoded constant in ONETProtocol. |
| `OASIS.ONET.EnableMDNS` | bool | `true` | Enable mDNS local-network peer discovery (Internal mode only). |
| `OASIS.ONET.AutoRegisterOnBootstrap` | bool | `false` | Register this node with each bootstrap server on startup via POST /api/v1/onet/nodes/register, supplying NodeId and NodePublicKey so the server can verify future ECDSA-signed requests. |
| `OASIS.ONET.AdvertisedAddress` | string | `""` | Externally reachable host:port of this node's ONET TCP listener, sent (with a proof-of-key signature) when registering with bootstrap servers so peers can connect. Leave empty for nodes that only dial out. |
| `OASIS.ONET.InstanceId` | string | `""` | Stable identifier for this node deployment, used to persist its ONET identity and peers through the storage provider across ephemeral restarts. Falls back to RAILWAY_SERVICE_ID; give each replica its own value when running more than one. The identity is only persisted when OASIS_ONET_STATE_KEY is set. |
| `OASIS.ONET.ONETApiKey` | string | `""` | Shared secret required in the X-ONET-API-Key header for POST /onet/nodes/register. If empty, the check is skipped (open registration). Set a strong random value in production. |
| `OASIS.ONET.EnableHyperDriveSyncHost` | bool | `false` | Starts the authenticated ONET application channel and hosts HyperDrive synchronization on this ONODE. Enable only on nodes whose default provider implements hosted sync and peer bindings. |
| `OASIS.ONET.RemotelyAdvertisedProviderTypes` | list | `[]` | ProviderType names this node is explicitly permitted to advertise for remote ONET routing. A provider is advertised only when it is also registered, activated and healthy. Empty means no provider capabilities are remotely advertised. |
| `OASIS.ONET.CapabilityRegistryNodeIds` | list | `[]` | Authenticated ONET node ids of peer capability registries used for signed-lease gossip. |
| `OASIS.ONET.CapabilityRegistryQuorum` | number | `1` | Minimum peer registry responses required for each reconciliation cycle. |
| `OASIS.ONET.CapabilityRegistryReconciliationSeconds` | number | `30` | Interval between capability-registry reconciliation cycles. |
| `OASIS.OASISSystemAccountId` | string | `""` | The id of the OASIS system account. Boot finds that account by its email and sets this every boot, discarding any value configured here, so leave it empty: a copied id that matches no record is never used. |
| `OASIS.OASISAPIURL` | string | `"https://api.web4.oasisomniverse.one"` |  |
| `OASIS.NetworkId` | string | `"onet01"` |  |
| `OASIS.SettingsLookupHolonId` | string | `"00000000-0000-0000-0000-000000000000"` |  |
| `OASIS.StatsCacheEnabled` | bool | `false` | Stats caching controls |
| `OASIS.StatsCacheTtlSeconds` | number | `45` |  |
| `OASIS.NativeImport` | section |  |  |
| `OASIS.NativeImport.AllowPrivateAddresses` | bool | `false` | Lets native data import connect to loopback, private and link-local addresses. Leave false on any hosted node: a stranger supplying "localhost" would otherwise reach the server's own network. Enable it only on a development machine that imports from local services. |
| `OASIS.NativeImport.SandboxMaximumRecordsPerSource` | number | `500` | Records one import may read per source on the sandbox (). |
| `OASIS.NativeImport.UserMaximumRecordsPerSource` | number | `5000` | Records one import may read per source for a signed-in avatar that is not a Wizard and imports its own database. Wizards are not capped. |
| `OASIS.NativeImport.DefaultPreviewRecords` | number | `5` | Records a preview returns when a request does not say. |
| `OASIS.NativeImport.MaximumPreviewRecords` | number | `20` | The most records a preview may ask for. |
| `OASIS.NativeImport.DefaultPageSize` | number | `200` | Records per page when a request does not say. |
| `OASIS.NativeImport.DefaultMaximumRecordsPerSource` | number | `10000` | Records per source one import reads when a request does not say. |
| `OASIS.NativeImport.MaximumPageSize` | number | `1000` | Records per page a reader is asked for. |
| `OASIS.NativeImport.ConnectTimeoutSeconds` | number | `10` | Seconds a reader waits to open a connection to a caller's system. |
| `OASIS.NativeImport.ReadTimeoutSeconds` | number | `30` | Seconds a single read from a caller's system may take. |
| `OASIS.NativeImport.DnsTimeoutSeconds` | number | `5` | Seconds a host name may take to resolve before it is refused. |
| `OASIS.NativeImport.MaximumSqliteUploadMegabytes` | number | `8` | Largest SQLite file a caller may upload, in megabytes. |
| `OASIS.NativeImport.MaximumSolanaAccountsPerProgram` | number | `10000` | Most accounts one Solana program may own for an import to proceed; more is refused rather than partly imported. |
| `OASIS.NativeImport.SolanaSnapshotSeconds` | number | `60` | Seconds one Solana getProgramAccounts snapshot is reused so every page of an import is consistent. |
| `OASIS.NativeImport.MaximumIpfsListingMegabytes` | number | `4` | Largest IPFS directory listing read from a node, in megabytes. |
| `OASIS.NativeImport.MaximumSolidResourceMegabytes` | number | `1` | Largest SOLID resource read, in megabytes. |
| `OASIS.NativeImport.MaximumNeo4jDiscoveredLabels` | number | `200` | Most node labels listed when a Neo4j connection does not name them. |
| `OASIS.NativeImport.ConnectionEncryptionKey` | string | `""` | Secret that encrypts connections an avatar saves for later imports (AES-256-GCM). Leave empty to refuse saving connections; set a long random value on any node that offers them. |
| `OASIS.NativeImport.MaximumSavedConnectionsPerAvatar` | number | `10` | Most connections one avatar may save. |
| `OASIS.Cql` | section |  |  |
| `OASIS.Cql.SharedReads` | bool | `true` | Queries also return holons whose owner granted the caller (or a group they are in, or everyone) read. Off: queries return only the caller's own and public holons, as before. |
| `OASIS.Cql.InheritedReads` | bool | `true` | Also return holons below one that granted read to everything beneath it. Used only on a provider that can walk up the parent chain natively (MongoDBOASIS, SQLLiteDBOASIS and Neo4jOASIS); other providers keep the plain shared rule. |
| `OASIS.Cql.GroupCacheSeconds` | number | `15` | Seconds a caller's group list is reused between queries; group membership changes take effect within this time. |
| `OASIS.Sandbox` | section |  |  |
| `OASIS.Sandbox.Sidecars` | section |  | How the container runs the sandbox source sidecars. Read by Docker/host-sandbox-ondemand.cjs. |
| `OASIS.Sandbox.Sidecars.OnDemand` | bool | `false` | Start each sidecar when its source is first used and stop it when idle, instead of running all of them all the time. |
| `OASIS.Sandbox.Sidecars.IdleMinutes` | number | `10` | Minutes without a request before a sidecar is stopped. At least 2. |
| `OASIS.Sandbox.Sidecars.AlwaysOn` | string | `""` | Comma-separated source providers whose sidecars always run, for example during a live demo. |
| `OASIS.Sandbox.Sidecars.IPFS` | bool | `false` | Runs the sandbox IPFS (Kubo) node. The environment variable OASIS_SANDBOX_IPFS (true or false), when set, overrides this. |
| `OASIS.Sandbox.Sidecars.Solid` | bool | `false` | Runs the sandbox Solid community server. The environment variable OASIS_SANDBOX_SOLID (true or false), when set, overrides this. |
| `OASIS.Sandbox.Sidecars.PouchDB` | bool | `false` | Runs the sandbox PouchDB source. The environment variable OASIS_SANDBOX_POUCHDB (true or false), when set, overrides this. |
| `OASIS.Sandbox.Sidecars.OrbitDB` | bool | `false` | Runs the sandbox OrbitDB source. The environment variable OASIS_SANDBOX_ORBITDB (true or false), when set, overrides this. |
| `OASIS.Sandbox.Sidecars.Gun` | bool | `false` | Runs the sandbox Gun relay. The environment variable OASIS_SANDBOX_GUN (true or false), when set, overrides this. |
| `OASIS.Sandbox.Sidecars.Waku` | bool | `false` | Runs the sandbox Waku (Logos Delivery) node. The environment variable OASIS_SANDBOX_WAKU (true or false), when set, overrides this. |
| `OASIS.Sandbox.Sidecars.DuckDB` | bool | `false` | Runs the sandbox DuckDB source. The environment variable OASIS_SANDBOX_DUCKDB (true or false), when set, overrides this. |
| `OASIS.Sandbox.Sidecars.NATS` | bool | `false` | Runs the sandbox NATS server. The environment variable OASIS_SANDBOX_NATS (true or false), when set, overrides this. |
| `OASIS.Sandbox.Sidecars.Dapr` | bool | `false` | Runs the sandbox Dapr sidecar. The environment variable OASIS_SANDBOX_DAPR (true or false), when set, overrides this. |
| `OASIS.Sandbox.Sidecars.OpenVINO` | bool | `false` | Runs the sandbox OpenVINO model server. The environment variable OASIS_SANDBOX_OPENVINO (true or false), when set, overrides this. |
| `OASIS.Sandbox.Sidecars.HoloNET` | bool | `false` | Runs the sandbox HoloNET sandbox (it uses WEB4's own Holochain conductor and needs OnDemand). The environment variable OASIS_SANDBOX_HOLONET (true or false), when set, overrides this. |
| `OASIS.Sandbox.EnableDevelopmentWeb4Preview` | bool | `false` | Allows the fixed Development WEB4 website origin to use browser session cookies on a Development server. |
| `OASIS.Sandbox.Enabled` | bool | `false` | Turns the sandbox endpoints and the demo avatar cleanup on. Only the sandbox deployment sets this. |
| `OASIS.Sandbox.Providers` | string | `"MongoDBOASIS, SQLLiteDBOASIS, Neo4jOASIS"` | The providers a demo avatar's HyperDrive settings route across, comma-separated. |
| `OASIS.Sandbox.DemoAvatarUsernamePrefix` | string | `"sandbox-"` | Demo avatars are named &lt;prefix&gt;&lt;random hex&gt;. Cleanup only ever removes an avatar with this prefix AND the email domain below. |
| `OASIS.Sandbox.DemoAvatarEmailDomain` | string | `"sandbox.oasisomniverse.one"` | Demo avatars get the email &lt;username&gt;@&lt;domain&gt;. |
| `OASIS.Sandbox.DemoAvatarRetentionMinutes` | number | `1440` | Minutes after creation that a demo avatar and everything it owns is removed. |
| `OASIS.Sandbox.CleanupIntervalMinutes` | number | `15` | Minutes between cleanup sweeps. |
| `OASIS.Sandbox.CleanupInitialDelayMinutes` | number | `1` | Minutes after start-up before the first cleanup sweep. |
| `OASIS.Sandbox.MaximumAvatarsRemovedPerSweep` | number | `50` | Most demo avatars one sweep removes, oldest first. |
| `OASIS.Sandbox.ProviderOfflineDefaultSeconds` | number | `60` | Seconds a visitor's provider stays offline when the request does not say. |
| `OASIS.Sandbox.ProviderOfflineMinimumSeconds` | number | `5` | Shortest and longest time a visitor may take a provider offline for, in seconds, so a demo can never leave one down. |
| `OASIS.Sandbox.ProviderOfflineMaximumSeconds` | number | `120` |  |
| `OASIS.Sandbox.DemoNeo4jLabel` | string | `"ShopLoyaltyMember"` | The Neo4j label of the demo shop's loyalty members. It must also be listed in Neo4jOASIS.NativeImportLabels for the demo to be readable. |
| `OASIS.Sandbox.MaximumSessionsPerAddressPerHour` | number | `20` | Demo avatars one address may create per hour. |
| `OASIS.Sandbox.MaximumSessionsPerDay` | number | `1000` | Demo avatars the whole sandbox may create per 24 hours. |
| `OASIS.AccessLog` | section |  | Opt-in record of who read a holon (ids only). Off by default. |
| `OASIS.AccessLog.Enabled` | bool | `false` | Master switch. Default false: no recording, no queue, no writes, no overhead. |
| `OASIS.AccessLog.Apps` | list | `[]` | App ids (X-OASIS-App-Id header) to record. Empty = every app, once Enabled. |
| `OASIS.AccessLog.HolonTypes` | list | `[]` | Holon types to record (e.g. "Holon", a custom type name). Empty = all types. |
| `OASIS.AccessLog.Operations` | list | `[]` | Operations to record: LoadHolon, LoadHolonsForParent, LoadAllHolons, LoadHolonsByMetaData, LoadHolonByMetaData, Search. Empty = all read operations. |
| `OASIS.AccessLog.CaptureIp` | bool | `false` | Also store the caller's IP address. Off by default (personal data). |
| `OASIS.AccessLog.RetentionDays` | number | `365` | Events older than this are removed automatically (Mongo TTL index). 0 = keep forever (storage grows without limit). |
| `OASIS.AccessLog.QueueCapacity` | number | `10000` | Most events held in memory waiting to be written. When full new events are dropped and counted, never blocking a read. |
| `OASIS.AccessLog.FlushIntervalSeconds` | number | `5` | Seconds between background writes of the queue. |
| `OASIS.AccessLog.BatchSize` | number | `500` | Most events written per batch. |
| `OASIS.AccessLog.MaxHolonIdsPerEvent` | number | `200` | A bulk read stores ONE event listing at most this many holon ids (plus the total count). |
| `OASIS.Web6` | section |  |  |
| `OASIS.Web6.OllamaBaseUrl` | string | `""` |  |
| `OASIS.Web6.OllamaFreeModel` | string | `""` |  |
| `OASIS.Web6.DefaultProvider` | string | `"Auto"` | Default AIProviderType (e.g. "Auto", "OpenAI", "Anthropic", "OpenServ") used by /v1/complete when CompletionRequest.Provider is "auto" or not set. |
| `OASIS.Web6.DefaultOpenServModel` | string | `"gpt-5.4"` | Default model id used when CompletionRequest.Model is "auto" or not set and the resolved provider is OpenServ. |
| `OASIS.Web6.DefaultRoutingPriority` | string | `"cost"` | Routing priority used by AIProviderManager.ResolveProviderCandidates when Provider is "auto" and Routing.Priority is not set on the request: "quality", "latency", or "cost" (default). |
| `OASIS.Web6.DefaultRoutingFallbackEnabled` | bool | `true` | When true, AIProviderManager.CompleteAsync fails over to the next configured provider candidate on error (overridable per-request via CompletionRequest.Routing.Fallback). |
| `OASIS.Web6.OpenServ` | section |  |  |
| `OASIS.Web6.OpenServ.BaseUrl` | string | `"https://inference-api.openserv.ai/v1/chat/completions"` | The OpenAI-compatible chat/completions base URL for the SERV inference gateway. |
| `OASIS.Web6.OpenServ.DefaultModel` | string | `"gpt-5.4"` | Default model id used when none is specified on the request (kept in sync with OpenServCatalog.DefaultModel in NextGenSoftware.OASIS.Web6.Core). |
| `OASIS.Web6.OpenServ.AvailableModels` | list | `["gpt-5.5", "gpt-5.4", "gpt-5.4-mini", "gpt-5.4-nano", "o...` | The full list of model ids in the SERV catalog. Mirrors NextGenSoftware.OASIS.Web6.Core.Models.OpenServCatalog.Models and the OASIS IDE's OPENSERV_MODELS list - kept here too so the catalog is configurable/overridable per deployment without a code change. |
| `OASIS.Web6.FAHRN` | section |  |  |
| `OASIS.Web6.FAHRN.EMAAlpha` | number | `0.2` | The smoothing factor for the Exponential Moving Average used to update agent scores after every dispatch outcome (mirrors FAHRNManager.EMAAlpha). 0-1, higher reacts faster to recent outcomes. |
| `OASIS.Web6.FAHRN.DefaultDispatchMode` | string | `"Serial"` | Default DispatchMode ("Serial", "Parallel", or "Decomposed") used when a DispatchRequest does not specify one. |
| `OASIS.Web6.FAHRN.AutoSeedOpenServAgentsOnStartup` | bool | `true` | When true, the WEB6 host automatically calls FAHRNManager.SeedDefaultOpenServAgentsAsync() once at startup so the reasoning network has agents to score/dispatch against without a manual seed call. |
| `OASIS.Web6.FAHRN.MaxDecomposedSubProblems` | number | `3` | Maximum number of agents considered "leads" in Decomposed dispatch mode (mirrors the Take(3) used in FAHRNManager.DispatchDecomposedAsync). |
| `OASIS.Web6.FAHRN.DefaultMaxTotalTokens` | null | `null` | Global default token ceiling for a full dispatch run (null = unlimited). Per-request MaxTotalTokens takes priority. |
| `OASIS.Web6.FAHRN.DefaultMaxCostUsd` | null | `null` | Global default USD cost ceiling for a full dispatch run (null = unlimited). Per-request MaxCostUsd takes priority. |
| `OASIS.Web6.FAHRN.DefaultMaxTokensPerAgent` | null | `null` | Global default token ceiling per individual agent call (null = unlimited). Per-request MaxTokensPerAgent takes priority. |
| `OASIS.Web6.HolonicBraid` | section |  |  |
| `OASIS.Web6.HolonicBraid.AutoPersistWinningPlan` | bool | `true` | When true, a winning dispatch's Mermaid plan is persisted as the shared graph for its task type if none exists yet (mirrors the behaviour in FAHRNManager.DispatchAsync). |
| `OASIS.Web6.HolonicMemory` | section |  |  |
| `OASIS.Web6.HolonicMemory.DefaultRetentionPolicy` | string | `"Default"` | Default RetentionPolicy applied to newly-created HolonicMemory holons when none is specified. |
| `OASIS.Web6.HolonicMemory.RecordDispatchOutcomes` | bool | `true` | When true, FAHRNManager.DispatchAsync records a session memory item for every dispatch outcome (mirrors RecordSessionMemoryAsync). |
| `OASIS.Web6.PreferOpenServ` | bool | `false` | When true and CompletionRequest.Provider is "auto", route through the OpenServ SERV gateway instead of calling providers directly. OpenServ reaches OpenAI, Anthropic, Google, xAI, Qwen and DeepSeek behind a single SERV_API_KEY / ApiKeys.OpenServ. Overridable per-request via CompletionRequest.Routing.UseOpenServ. |
| `OASIS.Web6.EnableFAHRN` | bool | `false` | When true, /v1/complete automatically runs the FAHRN reasoning-network dispatch step before calling the AI provider, injecting the returned Mermaid execution plan into the system context. This improves multi-step reasoning at the cost of extra latency. Overridable per-request via CompletionRequest.UseFAHRN. |
| `OASIS.Web6.EnableHolonicBraid` | bool | `false` | When true, /v1/complete fetches the shared Holonic BRAID reasoning graph for the request's task type and injects it into the system context before calling the provider. Reasoning patterns compound globally across all users. Overridable per-request via CompletionRequest.UseHolonicBraid. |
| `OASIS.Web6.ApiKeys` | section |  | AI provider API keys. Environment variables always take priority (OPENAI_API_KEY, ANTHROPIC_API_KEY, etc.) and override these values at runtime. Set keys here for local development so you don't need to configure environment variables on your machine. Leave blank in production and use environment variables instead. |
| `OASIS.Web6.ApiKeys.OpenAI` | string | `""` |  |
| `OASIS.Web6.ApiKeys.Anthropic` | string | `""` |  |
| `OASIS.Web6.ApiKeys.GeminiFree` | string | `""` |  |
| `OASIS.Web6.ApiKeys.OpenRouter` | string | `""` |  |
| `OASIS.Web6.ApiKeys.Gemini` | string | `""` |  |
| `OASIS.Web6.ApiKeys.Groq` | string | `""` |  |
| `OASIS.Web6.ApiKeys.Mistral` | string | `""` |  |
| `OASIS.Web6.ApiKeys.Cohere` | string | `""` |  |
| `OASIS.Web6.ApiKeys.XAI` | string | `""` |  |
| `OASIS.Web6.ApiKeys.DeepSeek` | string | `""` |  |
| `OASIS.Web6.ApiKeys.HuggingFace` | string | `""` |  |
| `OASIS.Web6.ApiKeys.AzureOpenAI` | string | `""` |  |
| `OASIS.Web6.ApiKeys.StabilityAI` | string | `""` |  |
| `OASIS.Web6.ApiKeys.OpenServ` | string | `""` | OpenServ SERV gateway key — reaches OpenAI, Anthropic, Google, xAI, Qwen, DeepSeek behind one key. |
| `OASIS.Web6.ApiKeys.LeelaAI` | string | `""` | Leela AI API key. Env var LEELA_API_KEY takes priority. |
| `OASIS.Web6.LeelaAI` | section |  |  |
| `OASIS.Web6.LeelaAI.BaseUrl` | string | `"https://namozyqyvwf62hqxpzujt7e5hq0njhge.lambda-url.eu-w...` | Leela AI Lambda endpoint. Env var LEELA_BASE_URL takes priority. |
| `OASIS.Web6.Web4BaseUrl` | string | `"https://api.oasisomniverse.one"` | Base URL for Web4 API — used by avatar context injection and StarnetContextManager. Env var WEB4_API_BASE_URL takes priority. |
| `OASIS.Web6.Web5BaseUrl` | string | `"https://api.star.oasisomniverse.one"` | Base URL for Web5 API — used by avatar context injection and StarnetContextManager. Env var WEB5_API_BASE_URL takes priority. |
| `OASIS.Web6.InjectAvatarContext` | bool | `false` | When true, inject avatar context (Web4 karma + Web5 quests) into every completion request that has an AvatarId set. Overridable per-request via CompletionRequest.InjectAvatarContext. |
| `OASIS.Web6.SelfRegisterAsOrchestrator` | bool | `true` | When true, Web6 registers itself as an MCP orchestrator in its own registry on startup so FAHRN agents can call back into any OASIS tool. |
| `OASIS.Web6.DefaultMonthlyBudgetUSD` | number | `0.0` | Per-avatar monthly USD spend limit. 0 = no limit. CompletionController returns 429 when exceeded. |
| `OASIS.Web6.DefaultDailyTokenLimit` | number | `0` | Per-avatar daily token limit (prompt + completion). 0 = no limit. |
| `OASIS.Web6.Cache` | section |  | Settings for the semantic response cache (Priority 13). |
| `OASIS.Web6.Cache.DefaultTtlSeconds` | number | `3600` | Default TTL in seconds for cached completions (0 = disabled globally). Overridable per-request via CompletionRequest.CacheTtlSeconds. |
| `OASIS.Web6.Cache.SimilarityThreshold` | number | `0.95` | Cosine similarity threshold (0–1) above which a cached response is returned. Overridable per-request via CompletionRequest.CacheSimilarityThreshold. |
| `OASIS.Web6.Cache.MaxEntries` | number | `1000` | Maximum number of cached entries to keep in memory (LRU eviction when exceeded). |
| `OASIS.OfflineSessionGrants` | section |  |  |
| `OASIS.OfflineSessionGrants.Enabled` | bool | `false` | Enables authenticated issuance of signed, device-bound Edge Runtime offline grants. |
| `OASIS.OfflineSessionGrants.SigningPrivateKeyEnvironmentVariable` | string | `"OASIS_OFFLINE_GRANT_SIGNING_PRIVATE_KEY"` | Name of the environment variable containing the base64 PKCS#8 ECDSA P-256 private key. The private key is never stored in OASISDNA. |
| `OASIS.OfflineSessionGrants.SigningPublicKeyEnvironmentVariable` | string | `""` | Optional environment variable containing the base64 SubjectPublicKeyInfo. Use this to pin a different signing identity per deployment environment. |
| `OASIS.OfflineSessionGrants.SigningPublicKey` | string | `""` | Base64 SubjectPublicKeyInfo for the signing key, pinned into Edge client release configuration. |
| `OASIS.OfflineSessionGrants.MaximumLifetimeMinutes` | number | `1440` | Maximum grant lifetime. Requested lifetimes must be positive and are capped at this value. |
| `OASIS.OfflineSessionGrants.AllowedScopes` | list | `[]` | Exact scopes this ONODE is authorized to issue. Empty means no scopes can be issued. |
| `OASIS.MessagingPush` | section |  |  |
| `OASIS.MessagingPush.Enabled` | bool | `false` | Turns push sending and subscription registration on. Off by default: with no VAPID keys nothing can be sent. |
| `OASIS.MessagingPush.VapidSubject` | string | `""` | VAPID contact, a mailto: or https URL the push services can reach the operator on. |
| `OASIS.MessagingPush.VapidPublicKey` | string | `""` | VAPID public key (base64url, uncompressed P-256 point). Shown to apps by GET api/messaging/push-subscriptions/vapid-public-key. |
| `OASIS.MessagingPush.VapidPrivateKey` | string | `""` | VAPID private key (base64url). Set only in the live DNA (Railway OASIS_DNA_JSON); keep it empty in every file in Git. |
| `OASIS.MessagingPush.MaximumSubscriptionsPerAvatar` | number | `20` | Most subscriptions (browsers/devices) one avatar can register. Registering past the limit is refused. |
| `OASIS.MessagingPush.TimeToLiveSeconds` | number | `86400` | How long a push service keeps an undelivered push before dropping it. |
| `OASIS.MessagingPush.AllowedEndpointHostSuffixes` | list | `["fcm.googleapis.com", "push.services.mozilla.com", "push...` | Push services this ONODE will send to. A subscription's endpoint is a URL the avatar supplies and the server calls, so only https hosts equal to, or under, one of these names are accepted (Chrome, Firefox, Safari, Edge by default). |
| `OASIS.OASISHyperDriveConfig` | section |  |  |
| `OASIS.OASISHyperDriveConfig.IsEnabled` | bool | `true` |  |
| `OASIS.OASISHyperDriveConfig.OfflineSyncEnabled` | bool | `true` | Enables the client/Edge durable local store and automatic hosted synchronization. This is enabled by default. When disabled, clients use their explicitly supported remote-only execution path and cannot promise offline continuity. Disabling must be rejected while durable operations are still pending. |
| `OASIS.OASISHyperDriveConfig.EnableHostedSync` | bool | `false` | Enables the durable hosted synchronization API and provider fan-out worker. When enabled, startup requires the default provider to implement the complete hosted sync contracts. |
| `OASIS.OASISHyperDriveConfig.EnableSyncHistoryCompaction` | bool | `true` | Runs retention-watermark compaction for the hosted durable change feed. |
| `OASIS.OASISHyperDriveConfig.SyncHistoryCompactionIntervalMinutes` | number | `60` |  |
| `OASIS.OASISHyperDriveConfig.InactiveSyncDeviceRetentionDays` | number | `30` | Devices unseen for this many days no longer hold back the retention watermark. |
| `OASIS.OASISHyperDriveConfig.DefaultStrategy` | string | `"Auto"` |  |
| `OASIS.OASISHyperDriveConfig.AutoFailoverEnabled` | bool | `true` |  |
| `OASIS.OASISHyperDriveConfig.AutoReplicationEnabled` | bool | `true` |  |
| `OASIS.OASISHyperDriveConfig.AutoLoadBalancingEnabled` | bool | `true` |  |
| `OASIS.OASISHyperDriveConfig.MaxRetryAttempts` | number | `3` |  |
| `OASIS.OASISHyperDriveConfig.RequestTimeoutMs` | number | `5000` |  |
| `OASIS.OASISHyperDriveConfig.HealthCheckIntervalMs` | number | `30000` |  |
| `OASIS.OASISHyperDriveConfig.MaxConcurrentRequests` | number | `100` |  |
| `OASIS.OASISHyperDriveConfig.PerformanceWeight` | number | `0.4` |  |
| `OASIS.OASISHyperDriveConfig.CostWeight` | number | `0.3` |  |
| `OASIS.OASISHyperDriveConfig.GeographicWeight` | number | `0.2` |  |
| `OASIS.OASISHyperDriveConfig.AvailabilityWeight` | number | `0.1` |  |
| `OASIS.OASISHyperDriveConfig.LatencyWeight` | number | `0.5` |  |
| `OASIS.OASISHyperDriveConfig.ThroughputWeight` | number | `0.3` |  |
| `OASIS.OASISHyperDriveConfig.ReliabilityWeight` | number | `0.2` |  |
| `OASIS.OASISHyperDriveConfig.MaxLatencyThresholdMs` | number | `200` |  |
| `OASIS.OASISHyperDriveConfig.MaxErrorRateThreshold` | number | `0.05` |  |
| `OASIS.OASISHyperDriveConfig.MinUptimeThreshold` | number | `99.0` |  |
| `OASIS.OASISHyperDriveConfig.EnabledProviders` | list | `[]` |  |
| `OASIS.OASISHyperDriveConfig.AutoFailoverProviders` | list | `[]` |  |
| `OASIS.OASISHyperDriveConfig.AutoReplicationProviders` | list | `[]` |  |
| `OASIS.OASISHyperDriveConfig.LoadBalancingProviders` | list | `[]` |  |
| `OASIS.OASISHyperDriveConfig.ProviderConfigs` | section |  |  |
| `OASIS.OASISHyperDriveConfig.ProviderConfigs.MongoDBOASIS` | section |  |  |
| `OASIS.OASISHyperDriveConfig.ProviderConfigs.MongoDBOASIS.ProviderType` | string | `"MongoDBOASIS"` |  |
| `OASIS.OASISHyperDriveConfig.ProviderConfigs.MongoDBOASIS.IsEnabled` | bool | `true` |  |
| `OASIS.OASISHyperDriveConfig.ProviderConfigs.MongoDBOASIS.Weight` | number | `80` |  |
| `OASIS.OASISHyperDriveConfig.ProviderConfigs.MongoDBOASIS.TimeoutMs` | number | `5000` |  |
| `OASIS.OASISHyperDriveConfig.ProviderConfigs.MongoDBOASIS.MaxConnections` | number | `100` |  |
| `OASIS.OASISHyperDriveConfig.ProviderConfigs.MongoDBOASIS.ErrorThreshold` | number | `0.05` |  |
| `OASIS.OASISHyperDriveConfig.ProviderConfigs.MongoDBOASIS.MinUptime` | number | `99` |  |
| `OASIS.OASISHyperDriveConfig.ProviderConfigs.MongoDBOASIS.MaxLatencyMs` | number | `200` |  |
| `OASIS.OASISHyperDriveConfig.ProviderConfigs.MongoDBOASIS.Endpoint` | null | `null` |  |
| `OASIS.OASISHyperDriveConfig.ProviderConfigs.MongoDBOASIS.ApiKey` | null | `null` |  |
| `OASIS.OASISHyperDriveConfig.ProviderConfigs.MongoDBOASIS.SecretKey` | null | `null` |  |
| `OASIS.OASISHyperDriveConfig.ProviderConfigs.MongoDBOASIS.CustomSettings` | section |  |  |
| `OASIS.OASISHyperDriveConfig.ProviderConfigs.SQLLiteDBOASIS` | section |  |  |
| `OASIS.OASISHyperDriveConfig.ProviderConfigs.SQLLiteDBOASIS.ProviderType` | string | `"SQLLiteDBOASIS"` |  |
| `OASIS.OASISHyperDriveConfig.ProviderConfigs.SQLLiteDBOASIS.IsEnabled` | bool | `true` |  |
| `OASIS.OASISHyperDriveConfig.ProviderConfigs.SQLLiteDBOASIS.Weight` | number | `90` |  |
| `OASIS.OASISHyperDriveConfig.ProviderConfigs.SQLLiteDBOASIS.TimeoutMs` | number | `3000` |  |
| `OASIS.OASISHyperDriveConfig.ProviderConfigs.SQLLiteDBOASIS.MaxConnections` | number | `50` |  |
| `OASIS.OASISHyperDriveConfig.ProviderConfigs.SQLLiteDBOASIS.ErrorThreshold` | number | `0.02` |  |
| `OASIS.OASISHyperDriveConfig.ProviderConfigs.SQLLiteDBOASIS.MinUptime` | number | `99.5` |  |
| `OASIS.OASISHyperDriveConfig.ProviderConfigs.SQLLiteDBOASIS.MaxLatencyMs` | number | `100` |  |
| `OASIS.OASISHyperDriveConfig.ProviderConfigs.SQLLiteDBOASIS.Endpoint` | null | `null` |  |
| `OASIS.OASISHyperDriveConfig.ProviderConfigs.SQLLiteDBOASIS.ApiKey` | null | `null` |  |
| `OASIS.OASISHyperDriveConfig.ProviderConfigs.SQLLiteDBOASIS.SecretKey` | null | `null` |  |
| `OASIS.OASISHyperDriveConfig.ProviderConfigs.SQLLiteDBOASIS.CustomSettings` | section |  |  |
| `OASIS.OASISHyperDriveConfig.ProviderConfigs.EthereumOASIS` | section |  |  |
| `OASIS.OASISHyperDriveConfig.ProviderConfigs.EthereumOASIS.ProviderType` | string | `"EthereumOASIS"` |  |
| `OASIS.OASISHyperDriveConfig.ProviderConfigs.EthereumOASIS.IsEnabled` | bool | `true` |  |
| `OASIS.OASISHyperDriveConfig.ProviderConfigs.EthereumOASIS.Weight` | number | `70` |  |
| `OASIS.OASISHyperDriveConfig.ProviderConfigs.EthereumOASIS.TimeoutMs` | number | `10000` |  |
| `OASIS.OASISHyperDriveConfig.ProviderConfigs.EthereumOASIS.MaxConnections` | number | `20` |  |
| `OASIS.OASISHyperDriveConfig.ProviderConfigs.EthereumOASIS.ErrorThreshold` | number | `0.1` |  |
| `OASIS.OASISHyperDriveConfig.ProviderConfigs.EthereumOASIS.MinUptime` | number | `95` |  |
| `OASIS.OASISHyperDriveConfig.ProviderConfigs.EthereumOASIS.MaxLatencyMs` | number | `1000` |  |
| `OASIS.OASISHyperDriveConfig.ProviderConfigs.EthereumOASIS.Endpoint` | null | `null` |  |
| `OASIS.OASISHyperDriveConfig.ProviderConfigs.EthereumOASIS.ApiKey` | null | `null` |  |
| `OASIS.OASISHyperDriveConfig.ProviderConfigs.EthereumOASIS.SecretKey` | null | `null` |  |
| `OASIS.OASISHyperDriveConfig.ProviderConfigs.EthereumOASIS.CustomSettings` | section |  |  |
| `OASIS.OASISHyperDriveConfig.ProviderConfigs.IPFSOASIS` | section |  |  |
| `OASIS.OASISHyperDriveConfig.ProviderConfigs.IPFSOASIS.ProviderType` | string | `"IPFSOASIS"` |  |
| `OASIS.OASISHyperDriveConfig.ProviderConfigs.IPFSOASIS.IsEnabled` | bool | `true` |  |
| `OASIS.OASISHyperDriveConfig.ProviderConfigs.IPFSOASIS.Weight` | number | `75` |  |
| `OASIS.OASISHyperDriveConfig.ProviderConfigs.IPFSOASIS.TimeoutMs` | number | `8000` |  |
| `OASIS.OASISHyperDriveConfig.ProviderConfigs.IPFSOASIS.MaxConnections` | number | `30` |  |
| `OASIS.OASISHyperDriveConfig.ProviderConfigs.IPFSOASIS.ErrorThreshold` | number | `0.08` |  |
| `OASIS.OASISHyperDriveConfig.ProviderConfigs.IPFSOASIS.MinUptime` | number | `97` |  |
| `OASIS.OASISHyperDriveConfig.ProviderConfigs.IPFSOASIS.MaxLatencyMs` | number | `500` |  |
| `OASIS.OASISHyperDriveConfig.ProviderConfigs.IPFSOASIS.Endpoint` | null | `null` |  |
| `OASIS.OASISHyperDriveConfig.ProviderConfigs.IPFSOASIS.ApiKey` | null | `null` |  |
| `OASIS.OASISHyperDriveConfig.ProviderConfigs.IPFSOASIS.SecretKey` | null | `null` |  |
| `OASIS.OASISHyperDriveConfig.ProviderConfigs.IPFSOASIS.CustomSettings` | section |  |  |
| `OASIS.OASISHyperDriveConfig.GeographicConfig` | section |  |  |
| `OASIS.OASISHyperDriveConfig.GeographicConfig.IsEnabled` | bool | `true` |  |
| `OASIS.OASISHyperDriveConfig.GeographicConfig.DefaultRegion` | string | `"Global"` |  |
| `OASIS.OASISHyperDriveConfig.GeographicConfig.UserLocation` | string | `"Unknown"` |  |
| `OASIS.OASISHyperDriveConfig.GeographicConfig.MaxDistanceKm` | number | `500.0` |  |
| `OASIS.OASISHyperDriveConfig.GeographicConfig.MaxNetworkHops` | number | `10` |  |
| `OASIS.OASISHyperDriveConfig.GeographicConfig.MaxLatencyMs` | number | `200` |  |
| `OASIS.OASISHyperDriveConfig.GeographicConfig.Regions` | section |  |  |
| `OASIS.OASISHyperDriveConfig.GeographicConfig.Regions.US-East` | section |  |  |
| `OASIS.OASISHyperDriveConfig.GeographicConfig.Regions.US-East.Name` | string | `"US-East"` |  |
| `OASIS.OASISHyperDriveConfig.GeographicConfig.Regions.US-East.Country` | string | `"United States"` |  |
| `OASIS.OASISHyperDriveConfig.GeographicConfig.Regions.US-East.City` | string | `"New York"` |  |
| `OASIS.OASISHyperDriveConfig.GeographicConfig.Regions.US-East.Latitude` | number | `40.7128` |  |
| `OASIS.OASISHyperDriveConfig.GeographicConfig.Regions.US-East.Longitude` | number | `-74.006` |  |
| `OASIS.OASISHyperDriveConfig.GeographicConfig.Regions.US-East.TimeZone` | string | `"EST"` |  |
| `OASIS.OASISHyperDriveConfig.GeographicConfig.Regions.US-East.MaxLatencyMs` | number | `100` |  |
| `OASIS.OASISHyperDriveConfig.GeographicConfig.Regions.US-East.MaxNetworkHops` | number | `5` |  |
| `OASIS.OASISHyperDriveConfig.GeographicConfig.Regions.US-West` | section |  |  |
| `OASIS.OASISHyperDriveConfig.GeographicConfig.Regions.US-West.Name` | string | `"US-West"` |  |
| `OASIS.OASISHyperDriveConfig.GeographicConfig.Regions.US-West.Country` | string | `"United States"` |  |
| `OASIS.OASISHyperDriveConfig.GeographicConfig.Regions.US-West.City` | string | `"San Francisco"` |  |
| `OASIS.OASISHyperDriveConfig.GeographicConfig.Regions.US-West.Latitude` | number | `37.7749` |  |
| `OASIS.OASISHyperDriveConfig.GeographicConfig.Regions.US-West.Longitude` | number | `-122.4194` |  |
| `OASIS.OASISHyperDriveConfig.GeographicConfig.Regions.US-West.TimeZone` | string | `"PST"` |  |
| `OASIS.OASISHyperDriveConfig.GeographicConfig.Regions.US-West.MaxLatencyMs` | number | `100` |  |
| `OASIS.OASISHyperDriveConfig.GeographicConfig.Regions.US-West.MaxNetworkHops` | number | `5` |  |
| `OASIS.OASISHyperDriveConfig.GeographicConfig.Regions.Europe` | section |  |  |
| `OASIS.OASISHyperDriveConfig.GeographicConfig.Regions.Europe.Name` | string | `"Europe"` |  |
| `OASIS.OASISHyperDriveConfig.GeographicConfig.Regions.Europe.Country` | string | `"United Kingdom"` |  |
| `OASIS.OASISHyperDriveConfig.GeographicConfig.Regions.Europe.City` | string | `"London"` |  |
| `OASIS.OASISHyperDriveConfig.GeographicConfig.Regions.Europe.Latitude` | number | `51.5074` |  |
| `OASIS.OASISHyperDriveConfig.GeographicConfig.Regions.Europe.Longitude` | number | `-0.1278` |  |
| `OASIS.OASISHyperDriveConfig.GeographicConfig.Regions.Europe.TimeZone` | string | `"GMT"` |  |
| `OASIS.OASISHyperDriveConfig.GeographicConfig.Regions.Europe.MaxLatencyMs` | number | `150` |  |
| `OASIS.OASISHyperDriveConfig.GeographicConfig.Regions.Europe.MaxNetworkHops` | number | `7` |  |
| `OASIS.OASISHyperDriveConfig.GeographicConfig.Regions.Asia` | section |  |  |
| `OASIS.OASISHyperDriveConfig.GeographicConfig.Regions.Asia.Name` | string | `"Asia"` |  |
| `OASIS.OASISHyperDriveConfig.GeographicConfig.Regions.Asia.Country` | string | `"Japan"` |  |
| `OASIS.OASISHyperDriveConfig.GeographicConfig.Regions.Asia.City` | string | `"Tokyo"` |  |
| `OASIS.OASISHyperDriveConfig.GeographicConfig.Regions.Asia.Latitude` | number | `35.6762` |  |
| `OASIS.OASISHyperDriveConfig.GeographicConfig.Regions.Asia.Longitude` | number | `139.6503` |  |
| `OASIS.OASISHyperDriveConfig.GeographicConfig.Regions.Asia.TimeZone` | string | `"JST"` |  |
| `OASIS.OASISHyperDriveConfig.GeographicConfig.Regions.Asia.MaxLatencyMs` | number | `200` |  |
| `OASIS.OASISHyperDriveConfig.GeographicConfig.Regions.Asia.MaxNetworkHops` | number | `10` |  |
| `OASIS.OASISHyperDriveConfig.CostConfig` | section |  |  |
| `OASIS.OASISHyperDriveConfig.CostConfig.IsEnabled` | bool | `true` |  |
| `OASIS.OASISHyperDriveConfig.CostConfig.Currency` | string | `"USD"` |  |
| `OASIS.OASISHyperDriveConfig.CostConfig.MaxCostPerOperation` | number | `1.0` |  |
| `OASIS.OASISHyperDriveConfig.CostConfig.MaxStorageCostPerGB` | number | `0.1` |  |
| `OASIS.OASISHyperDriveConfig.CostConfig.MaxComputeCostPerHour` | number | `0.5` |  |
| `OASIS.OASISHyperDriveConfig.CostConfig.MaxNetworkCostPerGB` | number | `0.05` |  |
| `OASIS.OASISHyperDriveConfig.CostConfig.ProviderCosts` | section |  |  |
| `OASIS.OASISHyperDriveConfig.CostConfig.ProviderCosts.MongoDBOASIS` | section |  |  |
| `OASIS.OASISHyperDriveConfig.CostConfig.ProviderCosts.MongoDBOASIS.ProviderType` | string | `"MongoDBOASIS"` |  |
| `OASIS.OASISHyperDriveConfig.CostConfig.ProviderCosts.MongoDBOASIS.StorageCostPerGB` | number | `0.05` |  |
| `OASIS.OASISHyperDriveConfig.CostConfig.ProviderCosts.MongoDBOASIS.ComputeCostPerHour` | number | `0.1` |  |
| `OASIS.OASISHyperDriveConfig.CostConfig.ProviderCosts.MongoDBOASIS.NetworkCostPerGB` | number | `0.02` |  |
| `OASIS.OASISHyperDriveConfig.CostConfig.ProviderCosts.MongoDBOASIS.TransactionCost` | number | `0.001` |  |
| `OASIS.OASISHyperDriveConfig.CostConfig.ProviderCosts.MongoDBOASIS.ApiCallCost` | number | `0.0001` |  |
| `OASIS.OASISHyperDriveConfig.CostConfig.ProviderCosts.MongoDBOASIS.TotalCost` | number | `0.15` |  |
| `OASIS.OASISHyperDriveConfig.CostConfig.ProviderCosts.MongoDBOASIS.Currency` | string | `"USD"` |  |
| `OASIS.OASISHyperDriveConfig.CostConfig.ProviderCosts.MongoDBOASIS.LastUpdated` | string | `"2026-02-25T20:56:14.2892476Z"` |  |
| `OASIS.OASISHyperDriveConfig.CostConfig.ProviderCosts.MongoDBOASIS.CostEfficiencyScore` | number | `85` |  |
| `OASIS.OASISHyperDriveConfig.CostConfig.ProviderCosts.SQLLiteDBOASIS` | section |  |  |
| `OASIS.OASISHyperDriveConfig.CostConfig.ProviderCosts.SQLLiteDBOASIS.ProviderType` | string | `"SQLLiteDBOASIS"` |  |
| `OASIS.OASISHyperDriveConfig.CostConfig.ProviderCosts.SQLLiteDBOASIS.StorageCostPerGB` | number | `0.01` |  |
| `OASIS.OASISHyperDriveConfig.CostConfig.ProviderCosts.SQLLiteDBOASIS.ComputeCostPerHour` | number | `0.05` |  |
| `OASIS.OASISHyperDriveConfig.CostConfig.ProviderCosts.SQLLiteDBOASIS.NetworkCostPerGB` | number | `0` |  |
| `OASIS.OASISHyperDriveConfig.CostConfig.ProviderCosts.SQLLiteDBOASIS.TransactionCost` | number | `0.0001` |  |
| `OASIS.OASISHyperDriveConfig.CostConfig.ProviderCosts.SQLLiteDBOASIS.ApiCallCost` | number | `1e-05` |  |
| `OASIS.OASISHyperDriveConfig.CostConfig.ProviderCosts.SQLLiteDBOASIS.TotalCost` | number | `0.06` |  |
| `OASIS.OASISHyperDriveConfig.CostConfig.ProviderCosts.SQLLiteDBOASIS.Currency` | string | `"USD"` |  |
| `OASIS.OASISHyperDriveConfig.CostConfig.ProviderCosts.SQLLiteDBOASIS.LastUpdated` | string | `"2026-02-25T20:56:14.2892886Z"` |  |
| `OASIS.OASISHyperDriveConfig.CostConfig.ProviderCosts.SQLLiteDBOASIS.CostEfficiencyScore` | number | `95` |  |
| `OASIS.OASISHyperDriveConfig.CostConfig.ProviderCosts.EthereumOASIS` | section |  |  |
| `OASIS.OASISHyperDriveConfig.CostConfig.ProviderCosts.EthereumOASIS.ProviderType` | string | `"EthereumOASIS"` |  |
| `OASIS.OASISHyperDriveConfig.CostConfig.ProviderCosts.EthereumOASIS.StorageCostPerGB` | number | `0.2` |  |
| `OASIS.OASISHyperDriveConfig.CostConfig.ProviderCosts.EthereumOASIS.ComputeCostPerHour` | number | `0.5` |  |
| `OASIS.OASISHyperDriveConfig.CostConfig.ProviderCosts.EthereumOASIS.NetworkCostPerGB` | number | `0.1` |  |
| `OASIS.OASISHyperDriveConfig.CostConfig.ProviderCosts.EthereumOASIS.TransactionCost` | number | `0.01` |  |
| `OASIS.OASISHyperDriveConfig.CostConfig.ProviderCosts.EthereumOASIS.ApiCallCost` | number | `0.001` |  |
| `OASIS.OASISHyperDriveConfig.CostConfig.ProviderCosts.EthereumOASIS.TotalCost` | number | `0.81` |  |
| `OASIS.OASISHyperDriveConfig.CostConfig.ProviderCosts.EthereumOASIS.Currency` | string | `"USD"` |  |
| `OASIS.OASISHyperDriveConfig.CostConfig.ProviderCosts.EthereumOASIS.LastUpdated` | string | `"2026-02-25T20:56:14.2892889Z"` |  |
| `OASIS.OASISHyperDriveConfig.CostConfig.ProviderCosts.EthereumOASIS.CostEfficiencyScore` | number | `60` |  |
| `OASIS.OASISHyperDriveConfig.CostConfig.ProviderCosts.IPFSOASIS` | section |  |  |
| `OASIS.OASISHyperDriveConfig.CostConfig.ProviderCosts.IPFSOASIS.ProviderType` | string | `"IPFSOASIS"` |  |
| `OASIS.OASISHyperDriveConfig.CostConfig.ProviderCosts.IPFSOASIS.StorageCostPerGB` | number | `0.03` |  |
| `OASIS.OASISHyperDriveConfig.CostConfig.ProviderCosts.IPFSOASIS.ComputeCostPerHour` | number | `0.15` |  |
| `OASIS.OASISHyperDriveConfig.CostConfig.ProviderCosts.IPFSOASIS.NetworkCostPerGB` | number | `0.01` |  |
| `OASIS.OASISHyperDriveConfig.CostConfig.ProviderCosts.IPFSOASIS.TransactionCost` | number | `0.0005` |  |
| `OASIS.OASISHyperDriveConfig.CostConfig.ProviderCosts.IPFSOASIS.ApiCallCost` | number | `0.0001` |  |
| `OASIS.OASISHyperDriveConfig.CostConfig.ProviderCosts.IPFSOASIS.TotalCost` | number | `0.19` |  |
| `OASIS.OASISHyperDriveConfig.CostConfig.ProviderCosts.IPFSOASIS.Currency` | string | `"USD"` |  |
| `OASIS.OASISHyperDriveConfig.CostConfig.ProviderCosts.IPFSOASIS.LastUpdated` | string | `"2026-02-25T20:56:14.2892892Z"` |  |
| `OASIS.OASISHyperDriveConfig.CostConfig.ProviderCosts.IPFSOASIS.CostEfficiencyScore` | number | `80` |  |
| `OASIS.OASISHyperDriveConfig.PerformanceConfig` | section |  |  |
| `OASIS.OASISHyperDriveConfig.PerformanceConfig.IsEnabled` | bool | `true` |  |
| `OASIS.OASISHyperDriveConfig.PerformanceConfig.MaxResponseTimeMs` | number | `1000` |  |
| `OASIS.OASISHyperDriveConfig.PerformanceConfig.MaxErrorRate` | number | `0.05` |  |
| `OASIS.OASISHyperDriveConfig.PerformanceConfig.MinUptime` | number | `99.0` |  |
| `OASIS.OASISHyperDriveConfig.PerformanceConfig.MinThroughputMbps` | number | `10` |  |
| `OASIS.OASISHyperDriveConfig.PerformanceConfig.MaxConcurrentConnections` | number | `100` |  |
| `OASIS.OASISHyperDriveConfig.PerformanceConfig.QueueDepthThreshold` | number | `50` |  |
| `OASIS.OASISHyperDriveConfig.PerformanceConfig.MaxCpuUsage` | number | `80.0` |  |
| `OASIS.OASISHyperDriveConfig.PerformanceConfig.MaxMemoryUsage` | number | `80.0` |  |
| `OASIS.OASISHyperDriveConfig.SecurityConfig` | section |  |  |
| `OASIS.OASISHyperDriveConfig.SecurityConfig.IsEnabled` | bool | `true` |  |
| `OASIS.OASISHyperDriveConfig.SecurityConfig.RequireEncryption` | bool | `true` |  |
| `OASIS.OASISHyperDriveConfig.SecurityConfig.RequireAuthentication` | bool | `true` |  |
| `OASIS.OASISHyperDriveConfig.SecurityConfig.RequireAuthorization` | bool | `true` |  |
| `OASIS.OASISHyperDriveConfig.SecurityConfig.MaxRetryAttempts` | number | `3` |  |
| `OASIS.OASISHyperDriveConfig.SecurityConfig.SessionTimeoutMs` | number | `300000` |  |
| `OASIS.OASISHyperDriveConfig.SecurityConfig.MaxConcurrentSessions` | number | `10` |  |
| `OASIS.OASISHyperDriveConfig.SecurityConfig.AllowedIPs` | list | `[]` |  |
| `OASIS.OASISHyperDriveConfig.SecurityConfig.BlockedIPs` | list | `[]` |  |
| `OASIS.OASISHyperDriveConfig.SecurityConfig.SecurityHeaders` | section |  |  |
| `OASIS.OASISHyperDriveConfig.SecurityConfig.SecurityHeaders.X-Content-Type-Options` | string | `"nosniff"` |  |
| `OASIS.OASISHyperDriveConfig.SecurityConfig.SecurityHeaders.X-Frame-Options` | string | `"DENY"` |  |
| `OASIS.OASISHyperDriveConfig.SecurityConfig.SecurityHeaders.X-XSS-Protection` | string | `"1; mode=block"` |  |
| `OASIS.OASISHyperDriveConfig.MonitoringConfig` | section |  |  |
| `OASIS.OASISHyperDriveConfig.MonitoringConfig.IsEnabled` | bool | `true` |  |
| `OASIS.OASISHyperDriveConfig.MonitoringConfig.MetricsCollectionIntervalMs` | number | `30000` |  |
| `OASIS.OASISHyperDriveConfig.MonitoringConfig.MaxMetricsHistory` | number | `100` |  |
| `OASIS.OASISHyperDriveConfig.MonitoringConfig.AlertThreshold` | number | `5` |  |
| `OASIS.OASISHyperDriveConfig.MonitoringConfig.EnableRealTimeMonitoring` | bool | `true` |  |
| `OASIS.OASISHyperDriveConfig.MonitoringConfig.EnablePerformanceProfiling` | bool | `true` |  |
| `OASIS.OASISHyperDriveConfig.MonitoringConfig.EnableCostTracking` | bool | `true` |  |
| `OASIS.OASISHyperDriveConfig.MonitoringConfig.EnableGeographicTracking` | bool | `true` |  |
| `OASIS.OASISHyperDriveConfig.MonitoringConfig.MonitoringEndpoints` | list | `[]` |  |
| `OASIS.OASISHyperDriveConfig.MonitoringConfig.CustomMetrics` | section |  |  |
| `OASIS.DataDirectory` | string | `"oasis-data"` | Directory where OASIS persists runtime state (quota counters, discovered ONET peers, etc.). Relative paths are resolved against the working directory. |
| `OASIS.OLand` | section |  |  |
| `OASIS.OLand.Enabled` | bool | `false` |  |
| `OASIS.OLand.MaximumParcelsPerOrder` | number | `1024` |  |
| `OASIS.OLand.FulfilmentPollSeconds` | number | `10` |  |
| `OASIS.OLand.QuoteMinutes` | number | `10` |  |
| `OASIS.OLand.CheckoutMinutes` | number | `30` |  |
| `OASIS.OLand.MongoDatabase` | string | `"oasis_oland"` |  |
| `OASIS.OLand.StripeWebhookSecret` | string | `""` |  |
| `OASIS.OLand.PublicApiBaseUrl` | string | `""` |  |
| `OASIS.OLand.SuccessUrl` | string | `""` |  |
| `OASIS.OLand.CancelUrl` | string | `""` |  |
| `OASIS.OLand.CoinGeckoDemoApiKey` | string | `""` |  |
| `OASIS.OLand.Chains` | section |  |  |
| `OASIS.IsProduction` | bool | `false` | True in the production deployment's DNA (Railway production sets it). Informational: no code branches on it yet. |

<!-- dna-key-index:end -->
