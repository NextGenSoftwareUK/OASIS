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
| `HideVerificationToken` | `true` | ✅ | AvatarManager removes the email verification token from every avatar it returns (loads, saves, search). Default `true`, also when the key is missing. A caller can still ask for it with `HideAuthDetails(avatar, hideVerificationToken: false)`, which wins over this setting: the register route does this for a Wizard or a permitted programmatic sign-up, and the token then travels in the avatar's own `verificationToken` property. Everyone else gets it by email only. |
| `HideRefreshTokens` | `true` | ✅ | AvatarManager removes the stored refresh tokens from every avatar it returns. Default `true`, also when the key is missing. An explicit `hideRefreshTokens` argument to `HideAuthDetails` wins over this setting. Sign-in and refresh replies still carry the caller's own `refreshToken`. Prevents token leakage in logs/responses. |
| `SecretKey` | `7B6A835F-...` | ✅ | JWT signing secret. **Never share or commit the live value.** Rotate if compromised. |
| `RemoveOldRefreshTokensAfterXDays` | `0` | ⚠️ | Purge expired refresh tokens from storage after N days. `0` = never purge automatically. Should be set (e.g. `7`). |
| `JwtTokenExpirationMinutes` | `15` | ✅ | Access token lifetime. 15 min is standard — short enough to limit blast radius if stolen. |
| `RefreshTokenExpirationDays` | `7` | ✅ | Refresh token lifetime. User stays logged in for 7 days without re-authenticating. |
| `AvatarPassword.BCryptEncryptionEnabled` | `true` | ✅ | BCrypt hash applied to avatar passwords. |
| `AvatarPassword.Rijndael256EncryptionEnabled` | `true` | ✅ | AES-256 layer on top of BCrypt. |
| `AvatarPassword.Rijndael256Key` | `F4C1A9...` | ✅ | AES encryption key for passwords. **Must be kept secret and rotated if compromised.** |
| `AvatarPassword.QuantumEncryptionEnabled` | `true` | 🔧 | Quantum-resistant layer — wired up but algorithm implementation is in progress. |
| `OASISProviderPrivateKeys.BCryptEncryptionEnabled` | `true` | ✅ | BCrypt applied to stored provider private keys (Solana, Ethereum etc.). |
| `OASISProviderPrivateKeys.Rijndael256EncryptionEnabled` | `true` | ✅ | AES-256 applied to provider private keys. |
| `OASISProviderPrivateKeys.Rijndael256Key` | `A7F3D9...` | ✅ | AES key for provider private key encryption. **Keep secret.** |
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
| `ResendKey` | `re_5Urnt9...` | ✅ | Resend.com API key — used as the modern email path. Takes priority over SMTP when configured. |
| `DisableAllEmails` | `false` | ✅ | Master kill switch — disables all outbound email without removing config. Useful for testing. |
| `SendVerificationEmail` | `true` | ✅ | Whether to send email address verification on registration. |
| `OASISWebSiteURL` | `https://dev.oportal...` | ✅ | Base URL embedded in email links (verify, reset password etc.). **Must be live URL in production.** |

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

**Bearer token protocol.** The mode also selects how WEB4 validates `Authorization: Bearer` tokens. In `Legacy` the token Core issues is unbound: after the signature check the avatar is loaded from the token subject and must be active and not deleted. In `OASISHyperDrive2` tokens are bound to an access session (`oasis_sid`) that is validated at the issuing provider, and an unbound token is refused. Exactly one protocol applies for the configured mode. Every refused bearer writes one Information log line (`Bearer refused: reason=... message=... path=... avatar=...`) without the token.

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

There is one schema (`OASIS Architecture/NextGenSoftware.OASIS.API.DNA/Default/OASIS_DNA.json`, kept equal to the code defaults by a test) and several real copies: the dev and live backups (`C:SourceBACKUPBACKUPDEV|LIVE`), the local WEB4/WEB5 files, and the `OASIS_DNA_JSON` variable of each Railway dev service (WEB4-WEB10). When the schema gains sections, run `node Scripts/DnaSync/sync-dna-copies.js` (dry run) and then `--apply`: it inserts what is missing in every copy, never changes an existing value, keeps comments, writes Railway with `--skip-deploys`, and leaves dated `.bak` copies of the backups. Railway limits a variable to 32,768 characters, so Railway copies are sent as compact JSON. Dev and live must use different `NativeImport.ConnectionEncryptionKey` values. Nothing is applied to the production Railway environment by this tool: paste the live backup there by hand when promoting.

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
| 0 – 499 | 1.0× |
| 500 – 999 | 1.5× |
| 1,000 – 4,999 | 2.0× |
| 5,000 – 19,999 | 3.0× |
| 20,000 – 99,999 | 5.0× |
| 100,000+ | 10.0× |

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
