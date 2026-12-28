# OASIS DNA Reference Guide

Complete documentation for every setting in `OASIS_DNA.json`. Status column indicates whether the setting is actively wired up and taking effect in the current codebase.

**Status key:**
- ✅ Wired up and active
- ⚠️ Partially wired / read but logic incomplete
- 🔧 Config read, feature not yet fully implemented
- ❌ Not wired up / placeholder / null

---

## Which DNA file is used

OASIS reads and writes one DNA file, and never switches to another one on its own.

- **`OASIS_DNA_PATH` (environment variable).** When it is set, the boot loader loads this file (both `BootOASIS` and `BootOASISAsync`), and every later save (the generated JWT `Security.SecretKey`, `OASISSystemAccountId`, HyperDrive and ONET settings) writes to it. Use a full path.
- **Otherwise** the app's DNA path (usually `DNA/OASIS_DNA.json`) under the app folder (`AppContext.BaseDirectory`). A rooted path is used as given.
- **Read-only installs.** An app installed where users cannot write (for example the STAR CLI under `/usr/local/lib/oasis-star-cli` or `Program Files`) sets `OASIS_DNA_PATH` to a writable copy. The STAR CLI installers do this: the Linux and macOS `star` wrappers set it to `~/.local/share/oasis-star-cli/DNA/OASIS_DNA.json` (macOS: `~/Library/Application Support/oasis-star-cli/DNA/OASIS_DNA.json`) and copy the shipped DNA there on first run; the Windows installer copies it to `%LOCALAPPDATA%\oasis-star-cli\DNA\OASIS_DNA.json` and sets the user variable. These are the same per-user files earlier versions used, so existing keys are kept.
- **A save to a read-only file fails** with an error that names the file and `OASIS_DNA_PATH`. A JWT secret key that cannot be written is used in memory only and reported as a warning (sessions then end on restart).

Until December 2026 OASIS silently loaded and saved a per-user copy whenever the app folder was not writable. That fallback is gone: an app that relied on it sets `OASIS_DNA_PATH`.

The STAR CLI's own `STAR_DNA.json` follows the same rule with the `STAR_DNA_PATH` environment variable, which the STAR CLI installers set to a per-user copy next to the OASIS DNA one (see `STAR ODK/NextGenSoftware.OASIS.STAR.STARDNA/DNA/README_STAR_DNA.md`).

---

## Top-Level Fields

| Setting | Current Value | Status | Description |
|---|---|---|---|
| `IsProduction` | `false` | ✅ | Switches between dev and production behaviour throughout the API. Set `true` on Railway live. |
| `Terms` | Lorem ipsum | ⚠️ | Terms of service text served to clients. Currently placeholder — replace with real terms before launch. |
| `OASISSystemAccountId` | empty | ❌ | GUID of the OASIS system/admin avatar. Boot finds that account by its email and sets this value every boot, discarding any configured value, so leave it empty. A host booted for prepared storage admission deliberately skips this; code that needs the id looks it up and keeps it itself. |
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
| `StrictAvatarAvailabilityCheck` | `false` | ⚠️ | Off: sign-up and username/email changes ask the current provider only, and a failed lookup counts as free. On: the current provider and every provider in `AutoFailOverProvidersForCheckIfEmailAlreadyInUse` / `...UsernameAlreadyInUse` must answer; if one cannot, the request is refused with "please try again" and nothing is created. Turn on only when each of those providers reports a missing avatar as not found. |
| `HideRefreshTokens` | `true` | ✅ | AvatarManager removes the stored refresh tokens from every avatar it returns. Default `true`, also when the key is missing. An explicit `hideRefreshTokens` argument to `HideAuthDetails` wins over this setting. Sign-in and refresh replies still carry the caller's own `refreshToken`. Prevents token leakage in logs/responses. |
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
| `RequireApiKey` | `false` | ✅ | When `true` and a key is set, WEB4 to WEB10 and STAR answer 401 to any request outside the keyless paths that does not send the key in the `X-OASIS-API-Key` header (exactly one header; SHA-256 digests of both keys are compared in constant time, so neither the matching bytes nor the key length show in the timing). Keyless on every host: `api/avatar/register`, `authenticate`, `verify-email`, `forgot-password`, `validate-reset-token`, `reset-password` and `/swagger`, plus the host's health path, the one its deploy health checks probe: `/api/health` on WEB4 and STAR, `/v1/health` on WEB6 and `/health` on WEB7 to WEB10. WEB4 also: `/api/subscription/webhooks/stripe`, `/api/oland/webhooks/stripe`, `/api/oland/checkout-return`, `/api/oland/nft-metadata`, `/.well-known/openid-configuration` and `/oauth/jwks`, `authorize`, `token` and `userinfo`, and a WebSocket upgrade (never another request) to `/ws/onode` or `/ws/messaging`. WEB6 also: `/.well-known`, `/v1/channels/webhooks` and `/asyncapi.json`; `/mcp` and `/v1/ws/session` need the key (the OASIS MCP server sends it from `OASIS_API_KEY`). All hosts run one shared gate, `OASIS Architecture/HostMiddleware/ApiKeyMiddleware.cs`, each with its own `ApiKeyGatePaths`. |
| `ApiKey` | `""` | ✅ | The key required when `RequireApiKey` is true. The `OASIS_API_KEY` environment variable, when set, wins over this value. With neither set the gate stays off, even when `RequireApiKey` is true. |
| `RateLimiting.Enabled` | `true` | ✅ | Global rate limiting on all endpoints. |
| `RateLimiting.RequestsPerWindow` | `100` | ✅ | Maximum requests allowed per time window per client. |
| `RateLimiting.WindowSeconds` | `60` | ✅ | Duration of the rate limit window in seconds. So: 100 requests per minute. |
| `RateLimiting.WindowSegments` | `6` | ✅ | Sliding window subdivisions (smoother than fixed window). 6 segments × 10 sec each. |
| `RateLimiting.QueueLimit` | `0` | ✅ | Requests beyond the limit are queued up to this count. `0` = reject immediately (429). |
| `TrustedProxyNetworks` | `["10.0.0.0/8", "172.16.0.0/12", "192.168.0.0/16", "100.64.0.0/10", "fc00::/7", "127.0.0.0/8", "::1/128"]` | ✅ | CIDR networks whose connections may set the client address and scheme with `X-Forwarded-For` and `X-Forwarded-Proto` (only the right-most `X-Forwarded-For` entry is used). From any other address both headers are ignored, so callers cannot pick the address that rate limits, sign-in records, MFA records and the access log see. `X-Forwarded-Host` is never honoured. Used by WEB4 to WEB10 and the STAR WebAPI through one shared helper, read when the host starts. The default is the private ranges, carrier-grade NAT (`100.64.0.0/10`) and loopback: Railway's edge proxy reaches each service from a private address, and these ranges are not routable from the internet, so a public caller cannot appear to come from them. An empty list trusts no proxy. An entry that is not a CIDR stops the host at start-up. Narrow it to Railway's actual edge range once confirmed (see ACTIONS-FOR-DAVID). |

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
| `OASISWebSiteURL` | `https://oportal.oasisomniverse.one` | ✅ | Base URL embedded in email links (verify, reset password etc.). **Must be live URL in production.** When forgot-password names no `returnUrl`, the reset link is this site's scheme and host plus `/reset-password.html`; the site must then be plain https with no port or user info, or no reset email is sent (the server logs the configuration error). Missing or blank means the live portal, `https://oportal.oasisomniverse.one`. |
| `PasswordResetReturnHosts` | `["https://oportal.oasisomniverse.one/reset-password.html", "https://portal.oasisomniverse.one/reset-password.html", "piper.oasisomniverse.one"]` (`OASIS_DNA.Development.json` also lists `https://dev.oportal.oasisomniverse.one/reset-password.html`) | ✅ | The reset pages a caller may name as the `returnUrl` of forgot-password. Each entry is an exact https URL: a return address is accepted only when its host (case-insensitive) and path (exact, case-sensitive) equal an entry's, and it has no user info, port, query (`?`) or fragment (`#`); a percent-encoded, empty or non-ASCII host is refused, and so is a path that is not written in its plain form (`.` or `..` segments, percent-escapes, empty segments). A missing list (or a missing Email section) allows only the default page. The emailed link is that page plus `?token=<token>` and nothing else. An entry without a scheme is host-only and accepts any path on that host: PIPER stays host-only until its reset page path is known. Entries that are not https, or carry a port, query or fragment, never match. There is no other allowance (the host of `OASISWebSiteURL` is not added); without a `returnUrl` the link goes to `OASISWebSiteURL/reset-password.html`. A configured list replaces the default; to allow a new partner page, add its exact URL here. |
| `OASISWebSiteURL` | `https://dev.oportal...` | ✅ | Base URL embedded in email links (verify, reset password etc.). **Must be live URL in production.** |
| `PasswordResetReturnHosts` | `["oportal.oasisomniverse.one", "dev.oportal.oasisomniverse.one", "portal.oasisomniverse.one", "piper.oasisomniverse.one"]` | ✅ | Hosts a password-reset link may point at when the caller passes its own reset page, besides the host of `OASISWebSiteURL`. Lists the OASIS portals and partner apps that keep their own reset page (PIPER). The address must also be https on the default port with no query. A configured list replaces the default; to allow a new partner domain, add it here. |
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

### Chain network settings (Aptos, TRON, Hedera, NEAR, Base)

These five chain providers have no built-in network. The boot loader registers one only when its DNA block names the network it connects to; otherwise that provider is not registered, the error lists the missing keys, and every other provider starts as normal. The C# defaults for these keys are empty, so an absent key is treated as missing.

| Provider block | Required keys | Optional keys |
|---|---|---|
| `OASIS.StorageProviders.AptosOASIS` | `RpcEndpoint`, `Network`, `ContractAddress` | `PrivateKey`, `ChainId` |
| `OASIS.StorageProviders.TRONOASIS` | `RpcEndpoint`, `Network`, `ChainId` | gRPC endpoints, contract and signing-key settings |
| `OASIS.StorageProviders.HashgraphOASIS` | `RpcEndpoint`, `Network`, `ChainId` | storage, escrow and signing-key settings |
| `OASIS.StorageProviders.NEAROASIS` | `RpcEndpoint`, `Network`, `ChainId`, `ContractAddress` | `AccountId`, `PrivateKey` (without them there is no service signer) |
| `OASIS.StorageProviders.BaseOASIS` | `RpcEndpoint`, `ChainId` | `ChainPrivateKey`, `ContractAddress`, `NetworkId` |

Every committed DNA copy sets these keys explicitly (the mainnet values the code used to assume). A deployed DNA, such as the Railway `OASIS_DNA_JSON`, must set them too before it runs this code.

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
| `AutoReplicationEnabled` | `false` | HyperDrive-level replication. Off by default because a default install has no second store. |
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

**Bearer token protocol.** The mode also selects how WEB4 validates `Authorization: Bearer` tokens. In `Legacy` the token Core issues is unbound: after the signature check the avatar is loaded from the token subject and must be active and not deleted. A Legacy token issued before the avatar's last password reset (the session revocation cutoff the reset writes) is refused, so a reset ends Legacy access tokens as well as refresh tokens; the check is to the whole second, the resolution of the token's `iat`. In `OASISHyperDrive2` tokens are bound to an access session (`oasis_sid`) that is validated at the issuing provider, and an unbound token is refused. Exactly one protocol applies for the configured mode. Every refused bearer (reason codes include `TOKEN_INVALID`, `TOKEN_NOT_SESSION_BOUND`, `AVATAR_NOT_ACTIVE`, `TOKEN_REVOKED` and `AVATAR_LOOKUP_UNAVAILABLE`) writes one Information log line (`Bearer refused: reason=... message=... path=... avatar=...`) without the token.

---

### A local install, and adding MongoDB

In `OASISHyperDrive2` a feature that is switched on needs a non-empty list, or start-up is refused. The STARDNA and OAPP
templates therefore start on SQLite alone, with no outside database:

```json
"OASISHyperDriveConfig": {
  "AutoFailoverProviders": [ "SQLLiteDBOASIS" ],
  "LoadBalancingProviders": [ "SQLLiteDBOASIS" ],
  "AutoReplicationEnabled": false,
  "AutoReplicationProviders": []
}
```

To copy both ways with MongoDB, set `StorageProviders.MongoDBOASIS.ConnectionString` and `DBName`, then:

```json
"OASISHyperDriveConfig": {
  "AutoFailoverProviders": [ "MongoDBOASIS", "SQLLiteDBOASIS" ],
  "LoadBalancingProviders": [ "MongoDBOASIS" ],
  "AutoReplicationEnabled": true,
  "AutoReplicationProviders": [ "MongoDBOASIS", "SQLLiteDBOASIS" ]
}
```

Also set the four `StorageProviders.AutoFailOverProvidersFor...` sign-in and account checks to `MongoDBOASIS`.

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
| *(monthly mint count)* | | ✅ | Kept on the first store of the failover list in force (`OASISHyperDriveConfig.AutoFailoverProviders` on V2, else `StorageProviders.AutoFailOverProviders`); mints are refused while it cannot be reached. **Do not change that first store mid-month** (the count would restart) until provider takeover carries the count over. |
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
| `AllowedReturnOrigins` | `oasisomniverse.one`, `www.`, `web4.`, `sandbox.`, `oportal.oasisomniverse.one`, `oasisweb4.one` (all `https`) | ✅ | The web origins (scheme, host, optional port; no path) a subscriber may be sent back to after Stripe checkout or the billing portal. A success, cancel or portal return URL on any other origin is refused with `RETURN_URL_NOT_ALLOWED`. Override per deployment with the `STRIPE_RETURN_ORIGINS` setting (comma separated). Add the portal's own origin here when it is hosted elsewhere. |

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

## NFT

`OASIS.NFT`: who may mint with this node's key, and how much. See "Who may mint" in the WEB4 NFT API.

| Key | Default | Meaning |
|---|---|---|
| `MaximumNumberToMint` | `1024` | The most NFTs one request may create for a Wizard or the node's own work. The default matches the largest OLAND order. |
| `PaidPlanMaximumNumberToMint` | `10` | The most NFTs one request may create for anyone else. |
| `PaidPlanMintChains` | `["SolanaOASIS"]` | The chains a paid plan may mint on. |
| `PaidPlanMintStorageProviders` | `Default`, `None`, MongoDB, SQLite, SQL Server, Neo4j, IPFS, Pinata | Where a paid plan may have NFT data saved. |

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
| `AdvertisedAddress` | `""` | ✅ | Externally reachable `host:port` of this node's ONET TCP listener. Sent to bootstrap servers only together with `BootstrapApiKey`. |
| `ONETApiKey` | `""` | 🔒 | Secret a caller sends as `X-ONET-API-Key` on `POST /api/v1/onet/nodes/register`. With it a caller may register a node key and a `NodeAddress` (which this server connects to and enrols as a peer). Empty means no caller can present a key. Set a strong random value on bootstrap servers. Never returned by `GET /api/v1/onet/config`. |
| `AllowOpenNodeRegistration` | `false` | 🔒 | When `true`, any caller may register a node public key without a `NodeAddress`, so community nodes can sign their peer-exchange requests. When `false`, registration needs `ONETApiKey` or a Wizard. A `NodeAddress` always needs `ONETApiKey` or a Wizard; it must be a public host, it is resolved once and the resolved address is used, the node must answer there with the key matching its id (otherwise nothing is registered), and the reply never says why a connection failed. Each caller address may register at most 8 nodes and the route accepts 4096 in total per process. |
| `BootstrapApiKey` | `""` | 🔒 | Sent as `X-ONET-API-Key` when this node registers with each of `BootstrapServers` (their `ONETApiKey`). Only with it does this node send `AdvertisedAddress`; without it the node registers its key only and shares its address through signed ONET peer exchange. Never returned by `GET /api/v1/onet/config`. |
| `InstanceId` | `""` | ✅ | Stable id of this deployment, used to persist the ONET identity and peers through the storage provider. Falls back to `RAILWAY_SERVICE_ID`. |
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
| `VaultKey` | `""` (set only in the deployed DNA) | 🔑 Required | Key that seals the secrets WEB6 keeps in holon metadata (avatar provider keys, orchestrator adapter tokens and Nostr keys) with AES-256-GCM: the base64 of 32 random bytes. WEB6 refuses to start without it. When empty in the DNA, the `WEB6_VAULT_KEY` environment variable is used. Never commit a value; generate it with a cryptographic random source. Changing it makes every sealed secret unreadable (each must be saved again). |
| `Web6BaseUrl` | `https://api.web6.oasisomniverse.one` | ✅ | WEB6 base URL that WEB4's CQL `ask` route sends drafts to (with the caller's bearer token). The environment variable `OASIS_WEB6_BASE_URL` takes priority. Never derived from a request's Host header. The typed default is empty (the ask route then answers `CQL_ASK_NOT_CONFIGURED`), so every environment's DNA must set it: live `https://api.web6.oasisomniverse.one`, Development `https://dev.api.web6.oasisomniverse.one`, staging the staging WEB6 URL. |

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
| `AutoSeedOpenServAgentsOnStartup` | `true` | ✅ | Registers one FAHRN reasoning agent per OpenServ catalogue model when WEB6 starts (only when an OpenServ key is configured). This startup seeding is the only way to seed without a Wizard: the register and seed endpoints and tools require the caller's stored role to be Wizard, and agent scores are clamped to 0-1. |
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

## Competition

Competition boards (leaderboards): `OASIS.Competition`.

| Setting | Current Value | Status | Description |
|---|---|---|---|
| `MaxScoreGainPerDay` | `500` | ✅ | Most points one avatar can gain on one board (one competition type and season) in one UTC day. Further gains that day are not added; the caller gets a warning saying how much was dropped. Karma boards are exempt (they mirror karma, which has its own rules) and deductions are never limited. `0` turns the cap off. Map visits also score a location only once per avatar per season period. |

## Web8

WEB8 galactic mesh. When a mesh message is relayed, the WEB8 server posts it to the endpoint URL of the next node, so node URLs are checked when a node is registered and again on every connection: https only, a host whose every address is public (no loopback, private, link-local, shared-address or cloud-metadata address, and no internal name), no redirects, a short timeout and a capped response.

| Setting | Status | Description |
|---|---|---|
| `AllowDevelopmentMeshEndpoints` | ✅ | Default `false`. When `true`, node URLs may use http and loopback, private or link-local addresses. Development machines only: never enable it on a hosted node. |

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

### `OASIS.Security.Oidc`

The OAuth 2.0 / OpenID Connect endpoints of WEB4 (`/.well-known/openid-configuration`, `/oauth/authorize`, `/oauth/token`,
`/oauth/userinfo`, `/oauth/jwks`). See `Docs/OASIS-Avatar-SSO-HerzID-Integration-Guide.md` for the flow.

| Key | Meaning |
|---|---|
| `Enabled` | `false` by default. When off, every OAuth endpoint answers 404. |
| `Issuer` | The public URL of this instance, for example `https://api.web4.oasisomniverse.one`. Required when `Enabled` is true: an absolute https URL (http only on localhost) with no query or fragment, never taken from the request's `Host` or `X-Forwarded-Host`; until it is set every OAuth endpoint answers 500 with `server_error`. It is the `iss` of ID tokens and the userinfo access tokens. WEB4 session tokens carry it as issuer and audience (`"OASIS"` when empty), and WEB4 checks every bearer token against it, so changing it ends the access tokens already issued. |
| `ProviderName` | Display name for the discovery document (default `"OASIS"`). |
| `AuthorizationCodeLifetimeSeconds` | How long a code from `/oauth/authorize` stays valid (default 60). A code works once, for the client and redirect URI it was issued to. |
| `HubOrigins` | The origins of the OASIS sign-in hub page(s) (default `[]`: no browser origin can read `/oauth/authorize`). Only these origins get CORS headers on `/oauth/authorize`, with `GET` and the `Authorization` and `Accept` headers and no credentials mode. The policy is chosen by the routed endpoint, so it also covers `/oauth/authorize/` and any letter case. JSON mode (`{ "redirect_url": ... }` with the code and state instead of a 302) answers only a request whose `Origin` is exactly one of these origins and whose `Accept` header, parsed, prefers `application/json`; every other request gets the 302, so existing integrations are unchanged. A client application's own origin never gets CORS headers here. Exact origins only: `https://host[:port]` (or http on localhost), no path or trailing slash; WEB4 logs an unusable entry at startup and ignores it. A configured list replaces the default. Leave it empty until the hub is live, then set the hub's origin in that deployment's DNA. Use a dedicated origin for the hub, for example a sign-in subdomain with a strict Content-Security-Policy and no third-party scripts: every script running on a hub origin can read authorisation codes. |
| `SigningKeys` | The RSA keys that sign ID tokens and the userinfo access tokens (RS256; default `[]`). Required when `Enabled` is true: until a key can sign, every OAuth endpoint answers 500 with `server_error` and says why (nothing is generated, and the shared secret is never used instead). A configured list replaces the default. The newest key whose `NotBefore` has passed signs; every key not past `RetireAfter` is published at `/oauth/jwks` (public parts only) and accepted, so keys rotate without a gap. Make a key with `Scripts/Oidc/new_oidc_signing_key.py` and set its PEM with `Scripts/Security/rotate_dna_secret.py --value-file`; never commit one. |
| `SigningKeys[].Kid` | The key id in the token header and the key set. Unique. |
| `SigningKeys[].PrivateKeyPem` | The RSA private key in PEM form (PKCS#8 or PKCS#1), 2048 bits or more (3072 recommended). Secret: kept only in the live DNA (`OASIS_DNA_JSON` on Railway). |
| `SigningKeys[].NotBefore` | UTC time from which the key may sign (empty: at once). Publish a new key a day or more before it signs, so clients that cache the key set have it. |
| `SigningKeys[].RetireAfter` | UTC time after which the key is neither published nor accepted (empty: never). Set it past the lifetime of the tokens the key signed, then remove the entry. |
| `Clients` | The applications allowed to use OAuth sign-in (default none: every request is refused until one is listed). WEB4 logs at startup when the list is empty or an entry is unusable. |
| `Clients[].ClientId` | The `client_id` the application sends, compared exactly. Must be unique. |
| `Clients[].Name` | Display name for administrators. |
| `Clients[].ClientSecretSha256` | Lower-case hex SHA-256 of the client secret of a server-side application. Store only the hash; the secret stays with the application. Empty for a browser or mobile application (a public client). Every client, public or not, must use PKCE with S256. |
| `Clients[].AllowedScopes` | The scopes the client may be granted (default `["openid", "profile", "email"]`; a configured list replaces the default). A sign-in is granted the requested scopes listed here; a request naming a scope WEB4 does not know (`openid`, `profile`, `email`, `herzid`, `oasis_api`), or none of these, gets `invalid_scope`. Add `herzid` for the HerzID claims. `oasis_api` makes the access token the avatar's full WEB4 session token (wallets included), so list it only for a first-party application such as the HERZ app; without it the access token only works at `/oauth/userinfo`. WEB4 logs at startup an unknown scope or a list without `openid`. |
| `Clients[].RedirectUris` | The callback URLs of the application, compared character for character (scheme, host, port, path and query). Each is absolute, has no fragment and uses https; http only on localhost, and a native app may use a reverse-domain scheme such as `com.example.app:/callback`. Any other URI is never redirected to. |

The access token from `/oauth/token` lasts `JwtTokenExpirationMinutes` and ends with the WEB4 session it belongs to. It is the
avatar's WEB4 session token only for a grant that includes `oasis_api`; otherwise it is an RS256 token that only
`/oauth/userinfo` accepts. A code granted `openid` also returns an RS256 `id_token` that clients verify with `/oauth/jwks`.

### `OASIS.Messaging`

Per-avatar limits for `api/messaging` and chat sends. Each avatar has one allowance record per kind (sends, group
invitations) in the store. A send reserves its share on that record in one write that commits only while the record is
unchanged since it was read, and is refused when the share is not there. The limit is therefore the same on every ONODE
instance, holds for requests that arrive together, and survives a restart. A window is kept in 60 buckets, so a send is
counted for up to one sixtieth of the window longer than its own time (1 second, or 24 minutes for the daily limits),
never shorter. A reservation is spent even if the send then fails. A refused send returns the error code
`MESSAGE_RATE_LIMITED`; WEB4 answers HTTP 429 with a `Retry-After` header (whole seconds until the oldest counted send
leaves the window). A value of 0 or less turns that limit off. A replay of an already stored message
id is not counted.

| Key | Meaning |
|---|---|
| `MaxSendsPerMinute` | Most messages one avatar may send in 60 seconds, direct, group and chat together (default 60). |
| `MaxSendsPerDay` | Most messages one avatar may send in 24 hours (default 5000). |
| `MaxGroupInvitesPerDay` | Most group invitations one avatar may send in 24 hours, from creating a group and adding members (default 200). |

### `OASIS.NFT`

Rules NFTManager applies to every mint and remint (WEB4 `mint-nft`, `mint-and-place-geo-nft`, `remint-nft`, the on-chain
collection mint, gRPC, GraphQL, MCP and the paid OLAND order mint). Only a Wizard can mint or remint through the API;
an OLAND order paid for through checkout mints as the order's fulfilment.

| Key | Meaning |
|---|---|
| `PaidPlanMaximumNumberToMint` | Most NFTs one request may create for a paid plan (default 10). |
| `PaidPlanMintChains` | The chains a paid plan may mint on (default `["SolanaOASIS"]`). |
| `PaidPlanMintStorageProviders` | Where a paid plan may have NFT data saved. |
| `MaximumNumberToMint` | Most NFTs one mint or remint request may create, counting every Web3 entry and its `NumberToMint` (default 1024, the same as `OLand.MaximumParcelsPerOrder`, so a full OLAND order fits). A request for fewer than one or more than this is refused with `NFT_MINT_QUANTITY_OUT_OF_RANGE` (HTTP 400) and nothing is minted. A value below 1 means the default. |

## Full key index

<!-- dna-key-index:begin (generated by Scripts/check_dna_key_sync.py --write-doc; do not edit by hand) -->

1236 keys. Type `section` is an object holding the keys below it.

| Key | Type | Default |
|---|---|---|
| `OASIS` | section |  |
| `OASIS.NFT` | section |  |
| `OASIS.NFT.MaximumNumberToMint` | number | `1024` |
| `OASIS.NFT.PaidPlanMaximumNumberToMint` | number | `10` |
| `OASIS.NFT.PaidPlanMintChains` | list | `["SolanaOASIS"]` |
| `OASIS.NFT.PaidPlanMintStorageProviders` | list | see NFT |
| `OASIS.VersionPurge` | section |  |
| `OASIS.VersionPurge.Enabled` | bool | `false` |
| `OASIS.VersionPurge.ApplyToAll` | bool | `false` |
| `OASIS.VersionPurge.PurgeAfterDays` | number | `30` |
| `OASIS.VersionPurge.BatchSize` | number | `25` |
| `OASIS.VersionPurge.CycleSeconds` | number | `300` |
| `OASIS.VersionPurge.BackupRetentionDays` | number | `0` |
| `OASIS.OChain` | section |  |
| `OASIS.OChain.Enabled` | bool | `false` |
| `OASIS.OChain.CoverAllHolons` | bool | `false` |
| `OASIS.OChain.CoveredAvatarIds` | list | `[]` |
| `OASIS.OChain.CoveredAppIds` | list | `[]` |
| `OASIS.OChain.CoveredHolonTypes` | list | `[]` |
| `OASIS.OChain.VerifyReplicasOnRead` | bool | `true` |
| `OASIS.OChain.RepairBrokenReplicas` | bool | `true` |
| `OASIS.OChain.MaxSubtreeHolons` | number | `10000` |
| `OASIS.OChain.Anchoring` | section |  |
| `OASIS.OChain.Anchoring.Enabled` | bool | `false` |
| `OASIS.OChain.Anchoring.Providers` | list | `[]` |
| `OASIS.OChain.Anchoring.AllowMainnet` | bool | `false` |
| `OASIS.OChain.Anchoring.MaxLeavesPerAnchor` | number | `65536` |
| `OASIS.OChain.Anchoring.LookBackHours` | number | `48` |
| `OASIS.OChain.Anchoring.MaxAttemptsPerAnchor` | number | `5` |
| `OASIS.OChain.Anchoring.MaxTransactionsPerDay` | number | `48` |
| `OASIS.OChain.Anchoring.MainnetMaxFeePerTransaction` | number | `0` |
| `OASIS.OChain.Anchoring.MainnetMaxFeePerDay` | number | `0` |
| `OASIS.OChain.Anchoring.IntervalMinutes` | number | `60` |
| `OASIS.HolonSeal` | section |  |
| `OASIS.HolonSeal.Enabled` | bool | `false` |
| `OASIS.HolonSeal.Key` | string | `""` |
| `OASIS.HolonSeal.KeyId` | string | `"k1"` |
| `OASIS.HolonSeal.RetiredKeys` | section |  |
| `OASIS.HolonSeal.RefreshIntervalSeconds` | number | `30` |
| `OASIS.UsageVisibility` | section |  |
| `OASIS.UsageVisibility.OwnerViewEnabled` | bool | `true` |
| `OASIS.UsageVisibility.WarningsEnabled` | bool | `true` |
| `OASIS.UsageVisibility.EmailEnabled` | bool | `true` |
| `OASIS.UsageVisibility.DefaultWarningPercents` | list | `[80, 100]` |
| `OASIS.UsageVisibility.AppPayAsYouGoEnabled` | bool | `true` |
| `OASIS.Terms` | string | `"Please be kind and respectful to everyone including anim...` |
| `OASIS.Logging` | section |  |
| `OASIS.Logging.LoggingFramework` | string | `"Default"` |
| `OASIS.Logging.AlsoUseDefaultLogProvider` | bool | `false` |
| `OASIS.Logging.FileLoggingMode` | number | `0` |
| `OASIS.Logging.ConsoleLoggingMode` | number | `1` |
| `OASIS.Logging.LogToConsole` | bool | `true` |
| `OASIS.Logging.ShowColouredLogs` | bool | `true` |
| `OASIS.Logging.DebugColour` | number | `15` |
| `OASIS.Logging.InfoColour` | number | `10` |
| `OASIS.Logging.WarningColour` | number | `14` |
| `OASIS.Logging.ErrorColour` | number | `12` |
| `OASIS.Logging.LogToFile` | bool | `false` |
| `OASIS.Logging.LogPath` | string | `"C:\\Users\\USER\\AppData\\Roaming\\NextGenSoftware\\OASIS"` |
| `OASIS.Logging.LogFileName` | string | `"C:\\Users\\USER\\AppData\\Roaming\\NextGenSoftware\\OASIS"` |
| `OASIS.Logging.MaxLogFileSize` | number | `1000000` |
| `OASIS.Logging.NumberOfRetriesToLogToFile` | number | `3` |
| `OASIS.Logging.RetryLoggingToFileEverySeconds` | number | `1` |
| `OASIS.Logging.InsertExtraNewLineAfterLogMessage` | bool | `false` |
| `OASIS.Logging.IndentLogMessagesBy` | number | `1` |
| `OASIS.ErrorHandling` | section |  |
| `OASIS.ErrorHandling.ShowStackTrace` | bool | `false` |
| `OASIS.ErrorHandling.ThrowExceptionsOnErrors` | bool | `false` |
| `OASIS.ErrorHandling.ThrowExceptionsOnWarnings` | bool | `false` |
| `OASIS.ErrorHandling.LogAllErrors` | bool | `true` |
| `OASIS.ErrorHandling.LogAllWarnings` | bool | `true` |
| `OASIS.ErrorHandling.ErrorHandlingBehaviour` | number | `1` |
| `OASIS.ErrorHandling.WarningHandlingBehaviour` | number | `1` |
| `OASIS.Security` | section |  |
| `OASIS.Security.HideVerificationToken` | bool | `true` |
| `OASIS.Security.StrictAvatarAvailabilityCheck` | bool | `false` |
| `OASIS.Security.HideRefreshTokens` | bool | `true` |
| `OASIS.Security.SecretKey` | string | `""` |
| `OASIS.Security.RecordIdKey` | string | `""` |
| `OASIS.Security.RemoveOldRefreshTokensAfterXDays` | number | `0` |
| `OASIS.Security.JwtTokenExpirationMinutes` | number | `15` |
| `OASIS.Security.RefreshTokenExpirationDays` | number | `7` |
| `OASIS.Security.DIDEnabled` | bool | `false` |
| `OASIS.Security.DIDChallengeStore` | section |  |
| `OASIS.Security.DIDChallengeStore.Provider` | string | `"InMemory"` |
| `OASIS.Security.DIDChallengeStore.RedisConnectionString` | string | `""` |
| `OASIS.Security.DIDChallengeStore.RedisKeyPrefix` | string | `"oasis:did:challenge:"` |
| `OASIS.Security.DIDChallengeStore.NonceTtlSeconds` | number | `300` |
| `OASIS.Security.AvatarPassword` | section |  |
| `OASIS.Security.AvatarPassword.BCryptEncryptionEnabled` | bool | `true` |
| `OASIS.Security.AvatarPassword.Rijndael256EncryptionEnabled` | bool | `false` |
| `OASIS.Security.AvatarPassword.Rijndael256Key` | string | `""` |
| `OASIS.Security.AvatarPassword.QuantumEncryptionEnabled` | bool | `false` |
| `OASIS.Security.AvatarPassword.QuantumEncryptionKey` | string | `""` |
| `OASIS.Security.AvatarPassword.AdditionalQueryableKeys` | list | `[]` |
| `OASIS.Security.OASISProviderPrivateKeys` | section |  |
| `OASIS.Security.OASISProviderPrivateKeys.BCryptEncryptionEnabled` | bool | `true` |
| `OASIS.Security.OASISProviderPrivateKeys.Rijndael256EncryptionEnabled` | bool | `false` |
| `OASIS.Security.OASISProviderPrivateKeys.Rijndael256Key` | string | `""` |
| `OASIS.Security.OASISProviderPrivateKeys.QuantumEncryptionEnabled` | bool | `false` |
| `OASIS.Security.OASISProviderPrivateKeys.QuantumEncryptionKey` | string | `""` |
| `OASIS.Security.OASISProviderPrivateKeys.AdditionalQueryableKeys` | list | `[]` |
| `OASIS.Security.HolonDataEncryption` | section |  |
| `OASIS.Security.HolonDataEncryption.BCryptEncryptionEnabled` | bool | `false` |
| `OASIS.Security.HolonDataEncryption.Rijndael256EncryptionEnabled` | bool | `false` |
| `OASIS.Security.HolonDataEncryption.Rijndael256Key` | string | `""` |
| `OASIS.Security.HolonDataEncryption.QuantumEncryptionEnabled` | bool | `false` |
| `OASIS.Security.HolonDataEncryption.QuantumEncryptionKey` | string | `""` |
| `OASIS.Security.HolonDataEncryption.AdditionalQueryableKeys` | list | `[]` |
| `OASIS.Security.Oidc` | section |  |
| `OASIS.Security.Oidc.Enabled` | bool | `false` |
| `OASIS.Security.Oidc.Issuer` | string | `""` |
| `OASIS.Security.Oidc.ProviderName` | string | `"OASIS"` |
| `OASIS.Security.Oidc.AuthorizationCodeLifetimeSeconds` | number | `60` |
| `OASIS.Security.Oidc.HubOrigins` | list | `[]` |
| `OASIS.Security.Oidc.Clients` | list | `[]` |
| `OASIS.Security.Oidc.SigningKeys` | list | `[]` |
| `OASIS.Security.HerzId` | section |  |
| `OASIS.Security.HerzId.Enabled` | bool | `false` |
| `OASIS.Security.HerzId.QeaPrivateSeed` | string | (secret: set per environment) |
| `OASIS.Security.HerzId.WiccianRegistryUrl` | string | `""` |
| `OASIS.Security.HerzId.WiccianApiKey` | string | `""` |
| `OASIS.Security.HerzId.AzureSpeakerRecognitionEndpoint` | string | `""` |
| `OASIS.Security.HerzId.AzureSpeakerRecognitionKey` | string | `""` |
| `OASIS.Security.HerzId.NewMemberVouches` | number | `12` |
| `OASIS.Security.HerzId.SequentialDigits` | number | `10` |
| `OASIS.Security.HerzId.QeaSealDisplayGlyph` | string | `"\u2726"` |
| `OASIS.Security.Biometric` | section |  |
| `OASIS.Security.Biometric.Enabled` | bool | `false` |
| `OASIS.Security.Biometric.VoiceEnabled` | bool | `false` |
| `OASIS.Security.Biometric.RequireForLogin` | bool | `false` |
| `OASIS.Security.Biometric.RequireForSensitiveOps` | bool | `false` |
| `OASIS.Security.Biometric.AzureSpeakerRecognitionEndpoint` | string | `""` |
| `OASIS.Security.Biometric.AzureSpeakerRecognitionKey` | string | `""` |
| `OASIS.Security.Biometric.VoiceVerificationMinScore` | number | `0.5` |
| `OASIS.Security.RequireApiKey` | bool | `false` |
| `OASIS.Security.ApiKey` | string | `""` |
| `OASIS.Security.RateLimiting` | section |  |
| `OASIS.Security.RateLimiting.Enabled` | bool | `true` |
| `OASIS.Security.RateLimiting.RequestsPerWindow` | number | `100` |
| `OASIS.Security.RateLimiting.WindowSeconds` | number | `60` |
| `OASIS.Security.RateLimiting.WindowSegments` | number | `6` |
| `OASIS.Security.RateLimiting.QueueLimit` | number | `0` |
| `OASIS.Security.TrustedProxyNetworks` | list | `["10.0.0.0/8", "172.16.0.0/12", "192.168.0.0/16", "100.64...` |
| `OASIS.Security.Mfa` | section |  |
| `OASIS.Security.Mfa.Enabled` | bool | `false` |
| `OASIS.Security.Mfa.Issuer` | string | `"OASIS"` |
| `OASIS.Security.Mfa.AvatarTypesThatCannotDisable` | list | `[]` |
| `OASIS.Security.Mfa.Apps` | list | `[]` |
| `OASIS.Security.Mfa.CodeDigits` | number | `6` |
| `OASIS.Security.Mfa.TimeStepSeconds` | number | `30` |
| `OASIS.Security.Mfa.AllowedDriftSteps` | number | `1` |
| `OASIS.Security.Mfa.ChallengeTtlSeconds` | number | `300` |
| `OASIS.Security.Mfa.MaxChallengeAttempts` | number | `5` |
| `OASIS.Security.Mfa.MaxFailedCodes` | number | `5` |
| `OASIS.Security.Mfa.CooldownSeconds` | number | `60` |
| `OASIS.Security.Mfa.MaxCooldownSeconds` | number | `3600` |
| `OASIS.Security.Mfa.RecoveryCodeCount` | number | `10` |
| `OASIS.Security.Mfa.EventRetentionDays` | number | `730` |
| `OASIS.Email` | section |  |
| `OASIS.Email.EmailFrom` | string | `""` |
| `OASIS.Email.SmtpHost` | string | `""` |
| `OASIS.Email.SmtpPort` | number | `25` |
| `OASIS.Email.SmtpUser` | string | `""` |
| `OASIS.Email.SmtpPass` | string | `""` |
| `OASIS.Email.DisableAllEmails` | bool | `true` |
| `OASIS.Email.SendVerificationEmail` | bool | `true` |
| `OASIS.Email.OASISWebSiteURL` | string | `"https://oportal.oasisomniverse.one"` |
| `OASIS.Email.PasswordResetReturnHosts` | list | `["https://oportal.oasisomniverse.one/reset-password.html"...` |
| `OASIS.Email.PasswordResetReturnHosts` | string[] | `["oportal.oasisomniverse.one", "dev.oportal.oasisomniverse.one", "portal.oasisomniverse.one", "piper.oasisomniverse.one"]` |
| `OASIS.Email.PasswordResetReturnHosts` | list | `["oportal.oasisomniverse.one", "dev.oportal.oasisomnivers...` |
| `OASIS.Email.ResendKey` | string | `""` |
| `OASIS.ONODE` | section |  |
| `OASIS.ONODE.HostProfile` | section |  |
| `OASIS.ONODE.HostProfile.Name` | string | `""` |
| `OASIS.ONODE.HostProfile.CanRunSidecars` | bool | `true` |
| `OASIS.ONODE.HostProfile.AllowedSidecars` | list | `[]` |
| `OASIS.ONODE.HostProfile.MaxMemoryMB` | number | `0` |
| `OASIS.ONODE.HostProfile.Architecture` | string | `"x64"` |
| `OASIS.ONODE.HostProfile.IdleSleep` | section |  |
| `OASIS.ONODE.HostProfile.IdleSleep.Enabled` | bool | `false` |
| `OASIS.ONODE.HostProfile.IdleSleep.IdleMinutes` | number | `5` |
| `OASIS.StorageProviders` | section |  |
| `OASIS.StorageProviders.LogSwitchingProviders` | bool | `true` |
| `OASIS.StorageProviders.ProviderMethodCallTimeOutSeconds` | number | `99` |
| `OASIS.StorageProviders.AvatarLoginTimeoutSeconds` | number | `10` |
| `OASIS.StorageProviders.ActivateProviderTimeOutSeconds` | number | `10` |
| `OASIS.StorageProviders.DectivateProviderTimeOutSeconds` | number | `10` |
| `OASIS.StorageProviders.AutoReplicationEnabled` | bool | `false` |
| `OASIS.StorageProviders.AutoFailOverEnabled` | bool | `true` |
| `OASIS.StorageProviders.AutoLoadBalanceEnabled` | bool | `false` |
| `OASIS.StorageProviders.AutoLoadBalanceReadPollIntervalMins` | number | `10` |
| `OASIS.StorageProviders.AutoLoadBalanceWritePollIntervalMins` | number | `10` |
| `OASIS.StorageProviders.AutoReplicationProviders` | string | `"MongoDBOASIS, ArbitrumOASIS, PolygonOASIS, RootstockOASI...` |
| `OASIS.StorageProviders.AutoLoadBalanceProviders` | string | `"MongoDBOASIS, ArbitrumOASIS, PolygonOASIS, RootstockOASI...` |
| `OASIS.StorageProviders.AutoFailOverProviders` | string | `"MongoDBOASIS, ArbitrumOASIS, LocalFileOASIS, SQLLiteDBOA...` |
| `OASIS.StorageProviders.AutoFailOverProvidersForAvatarLogin` | string | `"MongoDBOASIS"` |
| `OASIS.StorageProviders.AutoFailOverProvidersForCheckIfEmailAlreadyInUse` | string | `"MongoDBOASIS"` |
| `OASIS.StorageProviders.AutoFailOverProvidersForCheckIfUsernameAlreadyInUse` | string | `"MongoDBOASIS"` |
| `OASIS.StorageProviders.AutoFailOverProvidersForCheckIfOASISSystemAccountExists` | string | `"MongoDBOASIS"` |
| `OASIS.StorageProviders.AutoFailOverLocalProvidersEnabled` | bool | `true` |
| `OASIS.StorageProviders.AutoFailOverLocalProviders` | string | `"SQLLiteDBOASIS, MongoDBOASIS, LocalFileOASIS, HoloOASIS"` |
| `OASIS.StorageProviders.OASISProviderBootType` | string | `"Warm"` |
| `OASIS.StorageProviders.AzureCosmosDBOASIS` | section |  |
| `OASIS.StorageProviders.AzureCosmosDBOASIS.ConnectionMode` | string | `"External"` |
| `OASIS.StorageProviders.AzureCosmosDBOASIS.LocalAddress` | string | `""` |
| `OASIS.StorageProviders.AzureCosmosDBOASIS.ServiceEndpoint` | string | `""` |
| `OASIS.StorageProviders.AzureCosmosDBOASIS.AuthKey` | string | `""` |
| `OASIS.StorageProviders.AzureCosmosDBOASIS.DBName` | string | `""` |
| `OASIS.StorageProviders.AzureCosmosDBOASIS.CollectionNames` | string | `"avatars, avatarDetails, holons"` |
| `OASIS.StorageProviders.AzureCosmosDBOASIS.IsVersionControlEnabled` | bool | `false` |
| `OASIS.StorageProviders.AzureCosmosDBOASIS.NativeImportDatabaseName` | string | `""` |
| `OASIS.StorageProviders.AzureCosmosDBOASIS.NativeImportContainers` | string | `""` |
| `OASIS.StorageProviders.HoloOASIS` | section |  |
| `OASIS.StorageProviders.HoloOASIS.ConnectionMode` | string | `"External"` |
| `OASIS.StorageProviders.HoloOASIS.LocalAddress` | string | `""` |
| `OASIS.StorageProviders.HoloOASIS.UseLocalNode` | bool | `true` |
| `OASIS.StorageProviders.HoloOASIS.UseHoloNetwork` | bool | `true` |
| `OASIS.StorageProviders.HoloOASIS.HoloNetworkURI` | string | `"https://holo.host/"` |
| `OASIS.StorageProviders.HoloOASIS.HostedConductorNetwork` | string | `"Offline"` |
| `OASIS.StorageProviders.HoloOASIS.LocalNodeURI` | string | `"ws://localhost:8888"` |
| `OASIS.StorageProviders.HoloOASIS.HoloNETORMUseReflection` | bool | `false` |
| `OASIS.StorageProviders.HoloOASIS.STARBasePath` | string | `""` |
| `OASIS.StorageProviders.HoloOASIS.RustDNARSMTemplateFolder` | string | `"DNATemplates/RustDNATemplates/RSM"` |
| `OASIS.StorageProviders.HoloOASIS.RustTemplateLib` | string | `"core/lib.rs"` |
| `OASIS.StorageProviders.HoloOASIS.RustTemplateHolon` | string | `"core/holon.rs"` |
| `OASIS.StorageProviders.HoloOASIS.RustTemplateValidation` | string | `"core/validation.rs"` |
| `OASIS.StorageProviders.HoloOASIS.RustTemplateCreate` | string | `"crud/create.rs"` |
| `OASIS.StorageProviders.HoloOASIS.RustTemplateRead` | string | `"crud/read.rs"` |
| `OASIS.StorageProviders.HoloOASIS.RustTemplateUpdate` | string | `"crud/update.rs"` |
| `OASIS.StorageProviders.HoloOASIS.RustTemplateDelete` | string | `"crud/delete.rs"` |
| `OASIS.StorageProviders.HoloOASIS.RustTemplateList` | string | `"crud/list.rs"` |
| `OASIS.StorageProviders.HoloOASIS.RustTemplateInt` | string | `"types/int.rs"` |
| `OASIS.StorageProviders.HoloOASIS.RustTemplateString` | string | `"types/string.rs"` |
| `OASIS.StorageProviders.HoloOASIS.RustTemplateBool` | string | `"types/bool.rs"` |
| `OASIS.StorageProviders.HoloOASIS.RustDNAHolochain07TemplateFolder` | string | `"DNATemplates/RustDNATemplates/Holochain07"` |
| `OASIS.StorageProviders.HoloOASIS.HolochainVersion` | string | `"0.7.1"` |
| `OASIS.StorageProviders.HoloOASIS.BaseSTARPath` | string | `""` |
| `OASIS.StorageProviders.MongoDBOASIS` | section |  |
| `OASIS.StorageProviders.MongoDBOASIS.ConnectionMode` | string | `"External"` |
| `OASIS.StorageProviders.MongoDBOASIS.LocalAddress` | string | `""` |
| `OASIS.StorageProviders.MongoDBOASIS.DBName` | string | `"OASISAPI_DEV"` |
| `OASIS.StorageProviders.MongoDBOASIS.ConnectionString` | string | (secret: set per environment) |
| `OASIS.StorageProviders.MongoDBOASIS.NativeImportDBName` | string | `""` |
| `OASIS.StorageProviders.EOSIOOASIS` | section |  |
| `OASIS.StorageProviders.EOSIOOASIS.ConnectionMode` | string | `"External"` |
| `OASIS.StorageProviders.EOSIOOASIS.LocalAddress` | string | `""` |
| `OASIS.StorageProviders.EOSIOOASIS.AccountName` | string | `"oasis"` |
| `OASIS.StorageProviders.EOSIOOASIS.AccountPrivateKey` | string | `""` |
| `OASIS.StorageProviders.EOSIOOASIS.ChainId` | string | `""` |
| `OASIS.StorageProviders.EOSIOOASIS.ConnectionString` | string | (secret: set per environment) |
| `OASIS.StorageProviders.SEEDSOASIS` | section |  |
| `OASIS.StorageProviders.SEEDSOASIS.ConnectionMode` | string | `"External"` |
| `OASIS.StorageProviders.SEEDSOASIS.LocalAddress` | string | `""` |
| `OASIS.StorageProviders.SEEDSOASIS.ConnectionString` | string | (secret: set per environment) |
| `OASIS.StorageProviders.ThreeFoldOASIS` | section |  |
| `OASIS.StorageProviders.ThreeFoldOASIS.ConnectionMode` | string | `"External"` |
| `OASIS.StorageProviders.ThreeFoldOASIS.LocalAddress` | string | `""` |
| `OASIS.StorageProviders.ThreeFoldOASIS.ConnectionString` | string | `""` |
| `OASIS.StorageProviders.EthereumOASIS` | section |  |
| `OASIS.StorageProviders.EthereumOASIS.ConnectionMode` | string | `"External"` |
| `OASIS.StorageProviders.EthereumOASIS.LocalAddress` | string | `""` |
| `OASIS.StorageProviders.EthereumOASIS.ChainPrivateKey` | string | `""` |
| `OASIS.StorageProviders.EthereumOASIS.ChainId` | number | `0` |
| `OASIS.StorageProviders.EthereumOASIS.ContractAddress` | string | `""` |
| `OASIS.StorageProviders.EthereumOASIS.ConnectionString` | string | (secret: set per environment) |
| `OASIS.StorageProviders.EthereumOASIS.IsVersionControlEnabled` | bool | `false` |
| `OASIS.StorageProviders.EthereumOASIS.TokenEscrowContractAddress` | string | `""` |
| `OASIS.StorageProviders.ArbitrumOASIS` | section |  |
| `OASIS.StorageProviders.ArbitrumOASIS.ConnectionMode` | string | `"External"` |
| `OASIS.StorageProviders.ArbitrumOASIS.LocalAddress` | string | `""` |
| `OASIS.StorageProviders.ArbitrumOASIS.ChainPrivateKey` | string | `""` |
| `OASIS.StorageProviders.ArbitrumOASIS.ChainId` | number | `421614` |
| `OASIS.StorageProviders.ArbitrumOASIS.ContractAddress` | string | `"0xd56B495571Ea5793fC3960D6af86420dF161c50a"` |
| `OASIS.StorageProviders.ArbitrumOASIS.ConnectionString` | string | (secret: set per environment) |
| `OASIS.StorageProviders.ArbitrumOASIS.IsVersionControlEnabled` | bool | `false` |
| `OASIS.StorageProviders.ArbitrumOASIS.TokenEscrowContractAddress` | string | `""` |
| `OASIS.StorageProviders.RootstockOASIS` | section |  |
| `OASIS.StorageProviders.RootstockOASIS.ConnectionMode` | string | `"External"` |
| `OASIS.StorageProviders.RootstockOASIS.LocalAddress` | string | `""` |
| `OASIS.StorageProviders.RootstockOASIS.ChainPrivateKey` | string | `""` |
| `OASIS.StorageProviders.RootstockOASIS.ContractAddress` | string | `""` |
| `OASIS.StorageProviders.RootstockOASIS.Abi` | null | `null` |
| `OASIS.StorageProviders.RootstockOASIS.ConnectionString` | string | (secret: set per environment) |
| `OASIS.StorageProviders.RootstockOASIS.ChainId` | number | `30` |
| `OASIS.StorageProviders.PolygonOASIS` | section |  |
| `OASIS.StorageProviders.PolygonOASIS.ConnectionMode` | string | `"External"` |
| `OASIS.StorageProviders.PolygonOASIS.LocalAddress` | string | `""` |
| `OASIS.StorageProviders.PolygonOASIS.ChainPrivateKey` | string | `""` |
| `OASIS.StorageProviders.PolygonOASIS.ContractAddress` | string | `""` |
| `OASIS.StorageProviders.PolygonOASIS.Abi` | null | `null` |
| `OASIS.StorageProviders.PolygonOASIS.ConnectionString` | string | (secret: set per environment) |
| `OASIS.StorageProviders.PolygonOASIS.IsVersionControlEnabled` | bool | `false` |
| `OASIS.StorageProviders.PolygonOASIS.ChainId` | number | `137` |
| `OASIS.StorageProviders.PolygonOASIS.TokenEscrowContractAddress` | string | `""` |
| `OASIS.StorageProviders.SQLLiteDBOASIS` | section |  |
| `OASIS.StorageProviders.SQLLiteDBOASIS.ConnectionMode` | string | `"External"` |
| `OASIS.StorageProviders.SQLLiteDBOASIS.LocalAddress` | string | `""` |
| `OASIS.StorageProviders.SQLLiteDBOASIS.ConnectionString` | string | (secret: set per environment) |
| `OASIS.StorageProviders.SQLLiteDBOASIS.NativeImportConnectionString` | string | `""` |
| `OASIS.StorageProviders.IPFSOASIS` | section |  |
| `OASIS.StorageProviders.IPFSOASIS.ConnectionMode` | string | `"External"` |
| `OASIS.StorageProviders.IPFSOASIS.LocalAddress` | string | `""` |
| `OASIS.StorageProviders.IPFSOASIS.LookUpIPFSAddress` | string | `"QmV7AwEXdAG8r7CTjXRYpDk55aaSbWuNR9kpyycLkjLFE9"` |
| `OASIS.StorageProviders.IPFSOASIS.CatalogueRootPointerPath` | string | `""` |
| `OASIS.StorageProviders.IPFSOASIS.ConnectionString` | string | (secret: set per environment) |
| `OASIS.StorageProviders.IPFSOASIS.EnableCqlCidKeySets` | bool | `false` |
| `OASIS.StorageProviders.IPFSOASIS.NativeImportPaths` | string | `""` |
| `OASIS.StorageProviders.Neo4jOASIS` | section |  |
| `OASIS.StorageProviders.Neo4jOASIS.ConnectionMode` | string | `"External"` |
| `OASIS.StorageProviders.Neo4jOASIS.LocalAddress` | string | `""` |
| `OASIS.StorageProviders.Neo4jOASIS.Username` | string | `"neo4j"` |
| `OASIS.StorageProviders.Neo4jOASIS.Password` | string | `""` |
| `OASIS.StorageProviders.Neo4jOASIS.ConnectionString` | string | (secret: set per environment) |
| `OASIS.StorageProviders.Neo4jOASIS.NativeImportLabels` | string | `""` |
| `OASIS.StorageProviders.SolanaOASIS` | section |  |
| `OASIS.StorageProviders.SolanaOASIS.ConnectionMode` | string | `"External"` |
| `OASIS.StorageProviders.SolanaOASIS.LocalAddress` | string | `""` |
| `OASIS.StorageProviders.SolanaOASIS.WalletMnemonicWords` | string | `""` |
| `OASIS.StorageProviders.SolanaOASIS.PrivateKey` | string | `""` |
| `OASIS.StorageProviders.SolanaOASIS.PublicKey` | string | `""` |
| `OASIS.StorageProviders.SolanaOASIS.ConnectionString` | string | (secret: set per environment) |
| `OASIS.StorageProviders.SolanaOASIS.NativeImportPrograms` | string | `""` |
| `OASIS.StorageProviders.SolanaOASIS.DasRpcUrl` | string | `""` |
| `OASIS.StorageProviders.SolanaOASIS.MerkleTree` | string | `""` |
| `OASIS.StorageProviders.SolanaOASIS.NextMerkleTree` | string | `""` |
| `OASIS.StorageProviders.SolanaOASIS.CoreCollection` | string | `""` |
| `OASIS.StorageProviders.SolanaOASIS.PriorityFeeMicroLamports` | number | `10000` |
| `OASIS.StorageProviders.CargoOASIS` | section |  |
| `OASIS.StorageProviders.CargoOASIS.ConnectionMode` | string | `"External"` |
| `OASIS.StorageProviders.CargoOASIS.LocalAddress` | string | `""` |
| `OASIS.StorageProviders.CargoOASIS.SingingMessage` | string | `""` |
| `OASIS.StorageProviders.CargoOASIS.PrivateKey` | string | `""` |
| `OASIS.StorageProviders.CargoOASIS.HostUrl` | string | `""` |
| `OASIS.StorageProviders.CargoOASIS.ConnectionString` | string | `""` |
| `OASIS.StorageProviders.LocalFileOASIS` | section |  |
| `OASIS.StorageProviders.LocalFileOASIS.ConnectionMode` | string | `"External"` |
| `OASIS.StorageProviders.LocalFileOASIS.LocalAddress` | string | `""` |
| `OASIS.StorageProviders.LocalFileOASIS.FilePath` | string | `"wallets.json"` |
| `OASIS.StorageProviders.LocalFileOASIS.StorageDirectory` | string | `""` |
| `OASIS.StorageProviders.PinataOASIS` | section |  |
| `OASIS.StorageProviders.PinataOASIS.ConnectionMode` | string | `"External"` |
| `OASIS.StorageProviders.PinataOASIS.LocalAddress` | string | `""` |
| `OASIS.StorageProviders.PinataOASIS.ConnectionString` | string | (secret: set per environment) |
| `OASIS.StorageProviders.BitcoinOASIS` | section |  |
| `OASIS.StorageProviders.BitcoinOASIS.ConnectionMode` | string | `"External"` |
| `OASIS.StorageProviders.BitcoinOASIS.LocalAddress` | string | `""` |
| `OASIS.StorageProviders.BitcoinOASIS.RpcEndpoint` | string | `"https://api.blockcypher.com/v1/btc/main"` |
| `OASIS.StorageProviders.BitcoinOASIS.Network` | string | `"mainnet"` |
| `OASIS.StorageProviders.BitcoinOASIS.ConnectionString` | string | `""` |
| `OASIS.StorageProviders.CardanoOASIS` | section |  |
| `OASIS.StorageProviders.CardanoOASIS.ConnectionMode` | string | `"External"` |
| `OASIS.StorageProviders.CardanoOASIS.LocalAddress` | string | `""` |
| `OASIS.StorageProviders.CardanoOASIS.RpcEndpoint` | string | `"https://cardano-mainnet.blockfrost.io/api/v0"` |
| `OASIS.StorageProviders.CardanoOASIS.NetworkId` | string | `"mainnet"` |
| `OASIS.StorageProviders.CardanoOASIS.ProjectId` | string | `""` |
| `OASIS.StorageProviders.CardanoOASIS.ConnectionString` | string | `""` |
| `OASIS.StorageProviders.PolkadotOASIS` | section |  |
| `OASIS.StorageProviders.PolkadotOASIS.ConnectionMode` | string | `"External"` |
| `OASIS.StorageProviders.PolkadotOASIS.LocalAddress` | string | `""` |
| `OASIS.StorageProviders.PolkadotOASIS.RpcEndpoint` | string | `"wss://rpc.polkadot.io"` |
| `OASIS.StorageProviders.PolkadotOASIS.Network` | string | `"mainnet"` |
| `OASIS.StorageProviders.PolkadotOASIS.ConnectionString` | string | `""` |
| `OASIS.StorageProviders.PolkadotOASIS.GenesisHash` | string | `""` |
| `OASIS.StorageProviders.PolkadotOASIS.ChainPrivateKey` | string | `""` |
| `OASIS.StorageProviders.PolkadotOASIS.StorageContractAccountId` | string | `""` |
| `OASIS.StorageProviders.PolkadotOASIS.StorageCodeHash` | string | `""` |
| `OASIS.StorageProviders.PolkadotOASIS.StorageOwnerAccountId` | string | `""` |
| `OASIS.StorageProviders.BNBChainOASIS` | section |  |
| `OASIS.StorageProviders.BNBChainOASIS.ConnectionMode` | string | `"External"` |
| `OASIS.StorageProviders.BNBChainOASIS.LocalAddress` | string | `""` |
| `OASIS.StorageProviders.BNBChainOASIS.RpcEndpoint` | string | `"https://bsc-dataseed.binance.org"` |
| `OASIS.StorageProviders.BNBChainOASIS.NetworkId` | string | `"mainnet"` |
| `OASIS.StorageProviders.BNBChainOASIS.ChainId` | string | `"0x38"` |
| `OASIS.StorageProviders.BNBChainOASIS.ConnectionString` | string | `""` |
| `OASIS.StorageProviders.BNBChainOASIS.ChainPrivateKey` | string | `""` |
| `OASIS.StorageProviders.BNBChainOASIS.ContractAddress` | string | `""` |
| `OASIS.StorageProviders.FantomOASIS` | section |  |
| `OASIS.StorageProviders.FantomOASIS.ConnectionMode` | string | `"External"` |
| `OASIS.StorageProviders.FantomOASIS.LocalAddress` | string | `""` |
| `OASIS.StorageProviders.FantomOASIS.RpcEndpoint` | string | `"https://rpc.ftm.tools"` |
| `OASIS.StorageProviders.FantomOASIS.NetworkId` | string | `"mainnet"` |
| `OASIS.StorageProviders.FantomOASIS.ChainId` | string | `"0xfa"` |
| `OASIS.StorageProviders.FantomOASIS.ConnectionString` | string | `""` |
| `OASIS.StorageProviders.OptimismOASIS` | section |  |
| `OASIS.StorageProviders.OptimismOASIS.ConnectionMode` | string | `"External"` |
| `OASIS.StorageProviders.OptimismOASIS.LocalAddress` | string | `""` |
| `OASIS.StorageProviders.OptimismOASIS.RpcEndpoint` | string | `"https://mainnet.optimism.io"` |
| `OASIS.StorageProviders.OptimismOASIS.NetworkId` | string | `"mainnet"` |
| `OASIS.StorageProviders.OptimismOASIS.ChainId` | string | `"0xa"` |
| `OASIS.StorageProviders.OptimismOASIS.ConnectionString` | string | `""` |
| `OASIS.StorageProviders.ChainLinkOASIS` | section |  |
| `OASIS.StorageProviders.ChainLinkOASIS.ConnectionMode` | string | `"External"` |
| `OASIS.StorageProviders.ChainLinkOASIS.LocalAddress` | string | `""` |
| `OASIS.StorageProviders.ChainLinkOASIS.RpcEndpoint` | string | `"https://mainnet.infura.io/v3/YOUR_PROJECT_ID"` |
| `OASIS.StorageProviders.ChainLinkOASIS.NetworkId` | string | `"mainnet"` |
| `OASIS.StorageProviders.ChainLinkOASIS.ChainId` | string | `"0x1"` |
| `OASIS.StorageProviders.ChainLinkOASIS.ConnectionString` | string | `""` |
| `OASIS.StorageProviders.ElrondOASIS` | section |  |
| `OASIS.StorageProviders.ElrondOASIS.ConnectionMode` | string | `"External"` |
| `OASIS.StorageProviders.ElrondOASIS.LocalAddress` | string | `""` |
| `OASIS.StorageProviders.ElrondOASIS.RpcEndpoint` | string | `"https://api.elrond.com"` |
| `OASIS.StorageProviders.ElrondOASIS.Network` | string | `"mainnet"` |
| `OASIS.StorageProviders.ElrondOASIS.ChainId` | string | `"1"` |
| `OASIS.StorageProviders.ElrondOASIS.ConnectionString` | string | `""` |
| `OASIS.StorageProviders.AptosOASIS` | section |  |
| `OASIS.StorageProviders.AptosOASIS.ConnectionMode` | string | `"External"` |
| `OASIS.StorageProviders.AptosOASIS.LocalAddress` | string | `""` |
| `OASIS.StorageProviders.AptosOASIS.RpcEndpoint` | string | `"https://fullnode.mainnet.aptoslabs.com"` |
| `OASIS.StorageProviders.AptosOASIS.Network` | string | `"mainnet"` |
| `OASIS.StorageProviders.AptosOASIS.ChainId` | string | `"1"` |
| `OASIS.StorageProviders.AptosOASIS.PrivateKey` | string | `""` |
| `OASIS.StorageProviders.AptosOASIS.ContractAddress` | string | `"0x1"` |
| `OASIS.StorageProviders.AptosOASIS.ConnectionString` | string | `""` |
| `OASIS.StorageProviders.TRONOASIS` | section |  |
| `OASIS.StorageProviders.TRONOASIS.ConnectionMode` | string | `"External"` |
| `OASIS.StorageProviders.TRONOASIS.LocalAddress` | string | `""` |
| `OASIS.StorageProviders.TRONOASIS.RpcEndpoint` | string | `"https://api.trongrid.io"` |
| `OASIS.StorageProviders.TRONOASIS.Network` | string | `"mainnet"` |
| `OASIS.StorageProviders.TRONOASIS.ChainId` | string | `"0x2b6653dc"` |
| `OASIS.StorageProviders.TRONOASIS.ConnectionString` | string | `""` |
| `OASIS.StorageProviders.TRONOASIS.StorageContractAddress` | string | `""` |
| `OASIS.StorageProviders.TRONOASIS.StorageOwnerAddress` | string | `""` |
| `OASIS.StorageProviders.TRONOASIS.StorageSigningKeyEnvironmentVariable` | string | `"OASIS_TRON_STORAGE_PRIVATE_KEY"` |
| `OASIS.StorageProviders.TRONOASIS.StorageEncryptionKeyEnvironmentVariable` | string | `"OASIS_TRON_STORAGE_ENCRYPTION_KEY"` |
| `OASIS.StorageProviders.TRONOASIS.ContractFeeLimitSun` | number | `100000000` |
| `OASIS.StorageProviders.TRONOASIS.ContractAddress` | string | `""` |
| `OASIS.StorageProviders.TRONOASIS.BridgePoolWalletAddress` | string | `""` |
| `OASIS.StorageProviders.TRONOASIS.EscrowContractAddress` | string | `""` |
| `OASIS.StorageProviders.TRONOASIS.IdBoundTokenEscrow` | section |  |
| `OASIS.StorageProviders.TRONOASIS.IdBoundTokenEscrow.ContractAddress` | string | `""` |
| `OASIS.StorageProviders.TRONOASIS.IdBoundTokenEscrow.RuntimeSha256` | string | `""` |
| `OASIS.StorageProviders.TRONOASIS.FullNodeGrpcEndpoint` | string | `""` |
| `OASIS.StorageProviders.TRONOASIS.SolidityNodeGrpcEndpoint` | string | `""` |
| `OASIS.StorageProviders.TRONOASIS.GenesisBlockId` | string | `""` |
| `OASIS.StorageProviders.TRONOASIS.SigningKeyEnvironmentVariable` | string | `"OASIS_TRON_PRIVATE_KEY"` |
| `OASIS.StorageProviders.TRONOASIS.ApiKeyEnvironmentVariable` | string | `"OASIS_TRON_API_KEY"` |
| `OASIS.StorageProviders.HashgraphOASIS` | section |  |
| `OASIS.StorageProviders.HashgraphOASIS.ConnectionMode` | string | `"External"` |
| `OASIS.StorageProviders.HashgraphOASIS.LocalAddress` | string | `""` |
| `OASIS.StorageProviders.HashgraphOASIS.RpcEndpoint` | string | `"https://mainnet-public.mirrornode.hedera.com"` |
| `OASIS.StorageProviders.HashgraphOASIS.Network` | string | `"mainnet"` |
| `OASIS.StorageProviders.HashgraphOASIS.ChainId` | string | `"0"` |
| `OASIS.StorageProviders.HashgraphOASIS.ConnectionString` | string | `""` |
| `OASIS.StorageProviders.HashgraphOASIS.BridgePoolAccountId` | string | `""` |
| `OASIS.StorageProviders.HashgraphOASIS.BridgePoolSigningKeyEnvironmentVariable` | string | `"OASIS_HEDERA_BRIDGE_POOL_PRIVATE_KEY"` |
| `OASIS.StorageProviders.HashgraphOASIS.RawTransferAccountId` | string | `""` |
| `OASIS.StorageProviders.HashgraphOASIS.RawTransferSigningKeyEnvironmentVariable` | string | `"OASIS_HEDERA_RAW_TRANSFER_PRIVATE_KEY"` |
| `OASIS.StorageProviders.HashgraphOASIS.NftEscrowContractId` | string | `""` |
| `OASIS.StorageProviders.HashgraphOASIS.NftEscrowRuntimeCodeHash` | string | `""` |
| `OASIS.StorageProviders.HashgraphOASIS.NftEscrowGasLimit` | number | `0` |
| `OASIS.StorageProviders.HashgraphOASIS.NftEscrowMaxFeeTinybars` | number | `0` |
| `OASIS.StorageProviders.HashgraphOASIS.TokenEscrowContractId` | string | `""` |
| `OASIS.StorageProviders.HashgraphOASIS.TokenEscrowProtocol` | string | `"aggregate-v1"` |
| `OASIS.StorageProviders.HashgraphOASIS.TokenEscrowRuntimeCodeHash` | string | `""` |
| `OASIS.StorageProviders.HashgraphOASIS.TokenEscrowGasLimit` | number | `0` |
| `OASIS.StorageProviders.HashgraphOASIS.TokenEscrowMaxFeeTinybars` | number | `0` |
| `OASIS.StorageProviders.HashgraphOASIS.StorageContractId` | string | `""` |
| `OASIS.StorageProviders.HashgraphOASIS.StorageOperatorAccountId` | string | `""` |
| `OASIS.StorageProviders.HashgraphOASIS.StorageSigningKeyType` | string | `"der"` |
| `OASIS.StorageProviders.HashgraphOASIS.StorageSigningKeyEnvironmentVariable` | string | `"OASIS_HEDERA_STORAGE_PRIVATE_KEY"` |
| `OASIS.StorageProviders.HashgraphOASIS.StorageEncryptionKeyEnvironmentVariable` | string | `"OASIS_HEDERA_STORAGE_ENCRYPTION_KEY"` |
| `OASIS.StorageProviders.HashgraphOASIS.StorageGasLimit` | number | `0` |
| `OASIS.StorageProviders.HashgraphOASIS.StorageMaxFeeTinybars` | number | `0` |
| `OASIS.StorageProviders.HashgraphOASIS.StorageQueryPreparation` | section |  |
| `OASIS.StorageProviders.HashgraphOASIS.StorageQueryPreparation.AuthorizedNodeAccountIds` | null | `null` |
| `OASIS.StorageProviders.HashgraphOASIS.StorageQueryPreparation.MaxPaymentTinybars` | number | `0` |
| `OASIS.StorageProviders.HashgraphOASIS.StorageQueryPreparation.MaxTransactionFeeTinybars` | number | `0` |
| `OASIS.StorageProviders.HashgraphOASIS.StorageQueryPreparation.MaximumRequestsPerInvocation` | number | `64` |
| `OASIS.StorageProviders.HashgraphOASIS.StorageQueryPreparation.PersistenceTimeoutMs` | number | `10000` |
| `OASIS.StorageProviders.HashgraphOASIS.ConsensusNodes` | section |  |
| `OASIS.StorageProviders.AvalancheOASIS` | section |  |
| `OASIS.StorageProviders.AvalancheOASIS.ConnectionMode` | string | `"External"` |
| `OASIS.StorageProviders.AvalancheOASIS.LocalAddress` | string | `""` |
| `OASIS.StorageProviders.AvalancheOASIS.RpcEndpoint` | string | `"https://api.avax.network/ext/bc/C/rpc"` |
| `OASIS.StorageProviders.AvalancheOASIS.ChainPrivateKey` | string | `""` |
| `OASIS.StorageProviders.AvalancheOASIS.ChainId` | string | `"0xa86a"` |
| `OASIS.StorageProviders.AvalancheOASIS.ContractAddress` | string | `""` |
| `OASIS.StorageProviders.AvalancheOASIS.NetworkId` | string | `"43114"` |
| `OASIS.StorageProviders.AvalancheOASIS.ConnectionString` | string | `""` |
| `OASIS.StorageProviders.CosmosBlockChainOASIS` | section |  |
| `OASIS.StorageProviders.CosmosBlockChainOASIS.ConnectionMode` | string | `"External"` |
| `OASIS.StorageProviders.CosmosBlockChainOASIS.LocalAddress` | string | `""` |
| `OASIS.StorageProviders.CosmosBlockChainOASIS.StorageEncryptionKeyEnvironmentVariable` | string | `"OASIS_COSMOS_STORAGE_ENCRYPTION_KEY"` |
| `OASIS.StorageProviders.CosmosBlockChainOASIS.RpcEndpoint` | string | `"https://cosmos-rpc.polkachu.com"` |
| `OASIS.StorageProviders.CosmosBlockChainOASIS.Network` | string | `"mainnet"` |
| `OASIS.StorageProviders.CosmosBlockChainOASIS.ChainId` | string | `"cosmoshub-4"` |
| `OASIS.StorageProviders.CosmosBlockChainOASIS.ConnectionString` | string | `""` |
| `OASIS.StorageProviders.CosmosBlockChainOASIS.MaximumFeeUnitsByDenomination` | section |  |
| `OASIS.StorageProviders.CosmosBlockChainOASIS.IdBoundTokenEscrow` | section |  |
| `OASIS.StorageProviders.CosmosBlockChainOASIS.IdBoundTokenEscrow.ContractAddress` | string | `""` |
| `OASIS.StorageProviders.CosmosBlockChainOASIS.IdBoundTokenEscrow.CodeSha256` | string | `""` |
| `OASIS.StorageProviders.CosmosBlockChainOASIS.PrivateKey` | string | `""` |
| `OASIS.StorageProviders.CosmosBlockChainOASIS.ContractAddress` | string | `""` |
| `OASIS.StorageProviders.CosmosBlockChainOASIS.AddressPrefix` | string | `"cosmos"` |
| `OASIS.StorageProviders.CosmosBlockChainOASIS.GasPrice` | string | `"0.025uatom"` |
| `OASIS.StorageProviders.CosmosBlockChainOASIS.NativeDenom` | string | `"uatom"` |
| `OASIS.StorageProviders.CosmosBlockChainOASIS.NativeDecimals` | number | `6` |
| `OASIS.StorageProviders.NEAROASIS` | section |  |
| `OASIS.StorageProviders.NEAROASIS.ConnectionMode` | string | `"External"` |
| `OASIS.StorageProviders.NEAROASIS.LocalAddress` | string | `""` |
| `OASIS.StorageProviders.NEAROASIS.RpcEndpoint` | string | `"https://rpc.mainnet.near.org"` |
| `OASIS.StorageProviders.NEAROASIS.Network` | string | `"mainnet"` |
| `OASIS.StorageProviders.NEAROASIS.ChainId` | string | `"mainnet"` |
| `OASIS.StorageProviders.NEAROASIS.ConnectionString` | string | `""` |
| `OASIS.StorageProviders.NEAROASIS.ContractAddress` | string | `"oasis.near"` |
| `OASIS.StorageProviders.NEAROASIS.AccountId` | string | `""` |
| `OASIS.StorageProviders.NEAROASIS.PrivateKey` | string | `""` |
| `OASIS.StorageProviders.BaseOASIS` | section |  |
| `OASIS.StorageProviders.BaseOASIS.ConnectionMode` | string | `"External"` |
| `OASIS.StorageProviders.BaseOASIS.LocalAddress` | string | `""` |
| `OASIS.StorageProviders.BaseOASIS.RpcEndpoint` | string | `"https://mainnet.base.org"` |
| `OASIS.StorageProviders.BaseOASIS.NetworkId` | string | `"mainnet"` |
| `OASIS.StorageProviders.BaseOASIS.ChainId` | string | `"0x2105"` |
| `OASIS.StorageProviders.BaseOASIS.ChainPrivateKey` | string | `""` |
| `OASIS.StorageProviders.BaseOASIS.ContractAddress` | string | `""` |
| `OASIS.StorageProviders.BaseOASIS.ConnectionString` | string | `""` |
| `OASIS.StorageProviders.SuiOASIS` | section |  |
| `OASIS.StorageProviders.SuiOASIS.ConnectionMode` | string | `"External"` |
| `OASIS.StorageProviders.SuiOASIS.LocalAddress` | string | `""` |
| `OASIS.StorageProviders.SuiOASIS.StorageEncryptionKeyEnvironmentVariable` | string | `"OASIS_SUI_STORAGE_ENCRYPTION_KEY"` |
| `OASIS.StorageProviders.SuiOASIS.RpcEndpoint` | string | `"https://fullnode.mainnet.sui.io:443"` |
| `OASIS.StorageProviders.SuiOASIS.Network` | string | `"mainnet"` |
| `OASIS.StorageProviders.SuiOASIS.ChainId` | string | `"mainnet"` |
| `OASIS.StorageProviders.SuiOASIS.ContractAddress` | string | `""` |
| `OASIS.StorageProviders.SuiOASIS.ConnectionString` | string | `""` |
| `OASIS.StorageProviders.SuiOASIS.MaximumGasBudgetMist` | string | `""` |
| `OASIS.StorageProviders.SuiOASIS.IdBoundTokenEscrow` | section |  |
| `OASIS.StorageProviders.SuiOASIS.IdBoundTokenEscrow.EscrowObjectId` | string | `""` |
| `OASIS.StorageProviders.SuiOASIS.PrivateKey` | string | `""` |
| `OASIS.StorageProviders.SuiOASIS.StorageObjectId` | string | `""` |
| `OASIS.StorageProviders.SuiOASIS.CurrencyObjectId` | string | `""` |
| `OASIS.StorageProviders.MoralisOASIS` | section |  |
| `OASIS.StorageProviders.MoralisOASIS.ConnectionMode` | string | `"External"` |
| `OASIS.StorageProviders.MoralisOASIS.LocalAddress` | string | `""` |
| `OASIS.StorageProviders.MoralisOASIS.ApiKey` | string | `""` |
| `OASIS.StorageProviders.MoralisOASIS.RpcEndpoint` | string | `"https://speedy-nodes-nyc.moralis.io/YOUR_API_KEY/eth/mai...` |
| `OASIS.StorageProviders.MoralisOASIS.Network` | string | `"mainnet"` |
| `OASIS.StorageProviders.MoralisOASIS.ConnectionString` | string | `""` |
| `OASIS.StorageProviders.TelosOASIS` | section |  |
| `OASIS.StorageProviders.TelosOASIS.ConnectionMode` | string | `"External"` |
| `OASIS.StorageProviders.TelosOASIS.LocalAddress` | string | `""` |
| `OASIS.StorageProviders.TelosOASIS.RpcEndpoint` | string | `"https://api.telos.net"` |
| `OASIS.StorageProviders.TelosOASIS.Network` | string | `"mainnet"` |
| `OASIS.StorageProviders.TelosOASIS.ChainId` | string | `"4667b205c6838ef70ff7988f6e8257e8be0e1284a2f59699054a018f...` |
| `OASIS.StorageProviders.TelosOASIS.ConnectionString` | string | `""` |
| `OASIS.StorageProviders.TelosOASIS.AccountName` | string | `""` |
| `OASIS.StorageProviders.TelosOASIS.AccountPrivateKey` | string | `""` |
| `OASIS.StorageProviders.ActivityPubOASIS` | section |  |
| `OASIS.StorageProviders.ActivityPubOASIS.ConnectionMode` | string | `"External"` |
| `OASIS.StorageProviders.ActivityPubOASIS.LocalAddress` | string | `""` |
| `OASIS.StorageProviders.ActivityPubOASIS.BaseUrl` | string | `"https://mastodon.social"` |
| `OASIS.StorageProviders.ActivityPubOASIS.UserAgent` | string | `"OASIS/1.0"` |
| `OASIS.StorageProviders.ActivityPubOASIS.AcceptHeader` | string | `"application/activity+json"` |
| `OASIS.StorageProviders.ActivityPubOASIS.TimeoutSeconds` | number | `30` |
| `OASIS.StorageProviders.ActivityPubOASIS.EnableCaching` | bool | `true` |
| `OASIS.StorageProviders.ActivityPubOASIS.CacheExpirationMinutes` | number | `15` |
| `OASIS.StorageProviders.ActivityPubOASIS.ConnectionString` | string | `""` |
| `OASIS.StorageProviders.ActivityPubOASIS.EnableCqlStatusKeySets` | bool | `false` |
| `OASIS.StorageProviders.ActivityPubOASIS.AccessTokenEnvironmentVariable` | string | `""` |
| `OASIS.StorageProviders.GoogleCloudOASIS` | section |  |
| `OASIS.StorageProviders.GoogleCloudOASIS.ConnectionMode` | string | `"External"` |
| `OASIS.StorageProviders.GoogleCloudOASIS.LocalAddress` | string | `""` |
| `OASIS.StorageProviders.GoogleCloudOASIS.ProjectId` | string | `"YOUR_PROJECT_ID"` |
| `OASIS.StorageProviders.GoogleCloudOASIS.BucketName` | string | `"oasis-storage"` |
| `OASIS.StorageProviders.GoogleCloudOASIS.CredentialsPath` | string | `"path/to/credentials.json"` |
| `OASIS.StorageProviders.GoogleCloudOASIS.FirestoreDatabaseId` | string | `"oasis-db"` |
| `OASIS.StorageProviders.GoogleCloudOASIS.BigQueryDatasetId` | string | `"oasis_data"` |
| `OASIS.StorageProviders.GoogleCloudOASIS.EnableStorage` | bool | `true` |
| `OASIS.StorageProviders.GoogleCloudOASIS.EnableFirestore` | bool | `true` |
| `OASIS.StorageProviders.GoogleCloudOASIS.EnableBigQuery` | bool | `true` |
| `OASIS.StorageProviders.GoogleCloudOASIS.ConnectionString` | string | `""` |
| `OASIS.StorageProviders.GoogleCloudOASIS.IsVersionControlEnabled` | bool | `false` |
| `OASIS.StorageProviders.ZkSyncOASIS` | section |  |
| `OASIS.StorageProviders.ZkSyncOASIS.ConnectionMode` | string | `"External"` |
| `OASIS.StorageProviders.ZkSyncOASIS.LocalAddress` | string | `""` |
| `OASIS.StorageProviders.ZkSyncOASIS.RpcEndpoint` | string | `"https://mainnet.era.zksync.io"` |
| `OASIS.StorageProviders.ZkSyncOASIS.NetworkId` | string | `"mainnet"` |
| `OASIS.StorageProviders.ZkSyncOASIS.ChainId` | string | `"0x144"` |
| `OASIS.StorageProviders.ZkSyncOASIS.ChainPrivateKey` | string | `""` |
| `OASIS.StorageProviders.ZkSyncOASIS.ContractAddress` | string | `""` |
| `OASIS.StorageProviders.LineaOASIS` | section |  |
| `OASIS.StorageProviders.LineaOASIS.ConnectionMode` | string | `"External"` |
| `OASIS.StorageProviders.LineaOASIS.LocalAddress` | string | `""` |
| `OASIS.StorageProviders.LineaOASIS.RpcEndpoint` | string | `"https://rpc.linea.build"` |
| `OASIS.StorageProviders.LineaOASIS.NetworkId` | string | `"mainnet"` |
| `OASIS.StorageProviders.LineaOASIS.ChainId` | string | `"0xe708"` |
| `OASIS.StorageProviders.LineaOASIS.ChainPrivateKey` | string | `""` |
| `OASIS.StorageProviders.LineaOASIS.ContractAddress` | string | `""` |
| `OASIS.StorageProviders.ScrollOASIS` | section |  |
| `OASIS.StorageProviders.ScrollOASIS.ConnectionMode` | string | `"External"` |
| `OASIS.StorageProviders.ScrollOASIS.LocalAddress` | string | `""` |
| `OASIS.StorageProviders.ScrollOASIS.RpcEndpoint` | string | `"https://rpc.scroll.io"` |
| `OASIS.StorageProviders.ScrollOASIS.NetworkId` | string | `"mainnet"` |
| `OASIS.StorageProviders.ScrollOASIS.ChainId` | string | `"0x82750"` |
| `OASIS.StorageProviders.ScrollOASIS.ChainPrivateKey` | string | `""` |
| `OASIS.StorageProviders.ScrollOASIS.ContractAddress` | string | `""` |
| `OASIS.StorageProviders.XRPLOASIS` | section |  |
| `OASIS.StorageProviders.XRPLOASIS.ConnectionMode` | string | `"External"` |
| `OASIS.StorageProviders.XRPLOASIS.LocalAddress` | string | `""` |
| `OASIS.StorageProviders.XRPLOASIS.RpcEndpoint` | string | `"https://s1.ripple.com:51234"` |
| `OASIS.StorageProviders.XRPLOASIS.Network` | string | `"mainnet"` |
| `OASIS.StorageProviders.XRPLOASIS.ArchiveAccount` | string | `"rXXXXXXXXXXXXXXXXXXXXXXXXXXXXXXXX"` |
| `OASIS.StorageProviders.ArweaveOASIS` | section |  |
| `OASIS.StorageProviders.ArweaveOASIS.ConnectionMode` | string | `"External"` |
| `OASIS.StorageProviders.ArweaveOASIS.LocalAddress` | string | `""` |
| `OASIS.StorageProviders.ArweaveOASIS.ConnectionString` | string | `""` |
| `OASIS.StorageProviders.AztecOASIS` | section |  |
| `OASIS.StorageProviders.AztecOASIS.ConnectionMode` | string | `"External"` |
| `OASIS.StorageProviders.AztecOASIS.LocalAddress` | string | `""` |
| `OASIS.StorageProviders.AztecOASIS.ApiBaseUrl` | string | `"http://localhost:8080"` |
| `OASIS.StorageProviders.AztecOASIS.ApiKey` | string | `""` |
| `OASIS.StorageProviders.AztecOASIS.BridgeContractAddress` | string | `""` |
| `OASIS.StorageProviders.AztecOASIS.OperatorAccountAlias` | string | `"oasis_operator"` |
| `OASIS.StorageProviders.AztecOASIS.Network` | string | `"sandbox"` |
| `OASIS.StorageProviders.AztecOASIS.ConnectionString` | string | `""` |
| `OASIS.StorageProviders.AWSOASIS` | section |  |
| `OASIS.StorageProviders.AWSOASIS.ConnectionMode` | string | `"External"` |
| `OASIS.StorageProviders.AWSOASIS.LocalAddress` | string | `""` |
| `OASIS.StorageProviders.AWSOASIS.IsVersionControlEnabled` | bool | `false` |
| `OASIS.StorageProviders.AWSOASIS.Region` | string | `"us-east-1"` |
| `OASIS.StorageProviders.AWSOASIS.AccessKey` | string | `""` |
| `OASIS.StorageProviders.AWSOASIS.SecretKey` | string | `""` |
| `OASIS.StorageProviders.AWSOASIS.SessionToken` | string | `""` |
| `OASIS.StorageProviders.AWSOASIS.UseDefaultCredentials` | bool | `false` |
| `OASIS.StorageProviders.AWSOASIS.ServiceUrl` | string | `""` |
| `OASIS.StorageProviders.AWSOASIS.ConnectionString` | string | `""` |
| `OASIS.StorageProviders.AWSS3OASIS` | section |  |
| `OASIS.StorageProviders.AWSS3OASIS.ConnectionMode` | string | `"External"` |
| `OASIS.StorageProviders.AWSS3OASIS.LocalAddress` | string | `""` |
| `OASIS.StorageProviders.AWSS3OASIS.Region` | string | `""` |
| `OASIS.StorageProviders.AWSS3OASIS.BucketName` | string | `""` |
| `OASIS.StorageProviders.AWSS3OASIS.KeyPrefix` | string | `"oasis/"` |
| `OASIS.StorageProviders.AWSS3OASIS.AccessKey` | string | `""` |
| `OASIS.StorageProviders.AWSS3OASIS.SecretKey` | string | `""` |
| `OASIS.StorageProviders.AWSS3OASIS.SessionToken` | string | `""` |
| `OASIS.StorageProviders.AWSS3OASIS.UseDefaultCredentials` | bool | `false` |
| `OASIS.StorageProviders.AWSS3OASIS.StorageEncryptionKeyEnvironmentVariable` | string | `"OASIS_AWS_S3_STORAGE_ENCRYPTION_KEY"` |
| `OASIS.StorageProviders.AWSS3OASIS.IsVersionControlEnabled` | bool | `false` |
| `OASIS.StorageProviders.AWSS3OASIS.PublicObjectMetadataOnly` | bool | `false` |
| `OASIS.StorageProviders.AWSS3OASIS.PublicObjectMetadataKeys` | list | `[]` |
| `OASIS.StorageProviders.AWSS3OASIS.PublicObjectMetadataOwner` | string | `"00000000-0000-0000-0000-000000000000"` |
| `OASIS.StorageProviders.AWSS3OASIS.ConnectionString` | string | `""` |
| `OASIS.StorageProviders.AzureStorageOASIS` | section |  |
| `OASIS.StorageProviders.AzureStorageOASIS.ConnectionMode` | string | `"External"` |
| `OASIS.StorageProviders.AzureStorageOASIS.LocalAddress` | string | `""` |
| `OASIS.StorageProviders.AzureStorageOASIS.IsVersionControlEnabled` | bool | `false` |
| `OASIS.StorageProviders.AzureStorageOASIS.HolonContainer` | string | `"oasis-holons"` |
| `OASIS.StorageProviders.AzureStorageOASIS.AvatarContainer` | string | `"oasis-avatars"` |
| `OASIS.StorageProviders.AzureStorageOASIS.AvatarDetailContainer` | string | `"oasis-avatar-details"` |
| `OASIS.StorageProviders.AzureStorageOASIS.ConnectionString` | string | `""` |
| `OASIS.StorageProviders.SQLServerDBOASIS` | section |  |
| `OASIS.StorageProviders.SQLServerDBOASIS.ConnectionMode` | string | `"External"` |
| `OASIS.StorageProviders.SQLServerDBOASIS.LocalAddress` | string | `""` |
| `OASIS.StorageProviders.SQLServerDBOASIS.ConnectionString` | string | `""` |
| `OASIS.StorageProviders.OracleDBOASIS` | section |  |
| `OASIS.StorageProviders.OracleDBOASIS.ConnectionMode` | string | `"External"` |
| `OASIS.StorageProviders.OracleDBOASIS.LocalAddress` | string | `""` |
| `OASIS.StorageProviders.OracleDBOASIS.IsVersionControlEnabled` | bool | `false` |
| `OASIS.StorageProviders.OracleDBOASIS.ConnectionString` | string | `""` |
| `OASIS.StorageProviders.OracleObjectStorageOASIS` | section |  |
| `OASIS.StorageProviders.OracleObjectStorageOASIS.ConnectionMode` | string | `"External"` |
| `OASIS.StorageProviders.OracleObjectStorageOASIS.LocalAddress` | string | `""` |
| `OASIS.StorageProviders.OracleObjectStorageOASIS.ConfigFilePath` | string | `""` |
| `OASIS.StorageProviders.OracleObjectStorageOASIS.ProfileName` | string | `"DEFAULT"` |
| `OASIS.StorageProviders.OracleObjectStorageOASIS.RegionId` | string | `""` |
| `OASIS.StorageProviders.OracleObjectStorageOASIS.NamespaceName` | string | `""` |
| `OASIS.StorageProviders.OracleObjectStorageOASIS.BucketName` | string | `""` |
| `OASIS.StorageProviders.OracleObjectStorageOASIS.KeyPrefix` | string | `"oasis/"` |
| `OASIS.StorageProviders.OracleObjectStorageOASIS.StorageEncryptionKeyEnvironmentVariable` | string | `"OASIS_ORACLE_OBJECT_STORAGE_ENCRYPTION_KEY"` |
| `OASIS.StorageProviders.OracleObjectStorageOASIS.IsVersionControlEnabled` | bool | `false` |
| `OASIS.StorageProviders.OracleObjectStorageOASIS.ConnectionString` | string | `""` |
| `OASIS.StorageProviders.SOLIDOASIS` | section |  |
| `OASIS.StorageProviders.SOLIDOASIS.ConnectionMode` | string | `"External"` |
| `OASIS.StorageProviders.SOLIDOASIS.LocalAddress` | string | `""` |
| `OASIS.StorageProviders.SOLIDOASIS.EnableCqlRecordKeySets` | bool | `false` |
| `OASIS.StorageProviders.SOLIDOASIS.IsVersionControlEnabled` | bool | `false` |
| `OASIS.StorageProviders.SOLIDOASIS.PodRoot` | string | `""` |
| `OASIS.StorageProviders.SOLIDOASIS.NativeImportContainers` | string | `""` |
| `OASIS.StorageProviders.SOLIDOASIS.AuthenticationMode` | string | `"DpopClientCredentials"` |
| `OASIS.StorageProviders.SOLIDOASIS.TokenEndpoint` | string | `""` |
| `OASIS.StorageProviders.SOLIDOASIS.ClientId` | string | `""` |
| `OASIS.StorageProviders.SOLIDOASIS.StorageKeyEnvironmentVariable` | string | `"OASIS_SOLID_STORAGE_KEY"` |
| `OASIS.StorageProviders.SOLIDOASIS.ClientSecretEnvironmentVariable` | string | `"OASIS_SOLID_CLIENT_SECRET"` |
| `OASIS.StorageProviders.SOLIDOASIS.BearerTokenEnvironmentVariable` | string | `"OASIS_SOLID_BEARER_TOKEN"` |
| `OASIS.StorageProviders.SOLIDOASIS.ConnectionString` | string | `""` |
| `OASIS.HyperDriveMode` | string | `"Legacy"` |
| `OASIS.ReplicationRules` | section |  |
| `OASIS.ReplicationRules.Mode` | string | `"Auto"` |
| `OASIS.ReplicationRules.IsEnabled` | bool | `true` |
| `OASIS.ReplicationRules.MaxReplicationsPerMonth` | number | `1000` |
| `OASIS.ReplicationRules.CostThreshold` | number | `10.0` |
| `OASIS.ReplicationRules.FreeProvidersOnly` | bool | `true` |
| `OASIS.ReplicationRules.GasFeeThreshold` | number | `0.01` |
| `OASIS.ReplicationRules.ReplicationTriggers` | list | `[]` |
| `OASIS.ReplicationRules.ProviderRules` | list | `[]` |
| `OASIS.ReplicationRules.DataTypeRules` | list | `[]` |
| `OASIS.ReplicationRules.ScheduleRules` | list | `[]` |
| `OASIS.ReplicationRules.CostOptimization` | section |  |
| `OASIS.ReplicationRules.CostOptimization.IsEnabled` | bool | `true` |
| `OASIS.ReplicationRules.CostOptimization.MaxCostPerReplication` | number | `0.01` |
| `OASIS.ReplicationRules.CostOptimization.MaxCostPerMonth` | number | `10.0` |
| `OASIS.ReplicationRules.CostOptimization.PreferredFreeProviders` | list | `[]` |
| `OASIS.ReplicationRules.CostOptimization.AvoidHighGasProviders` | bool | `true` |
| `OASIS.ReplicationRules.CostOptimization.GasFeeThreshold` | number | `0.01` |
| `OASIS.ReplicationRules.CostOptimization.CostAlertThreshold` | number | `5.0` |
| `OASIS.ReplicationRules.IntelligentSelection` | section |  |
| `OASIS.ReplicationRules.IntelligentSelection.IsEnabled` | bool | `true` |
| `OASIS.ReplicationRules.IntelligentSelection.Algorithm` | string | `"Intelligent"` |
| `OASIS.ReplicationRules.IntelligentSelection.Weights` | section |  |
| `OASIS.ReplicationRules.IntelligentSelection.Weights.Cost` | number | `0.3` |
| `OASIS.ReplicationRules.IntelligentSelection.Weights.Performance` | number | `0.3` |
| `OASIS.ReplicationRules.IntelligentSelection.Weights.Reliability` | number | `0.2` |
| `OASIS.ReplicationRules.IntelligentSelection.Weights.Security` | number | `0.1` |
| `OASIS.ReplicationRules.IntelligentSelection.Weights.Geographic` | number | `0.05` |
| `OASIS.ReplicationRules.IntelligentSelection.Weights.Availability` | number | `0.05` |
| `OASIS.ReplicationRules.IntelligentSelection.LearningEnabled` | bool | `true` |
| `OASIS.ReplicationRules.IntelligentSelection.AdaptationSpeed` | string | `"Medium"` |
| `OASIS.ReplicationRules.IntelligentSelection.OptimizationGoals` | list | `[]` |
| `OASIS.FailoverRules` | section |  |
| `OASIS.FailoverRules.Mode` | string | `"Auto"` |
| `OASIS.FailoverRules.IsEnabled` | bool | `true` |
| `OASIS.FailoverRules.MaxFailoversPerMonth` | number | `100` |
| `OASIS.FailoverRules.CostThreshold` | number | `5.0` |
| `OASIS.FailoverRules.FreeProvidersOnly` | bool | `true` |
| `OASIS.FailoverRules.GasFeeThreshold` | number | `0.01` |
| `OASIS.FailoverRules.FailoverTriggers` | list | `[]` |
| `OASIS.FailoverRules.ProviderRules` | list | `[]` |
| `OASIS.FailoverRules.IntelligentSelection` | section |  |
| `OASIS.FailoverRules.IntelligentSelection.IsEnabled` | bool | `true` |
| `OASIS.FailoverRules.IntelligentSelection.Algorithm` | string | `"Intelligent"` |
| `OASIS.FailoverRules.IntelligentSelection.Weights` | section |  |
| `OASIS.FailoverRules.IntelligentSelection.Weights.Cost` | number | `0.3` |
| `OASIS.FailoverRules.IntelligentSelection.Weights.Performance` | number | `0.3` |
| `OASIS.FailoverRules.IntelligentSelection.Weights.Reliability` | number | `0.2` |
| `OASIS.FailoverRules.IntelligentSelection.Weights.Security` | number | `0.1` |
| `OASIS.FailoverRules.IntelligentSelection.Weights.Geographic` | number | `0.05` |
| `OASIS.FailoverRules.IntelligentSelection.Weights.Availability` | number | `0.05` |
| `OASIS.FailoverRules.IntelligentSelection.LearningEnabled` | bool | `true` |
| `OASIS.FailoverRules.IntelligentSelection.AdaptationSpeed` | string | `"Medium"` |
| `OASIS.FailoverRules.IntelligentSelection.OptimizationGoals` | list | `[]` |
| `OASIS.FailoverRules.EscalationRules` | list | `[]` |
| `OASIS.SubscriptionConfig` | section |  |
| `OASIS.SubscriptionConfig.MintLimits` | section |  |
| `OASIS.SubscriptionConfig.MintLimits.Free` | section |  |
| `OASIS.SubscriptionConfig.MintLimits.Free.Normal` | number | `0` |
| `OASIS.SubscriptionConfig.MintLimits.Free.Compressed` | number | `0` |
| `OASIS.SubscriptionConfig.MintLimits.Bronze` | section |  |
| `OASIS.SubscriptionConfig.MintLimits.Bronze.Normal` | number | `2` |
| `OASIS.SubscriptionConfig.MintLimits.Bronze.Compressed` | number | `50` |
| `OASIS.SubscriptionConfig.MintLimits.Silver` | section |  |
| `OASIS.SubscriptionConfig.MintLimits.Silver.Normal` | number | `7` |
| `OASIS.SubscriptionConfig.MintLimits.Silver.Compressed` | number | `250` |
| `OASIS.SubscriptionConfig.MintLimits.Gold` | section |  |
| `OASIS.SubscriptionConfig.MintLimits.Gold.Normal` | number | `22` |
| `OASIS.SubscriptionConfig.MintLimits.Gold.Compressed` | number | `1000` |
| `OASIS.SubscriptionConfig.MintLimits.Enterprise` | section |  |
| `OASIS.SubscriptionConfig.MintLimits.Enterprise.Normal` | number | `0` |
| `OASIS.SubscriptionConfig.MintLimits.Enterprise.Compressed` | number | `0` |
| `OASIS.SubscriptionConfig.MintLimits.Founders` | section |  |
| `OASIS.SubscriptionConfig.MintLimits.Founders.Enabled` | bool | `false` |
| `OASIS.SubscriptionConfig.MintLimits.Founders.ShopKey` | string | `""` |
| `OASIS.SubscriptionConfig.MintLimits.Founders.Genesis` | section |  |
| `OASIS.SubscriptionConfig.MintLimits.Founders.Genesis.ExtraNormal` | number | `0` |
| `OASIS.SubscriptionConfig.MintLimits.Founders.Genesis.ExtraCompressed` | number | `0` |
| `OASIS.SubscriptionConfig.MintLimits.Founders.Genesis.FreePlan` | string | `"gold"` |
| `OASIS.SubscriptionConfig.MintLimits.Founders.Genesis.FreePlanNormal` | number | `0` |
| `OASIS.SubscriptionConfig.MintLimits.Founders.Genesis.FreePlanCompressed` | number | `750` |
| `OASIS.SubscriptionConfig.MintLimits.Founders.Genesis.FreePlanRequests` | number | `3000000` |
| `OASIS.SubscriptionConfig.MintLimits.Founders.Genesis.FreePlanAiBudgetUsd` | number | `1` |
| `OASIS.SubscriptionConfig.MintLimits.Founders.Genesis.FreePlanStorageGB` | number | `10` |
| `OASIS.SubscriptionConfig.MintLimits.Founders.CoreBuilder` | section |  |
| `OASIS.SubscriptionConfig.MintLimits.Founders.CoreBuilder.ExtraNormal` | number | `0` |
| `OASIS.SubscriptionConfig.MintLimits.Founders.CoreBuilder.ExtraCompressed` | number | `250` |
| `OASIS.SubscriptionConfig.MintLimits.Founders.EarlySupporter` | section |  |
| `OASIS.SubscriptionConfig.MintLimits.Founders.EarlySupporter.ExtraNormal` | number | `0` |
| `OASIS.SubscriptionConfig.MintLimits.Founders.EarlySupporter.ExtraCompressed` | number | `50` |
| `OASIS.SubscriptionConfig.AllowedReturnOrigins` | list | `["https://oasisomniverse.one", "https://www.oasisomnivers...` |
| `OASIS.SubscriptionConfig.PlanType` | string | `"Free"` |
| `OASIS.SubscriptionConfig.MaxReplicationsPerMonth` | number | `100` |
| `OASIS.SubscriptionConfig.MaxFailoversPerMonth` | number | `10` |
| `OASIS.SubscriptionConfig.MaxRequestsPerMonth` | number | `1000` |
| `OASIS.SubscriptionConfig.MaxStorageGB` | number | `1` |
| `OASIS.SubscriptionConfig.PayAsYouGoEnabled` | bool | `false` |
| `OASIS.SubscriptionConfig.CostPerReplication` | number | `0.01` |
| `OASIS.SubscriptionConfig.CostPerFailover` | number | `0.05` |
| `OASIS.SubscriptionConfig.CostPerGB` | number | `0.1` |
| `OASIS.SubscriptionConfig.Currency` | string | `"USD"` |
| `OASIS.SubscriptionConfig.BillingCycle` | string | `"Monthly"` |
| `OASIS.SubscriptionConfig.UsageAlerts` | list | `[]` |
| `OASIS.SubscriptionConfig.QuotaNotifications` | list | `[]` |
| `OASIS.SubscriptionConfig.Stripe` | section |  |
| `OASIS.SubscriptionConfig.Stripe.SecretKey` | string | `""` |
| `OASIS.SubscriptionConfig.Stripe.PublishableKey` | string | `""` |
| `OASIS.SubscriptionConfig.Stripe.WebhookSecret` | string | `""` |
| `OASIS.SubscriptionConfig.Stripe.PriceBronze` | string | `""` |
| `OASIS.SubscriptionConfig.Stripe.PriceSilver` | string | `""` |
| `OASIS.SubscriptionConfig.Stripe.PriceGold` | string | `""` |
| `OASIS.SubscriptionConfig.Stripe.PriceEnterprise` | string | `""` |
| `OASIS.SubscriptionConfig.EnforceLocalQuota` | bool | `false` |
| `OASIS.SubscriptionConfig.PlatformExposure` | section |  |
| `OASIS.SubscriptionConfig.PlatformExposure.UnknownOutcomeHoldHours` | number | `24` |
| `OASIS.SubscriptionConfig.PlatformExposure.MonthlyUserCapPercentOfAiBudget` | number | `25` |
| `OASIS.SubscriptionConfig.PlatformExposure.UnlimitedPlanMonthlyUserCapUsd` | number | `50` |
| `OASIS.SubscriptionConfig.PlatformExposure.MonthlyAlertThresholdUsd` | number | `100` |
| `OASIS.SubscriptionConfig.PlatformExposure.ApplyToExistingHolds` | bool | `false` |
| `OASIS.DataPermissions` | section |  |
| `OASIS.DataPermissions.AvatarPermissions` | section |  |
| `OASIS.DataPermissions.AvatarPermissions.IsEnabled` | bool | `true` |
| `OASIS.DataPermissions.AvatarPermissions.Fields` | list | `[]` |
| `OASIS.DataPermissions.AvatarPermissions.DefaultPermission` | string | `"Read"` |
| `OASIS.DataPermissions.AvatarPermissions.ProviderOverrides` | section |  |
| `OASIS.DataPermissions.HolonPermissions` | section |  |
| `OASIS.DataPermissions.HolonPermissions.IsEnabled` | bool | `true` |
| `OASIS.DataPermissions.HolonPermissions.HolonTypes` | list | `[]` |
| `OASIS.DataPermissions.HolonPermissions.DefaultPermission` | string | `"Read"` |
| `OASIS.DataPermissions.HolonPermissions.ProviderOverrides` | section |  |
| `OASIS.DataPermissions.ProviderPermissions` | section |  |
| `OASIS.DataPermissions.ProviderPermissions.IsEnabled` | bool | `true` |
| `OASIS.DataPermissions.ProviderPermissions.Providers` | list | `[]` |
| `OASIS.DataPermissions.FieldLevelPermissions` | section |  |
| `OASIS.DataPermissions.FieldLevelPermissions.IsEnabled` | bool | `true` |
| `OASIS.DataPermissions.FieldLevelPermissions.Rules` | list | `[]` |
| `OASIS.DataPermissions.AccessControl` | section |  |
| `OASIS.DataPermissions.AccessControl.IsEnabled` | bool | `true` |
| `OASIS.DataPermissions.AccessControl.AuthenticationRequired` | bool | `true` |
| `OASIS.DataPermissions.AccessControl.AuthorizationLevel` | string | `"Authenticated"` |
| `OASIS.DataPermissions.AccessControl.EncryptionLevel` | string | `"Standard"` |
| `OASIS.DataPermissions.AccessControl.AuditLogging` | bool | `true` |
| `OASIS.DataPermissions.AccessControl.AccessPolicies` | list | `[]` |
| `OASIS.IntelligentMode` | section |  |
| `OASIS.IntelligentMode.IsEnabled` | bool | `true` |
| `OASIS.IntelligentMode.AutoOptimization` | bool | `true` |
| `OASIS.IntelligentMode.CostAwareness` | bool | `true` |
| `OASIS.IntelligentMode.PerformanceOptimization` | bool | `true` |
| `OASIS.IntelligentMode.SecurityOptimization` | bool | `true` |
| `OASIS.IntelligentMode.LearningEnabled` | bool | `true` |
| `OASIS.IntelligentMode.AdaptationSpeed` | string | `"Medium"` |
| `OASIS.IntelligentMode.OptimizationGoals` | list | `[]` |
| `OASIS.ONET` | section |  |
| `OASIS.ONET.BootstrapServers` | list | `["https://api.web4.oasisomniverse.one"]` |
| `OASIS.ONET.NetworkType` | string | `"Internal"` |
| `OASIS.ONET.NodeId` | string | `""` |
| `OASIS.ONET.NodePublicKey` | string | `""` |
| `OASIS.ONET.NodePrivateKey` | string | `""` |
| `OASIS.ONET.TcpPort` | number | `38470` |
| `OASIS.ONET.EnableMDNS` | bool | `true` |
| `OASIS.ONET.AutoRegisterOnBootstrap` | bool | `false` |
| `OASIS.ONET.AdvertisedAddress` | string | `""` |
| `OASIS.ONET.InstanceId` | string | `""` |
| `OASIS.ONET.ONETApiKey` | string | `""` |
| `OASIS.ONET.AllowOpenNodeRegistration` | bool | `false` |
| `OASIS.ONET.BootstrapApiKey` | string | `""` |
| `OASIS.ONET.EnableHyperDriveSyncHost` | bool | `false` |
| `OASIS.ONET.RemotelyAdvertisedProviderTypes` | list | `[]` |
| `OASIS.ONET.CapabilityRegistryNodeIds` | list | `[]` |
| `OASIS.ONET.CapabilityRegistryQuorum` | number | `1` |
| `OASIS.ONET.CapabilityRegistryReconciliationSeconds` | number | `30` |
| `OASIS.OASISSystemAccountId` | string | `""` |
| `OASIS.OASISAPIURL` | string | `"https://api.web4.oasisomniverse.one"` |
| `OASIS.NetworkId` | string | `"onet01"` |
| `OASIS.SettingsLookupHolonId` | string | `"00000000-0000-0000-0000-000000000000"` |
| `OASIS.StatsCacheEnabled` | bool | `false` |
| `OASIS.StatsCacheTtlSeconds` | number | `45` |
| `OASIS.NativeImport` | section |  |
| `OASIS.NativeImport.AllowPrivateAddresses` | bool | `false` |
| `OASIS.NativeImport.SandboxMaximumRecordsPerSource` | number | `500` |
| `OASIS.NativeImport.UserMaximumRecordsPerSource` | number | `5000` |
| `OASIS.NativeImport.DefaultPreviewRecords` | number | `5` |
| `OASIS.NativeImport.MaximumPreviewRecords` | number | `20` |
| `OASIS.NativeImport.DefaultPageSize` | number | `200` |
| `OASIS.NativeImport.DefaultMaximumRecordsPerSource` | number | `10000` |
| `OASIS.NativeImport.MaximumPageSize` | number | `1000` |
| `OASIS.NativeImport.ConnectTimeoutSeconds` | number | `10` |
| `OASIS.NativeImport.ReadTimeoutSeconds` | number | `30` |
| `OASIS.NativeImport.DnsTimeoutSeconds` | number | `5` |
| `OASIS.NativeImport.MaximumSqliteUploadMegabytes` | number | `8` |
| `OASIS.NativeImport.MaximumSolanaAccountsPerProgram` | number | `10000` |
| `OASIS.NativeImport.SolanaSnapshotSeconds` | number | `60` |
| `OASIS.NativeImport.MaximumIpfsListingMegabytes` | number | `4` |
| `OASIS.NativeImport.MaximumSolidResourceMegabytes` | number | `1` |
| `OASIS.NativeImport.MaximumNeo4jDiscoveredLabels` | number | `200` |
| `OASIS.NativeImport.ConnectionEncryptionKey` | string | `""` |
| `OASIS.NativeImport.MaximumSavedConnectionsPerAvatar` | number | `10` |
| `OASIS.Cql` | section |  |
| `OASIS.Cql.SharedReads` | bool | `true` |
| `OASIS.Cql.InheritedReads` | bool | `true` |
| `OASIS.Cql.GroupCacheSeconds` | number | `15` |
| `OASIS.Sandbox` | section |  |
| `OASIS.Sandbox.Sidecars` | section |  |
| `OASIS.Sandbox.Sidecars.OnDemand` | bool | `false` |
| `OASIS.Sandbox.Sidecars.IdleMinutes` | number | `10` |
| `OASIS.Sandbox.Sidecars.AlwaysOn` | string | `""` |
| `OASIS.Sandbox.Sidecars.IPFS` | bool | `false` |
| `OASIS.Sandbox.Sidecars.Solid` | bool | `false` |
| `OASIS.Sandbox.Sidecars.PouchDB` | bool | `false` |
| `OASIS.Sandbox.Sidecars.OrbitDB` | bool | `false` |
| `OASIS.Sandbox.Sidecars.Gun` | bool | `false` |
| `OASIS.Sandbox.Sidecars.Waku` | bool | `false` |
| `OASIS.Sandbox.Sidecars.DuckDB` | bool | `false` |
| `OASIS.Sandbox.Sidecars.NATS` | bool | `false` |
| `OASIS.Sandbox.Sidecars.Dapr` | bool | `false` |
| `OASIS.Sandbox.Sidecars.OpenVINO` | bool | `false` |
| `OASIS.Sandbox.Sidecars.HoloNET` | bool | `false` |
| `OASIS.Sandbox.EnableDevelopmentWeb4Preview` | bool | `false` |
| `OASIS.Sandbox.Enabled` | bool | `false` |
| `OASIS.Sandbox.Providers` | string | `"MongoDBOASIS, SQLLiteDBOASIS, Neo4jOASIS"` |
| `OASIS.Sandbox.DemoAvatarUsernamePrefix` | string | `"sandbox-"` |
| `OASIS.Sandbox.DemoAvatarEmailDomain` | string | `"sandbox.oasisomniverse.one"` |
| `OASIS.Sandbox.DemoAvatarRetentionMinutes` | number | `1440` |
| `OASIS.Sandbox.CleanupIntervalMinutes` | number | `15` |
| `OASIS.Sandbox.CleanupInitialDelayMinutes` | number | `1` |
| `OASIS.Sandbox.MaximumAvatarsRemovedPerSweep` | number | `50` |
| `OASIS.Sandbox.ProviderOfflineDefaultSeconds` | number | `60` |
| `OASIS.Sandbox.ProviderOfflineMinimumSeconds` | number | `5` |
| `OASIS.Sandbox.ProviderOfflineMaximumSeconds` | number | `120` |
| `OASIS.Sandbox.DemoNeo4jLabel` | string | `"ShopLoyaltyMember"` |
| `OASIS.Sandbox.MaximumSessionsPerAddressPerHour` | number | `20` |
| `OASIS.Sandbox.MaximumSessionsPerDay` | number | `1000` |
| `OASIS.AccessLog` | section |  |
| `OASIS.AccessLog.Enabled` | bool | `false` |
| `OASIS.AccessLog.Apps` | list | `[]` |
| `OASIS.AccessLog.HolonTypes` | list | `[]` |
| `OASIS.AccessLog.Operations` | list | `[]` |
| `OASIS.AccessLog.CaptureIp` | bool | `false` |
| `OASIS.AccessLog.RetentionDays` | number | `365` |
| `OASIS.AccessLog.QueueCapacity` | number | `10000` |
| `OASIS.AccessLog.FlushIntervalSeconds` | number | `5` |
| `OASIS.AccessLog.BatchSize` | number | `500` |
| `OASIS.AccessLog.MaxHolonIdsPerEvent` | number | `200` |
| `OASIS.Competition` | section |  |
| `OASIS.Competition.MaxScoreGainPerDay` | number | `500` |
| `OASIS.Web6` | section |  |
| `OASIS.Web6.OllamaBaseUrl` | string | `""` |
| `OASIS.Web6.OllamaFreeModel` | string | `""` |
| `OASIS.Web6.DefaultProvider` | string | `"Auto"` |
| `OASIS.Web6.DefaultOpenServModel` | string | `"gpt-5.4"` |
| `OASIS.Web6.DefaultRoutingPriority` | string | `"cost"` |
| `OASIS.Web6.DefaultRoutingFallbackEnabled` | bool | `true` |
| `OASIS.Web6.OpenServ` | section |  |
| `OASIS.Web6.OpenServ.BaseUrl` | string | `"https://inference-api.openserv.ai/v1/chat/completions"` |
| `OASIS.Web6.OpenServ.DefaultModel` | string | `"gpt-5.4"` |
| `OASIS.Web6.OpenServ.AvailableModels` | list | `["gpt-5.5", "gpt-5.4", "gpt-5.4-mini", "gpt-5.4-nano", "o...` |
| `OASIS.Web6.FAHRN` | section |  |
| `OASIS.Web6.FAHRN.EMAAlpha` | number | `0.2` |
| `OASIS.Web6.FAHRN.DefaultDispatchMode` | string | `"Serial"` |
| `OASIS.Web6.FAHRN.AutoSeedOpenServAgentsOnStartup` | bool | `true` |
| `OASIS.Web6.FAHRN.MaxDecomposedSubProblems` | number | `3` |
| `OASIS.Web6.FAHRN.DefaultMaxTotalTokens` | null | `null` |
| `OASIS.Web6.FAHRN.DefaultMaxCostUsd` | null | `null` |
| `OASIS.Web6.FAHRN.DefaultMaxTokensPerAgent` | null | `null` |
| `OASIS.Web6.HolonicBraid` | section |  |
| `OASIS.Web6.HolonicBraid.AutoPersistWinningPlan` | bool | `true` |
| `OASIS.Web6.HolonicMemory` | section |  |
| `OASIS.Web6.HolonicMemory.DefaultRetentionPolicy` | string | `"Default"` |
| `OASIS.Web6.HolonicMemory.RecordDispatchOutcomes` | bool | `true` |
| `OASIS.Web6.PreferOpenServ` | bool | `false` |
| `OASIS.Web6.EnableFAHRN` | bool | `false` |
| `OASIS.Web6.EnableHolonicBraid` | bool | `false` |
| `OASIS.Web6.VaultKey` | string | `""` |
| `OASIS.Web6.ApiKeys` | section |  |
| `OASIS.Web6.ApiKeys.OpenAI` | string | `""` |
| `OASIS.Web6.ApiKeys.Anthropic` | string | `""` |
| `OASIS.Web6.ApiKeys.GeminiFree` | string | `""` |
| `OASIS.Web6.ApiKeys.OpenRouter` | string | `""` |
| `OASIS.Web6.ApiKeys.Gemini` | string | `""` |
| `OASIS.Web6.ApiKeys.Groq` | string | `""` |
| `OASIS.Web6.ApiKeys.Mistral` | string | `""` |
| `OASIS.Web6.ApiKeys.Cohere` | string | `""` |
| `OASIS.Web6.ApiKeys.XAI` | string | `""` |
| `OASIS.Web6.ApiKeys.DeepSeek` | string | `""` |
| `OASIS.Web6.ApiKeys.HuggingFace` | string | `""` |
| `OASIS.Web6.ApiKeys.AzureOpenAI` | string | `""` |
| `OASIS.Web6.ApiKeys.StabilityAI` | string | `""` |
| `OASIS.Web6.ApiKeys.OpenServ` | string | `""` |
| `OASIS.Web6.ApiKeys.LeelaAI` | string | `""` |
| `OASIS.Web6.LeelaAI` | section |  |
| `OASIS.Web6.LeelaAI.BaseUrl` | string | `"https://namozyqyvwf62hqxpzujt7e5hq0njhge.lambda-url.eu-w...` |
| `OASIS.Web6.Web4BaseUrl` | string | `"https://api.oasisomniverse.one"` |
| `OASIS.Web6.Web5BaseUrl` | string | `"https://api.star.oasisomniverse.one"` |
| `OASIS.Web6.Web6BaseUrl` | string | `"https://api.web6.oasisomniverse.one"` |
| `OASIS.Web6.InjectAvatarContext` | bool | `false` |
| `OASIS.Web6.SelfRegisterAsOrchestrator` | bool | `true` |
| `OASIS.Web6.DefaultMonthlyBudgetUSD` | number | `0.0` |
| `OASIS.Web6.DefaultDailyTokenLimit` | number | `0` |
| `OASIS.Web6.Cache` | section |  |
| `OASIS.Web6.Cache.DefaultTtlSeconds` | number | `3600` |
| `OASIS.Web6.Cache.SimilarityThreshold` | number | `0.95` |
| `OASIS.Web6.Cache.MaxEntries` | number | `1000` |
| `OASIS.Web8` | section |  |
| `OASIS.Web8.AllowDevelopmentMeshEndpoints` | bool | `false` |
| `OASIS.OfflineSessionGrants` | section |  |
| `OASIS.OfflineSessionGrants.Enabled` | bool | `false` |
| `OASIS.OfflineSessionGrants.SigningPrivateKeyEnvironmentVariable` | string | `"OASIS_OFFLINE_GRANT_SIGNING_PRIVATE_KEY"` |
| `OASIS.OfflineSessionGrants.SigningPublicKeyEnvironmentVariable` | string | `""` |
| `OASIS.OfflineSessionGrants.SigningPublicKey` | string | `""` |
| `OASIS.OfflineSessionGrants.MaximumLifetimeMinutes` | number | `1440` |
| `OASIS.OfflineSessionGrants.AllowedScopes` | list | `[]` |
| `OASIS.MessagingPush` | section |  |
| `OASIS.MessagingPush.Enabled` | bool | `false` |
| `OASIS.MessagingPush.VapidSubject` | string | `""` |
| `OASIS.MessagingPush.VapidPublicKey` | string | `""` |
| `OASIS.MessagingPush.VapidPrivateKey` | string | `""` |
| `OASIS.MessagingPush.MaximumSubscriptionsPerAvatar` | number | `20` |
| `OASIS.MessagingPush.TimeToLiveSeconds` | number | `86400` |
| `OASIS.MessagingPush.AllowedEndpointHostSuffixes` | list | `["fcm.googleapis.com", "push.services.mozilla.com", "push...` |
| `OASIS.Messaging` | section |  |
| `OASIS.Messaging.MaxSendsPerMinute` | number | `60` |
| `OASIS.Messaging.MaxSendsPerDay` | number | `5000` |
| `OASIS.Messaging.MaxGroupInvitesPerDay` | number | `200` |
| `OASIS.OASISHyperDriveConfig` | section |  |
| `OASIS.OASISHyperDriveConfig.IsEnabled` | bool | `true` |
| `OASIS.OASISHyperDriveConfig.OfflineSyncEnabled` | bool | `true` |
| `OASIS.OASISHyperDriveConfig.EnableHostedSync` | bool | `false` |
| `OASIS.OASISHyperDriveConfig.EnableSyncHistoryCompaction` | bool | `true` |
| `OASIS.OASISHyperDriveConfig.SyncHistoryCompactionIntervalMinutes` | number | `60` |
| `OASIS.OASISHyperDriveConfig.InactiveSyncDeviceRetentionDays` | number | `30` |
| `OASIS.OASISHyperDriveConfig.DefaultStrategy` | string | `"Auto"` |
| `OASIS.OASISHyperDriveConfig.AutoFailoverEnabled` | bool | `true` |
| `OASIS.OASISHyperDriveConfig.AutoReplicationEnabled` | bool | `true` |
| `OASIS.OASISHyperDriveConfig.AutoLoadBalancingEnabled` | bool | `true` |
| `OASIS.OASISHyperDriveConfig.MaxRetryAttempts` | number | `3` |
| `OASIS.OASISHyperDriveConfig.RequestTimeoutMs` | number | `5000` |
| `OASIS.OASISHyperDriveConfig.HealthCheckIntervalMs` | number | `30000` |
| `OASIS.OASISHyperDriveConfig.MaxConcurrentRequests` | number | `100` |
| `OASIS.OASISHyperDriveConfig.PerformanceWeight` | number | `0.4` |
| `OASIS.OASISHyperDriveConfig.CostWeight` | number | `0.3` |
| `OASIS.OASISHyperDriveConfig.GeographicWeight` | number | `0.2` |
| `OASIS.OASISHyperDriveConfig.AvailabilityWeight` | number | `0.1` |
| `OASIS.OASISHyperDriveConfig.LatencyWeight` | number | `0.5` |
| `OASIS.OASISHyperDriveConfig.ThroughputWeight` | number | `0.3` |
| `OASIS.OASISHyperDriveConfig.ReliabilityWeight` | number | `0.2` |
| `OASIS.OASISHyperDriveConfig.MaxLatencyThresholdMs` | number | `200` |
| `OASIS.OASISHyperDriveConfig.MaxErrorRateThreshold` | number | `0.05` |
| `OASIS.OASISHyperDriveConfig.MinUptimeThreshold` | number | `99.0` |
| `OASIS.OASISHyperDriveConfig.EnabledProviders` | list | `[]` |
| `OASIS.OASISHyperDriveConfig.AutoFailoverProviders` | list | `[]` |
| `OASIS.OASISHyperDriveConfig.AutoReplicationProviders` | list | `[]` |
| `OASIS.OASISHyperDriveConfig.LoadBalancingProviders` | list | `[]` |
| `OASIS.OASISHyperDriveConfig.ProviderConfigs` | section |  |
| `OASIS.OASISHyperDriveConfig.ProviderConfigs.MongoDBOASIS` | section |  |
| `OASIS.OASISHyperDriveConfig.ProviderConfigs.MongoDBOASIS.ProviderType` | string | `"MongoDBOASIS"` |
| `OASIS.OASISHyperDriveConfig.ProviderConfigs.MongoDBOASIS.IsEnabled` | bool | `true` |
| `OASIS.OASISHyperDriveConfig.ProviderConfigs.MongoDBOASIS.Weight` | number | `80` |
| `OASIS.OASISHyperDriveConfig.ProviderConfigs.MongoDBOASIS.TimeoutMs` | number | `5000` |
| `OASIS.OASISHyperDriveConfig.ProviderConfigs.MongoDBOASIS.MaxConnections` | number | `100` |
| `OASIS.OASISHyperDriveConfig.ProviderConfigs.MongoDBOASIS.ErrorThreshold` | number | `0.05` |
| `OASIS.OASISHyperDriveConfig.ProviderConfigs.MongoDBOASIS.MinUptime` | number | `99` |
| `OASIS.OASISHyperDriveConfig.ProviderConfigs.MongoDBOASIS.MaxLatencyMs` | number | `200` |
| `OASIS.OASISHyperDriveConfig.ProviderConfigs.MongoDBOASIS.Endpoint` | null | `null` |
| `OASIS.OASISHyperDriveConfig.ProviderConfigs.MongoDBOASIS.ApiKey` | null | `null` |
| `OASIS.OASISHyperDriveConfig.ProviderConfigs.MongoDBOASIS.SecretKey` | null | `null` |
| `OASIS.OASISHyperDriveConfig.ProviderConfigs.MongoDBOASIS.CustomSettings` | section |  |
| `OASIS.OASISHyperDriveConfig.ProviderConfigs.SQLLiteDBOASIS` | section |  |
| `OASIS.OASISHyperDriveConfig.ProviderConfigs.SQLLiteDBOASIS.ProviderType` | string | `"SQLLiteDBOASIS"` |
| `OASIS.OASISHyperDriveConfig.ProviderConfigs.SQLLiteDBOASIS.IsEnabled` | bool | `true` |
| `OASIS.OASISHyperDriveConfig.ProviderConfigs.SQLLiteDBOASIS.Weight` | number | `90` |
| `OASIS.OASISHyperDriveConfig.ProviderConfigs.SQLLiteDBOASIS.TimeoutMs` | number | `3000` |
| `OASIS.OASISHyperDriveConfig.ProviderConfigs.SQLLiteDBOASIS.MaxConnections` | number | `50` |
| `OASIS.OASISHyperDriveConfig.ProviderConfigs.SQLLiteDBOASIS.ErrorThreshold` | number | `0.02` |
| `OASIS.OASISHyperDriveConfig.ProviderConfigs.SQLLiteDBOASIS.MinUptime` | number | `99.5` |
| `OASIS.OASISHyperDriveConfig.ProviderConfigs.SQLLiteDBOASIS.MaxLatencyMs` | number | `100` |
| `OASIS.OASISHyperDriveConfig.ProviderConfigs.SQLLiteDBOASIS.Endpoint` | null | `null` |
| `OASIS.OASISHyperDriveConfig.ProviderConfigs.SQLLiteDBOASIS.ApiKey` | null | `null` |
| `OASIS.OASISHyperDriveConfig.ProviderConfigs.SQLLiteDBOASIS.SecretKey` | null | `null` |
| `OASIS.OASISHyperDriveConfig.ProviderConfigs.SQLLiteDBOASIS.CustomSettings` | section |  |
| `OASIS.OASISHyperDriveConfig.ProviderConfigs.EthereumOASIS` | section |  |
| `OASIS.OASISHyperDriveConfig.ProviderConfigs.EthereumOASIS.ProviderType` | string | `"EthereumOASIS"` |
| `OASIS.OASISHyperDriveConfig.ProviderConfigs.EthereumOASIS.IsEnabled` | bool | `true` |
| `OASIS.OASISHyperDriveConfig.ProviderConfigs.EthereumOASIS.Weight` | number | `70` |
| `OASIS.OASISHyperDriveConfig.ProviderConfigs.EthereumOASIS.TimeoutMs` | number | `10000` |
| `OASIS.OASISHyperDriveConfig.ProviderConfigs.EthereumOASIS.MaxConnections` | number | `20` |
| `OASIS.OASISHyperDriveConfig.ProviderConfigs.EthereumOASIS.ErrorThreshold` | number | `0.1` |
| `OASIS.OASISHyperDriveConfig.ProviderConfigs.EthereumOASIS.MinUptime` | number | `95` |
| `OASIS.OASISHyperDriveConfig.ProviderConfigs.EthereumOASIS.MaxLatencyMs` | number | `1000` |
| `OASIS.OASISHyperDriveConfig.ProviderConfigs.EthereumOASIS.Endpoint` | null | `null` |
| `OASIS.OASISHyperDriveConfig.ProviderConfigs.EthereumOASIS.ApiKey` | null | `null` |
| `OASIS.OASISHyperDriveConfig.ProviderConfigs.EthereumOASIS.SecretKey` | null | `null` |
| `OASIS.OASISHyperDriveConfig.ProviderConfigs.EthereumOASIS.CustomSettings` | section |  |
| `OASIS.OASISHyperDriveConfig.ProviderConfigs.IPFSOASIS` | section |  |
| `OASIS.OASISHyperDriveConfig.ProviderConfigs.IPFSOASIS.ProviderType` | string | `"IPFSOASIS"` |
| `OASIS.OASISHyperDriveConfig.ProviderConfigs.IPFSOASIS.IsEnabled` | bool | `true` |
| `OASIS.OASISHyperDriveConfig.ProviderConfigs.IPFSOASIS.Weight` | number | `75` |
| `OASIS.OASISHyperDriveConfig.ProviderConfigs.IPFSOASIS.TimeoutMs` | number | `8000` |
| `OASIS.OASISHyperDriveConfig.ProviderConfigs.IPFSOASIS.MaxConnections` | number | `30` |
| `OASIS.OASISHyperDriveConfig.ProviderConfigs.IPFSOASIS.ErrorThreshold` | number | `0.08` |
| `OASIS.OASISHyperDriveConfig.ProviderConfigs.IPFSOASIS.MinUptime` | number | `97` |
| `OASIS.OASISHyperDriveConfig.ProviderConfigs.IPFSOASIS.MaxLatencyMs` | number | `500` |
| `OASIS.OASISHyperDriveConfig.ProviderConfigs.IPFSOASIS.Endpoint` | null | `null` |
| `OASIS.OASISHyperDriveConfig.ProviderConfigs.IPFSOASIS.ApiKey` | null | `null` |
| `OASIS.OASISHyperDriveConfig.ProviderConfigs.IPFSOASIS.SecretKey` | null | `null` |
| `OASIS.OASISHyperDriveConfig.ProviderConfigs.IPFSOASIS.CustomSettings` | section |  |
| `OASIS.OASISHyperDriveConfig.GeographicConfig` | section |  |
| `OASIS.OASISHyperDriveConfig.GeographicConfig.IsEnabled` | bool | `true` |
| `OASIS.OASISHyperDriveConfig.GeographicConfig.DefaultRegion` | string | `"Global"` |
| `OASIS.OASISHyperDriveConfig.GeographicConfig.UserLocation` | string | `"Unknown"` |
| `OASIS.OASISHyperDriveConfig.GeographicConfig.MaxDistanceKm` | number | `500.0` |
| `OASIS.OASISHyperDriveConfig.GeographicConfig.MaxNetworkHops` | number | `10` |
| `OASIS.OASISHyperDriveConfig.GeographicConfig.MaxLatencyMs` | number | `200` |
| `OASIS.OASISHyperDriveConfig.GeographicConfig.Regions` | section |  |
| `OASIS.OASISHyperDriveConfig.GeographicConfig.Regions.US-East` | section |  |
| `OASIS.OASISHyperDriveConfig.GeographicConfig.Regions.US-East.Name` | string | `"US-East"` |
| `OASIS.OASISHyperDriveConfig.GeographicConfig.Regions.US-East.Country` | string | `"United States"` |
| `OASIS.OASISHyperDriveConfig.GeographicConfig.Regions.US-East.City` | string | `"New York"` |
| `OASIS.OASISHyperDriveConfig.GeographicConfig.Regions.US-East.Latitude` | number | `40.7128` |
| `OASIS.OASISHyperDriveConfig.GeographicConfig.Regions.US-East.Longitude` | number | `-74.006` |
| `OASIS.OASISHyperDriveConfig.GeographicConfig.Regions.US-East.TimeZone` | string | `"EST"` |
| `OASIS.OASISHyperDriveConfig.GeographicConfig.Regions.US-East.MaxLatencyMs` | number | `100` |
| `OASIS.OASISHyperDriveConfig.GeographicConfig.Regions.US-East.MaxNetworkHops` | number | `5` |
| `OASIS.OASISHyperDriveConfig.GeographicConfig.Regions.US-West` | section |  |
| `OASIS.OASISHyperDriveConfig.GeographicConfig.Regions.US-West.Name` | string | `"US-West"` |
| `OASIS.OASISHyperDriveConfig.GeographicConfig.Regions.US-West.Country` | string | `"United States"` |
| `OASIS.OASISHyperDriveConfig.GeographicConfig.Regions.US-West.City` | string | `"San Francisco"` |
| `OASIS.OASISHyperDriveConfig.GeographicConfig.Regions.US-West.Latitude` | number | `37.7749` |
| `OASIS.OASISHyperDriveConfig.GeographicConfig.Regions.US-West.Longitude` | number | `-122.4194` |
| `OASIS.OASISHyperDriveConfig.GeographicConfig.Regions.US-West.TimeZone` | string | `"PST"` |
| `OASIS.OASISHyperDriveConfig.GeographicConfig.Regions.US-West.MaxLatencyMs` | number | `100` |
| `OASIS.OASISHyperDriveConfig.GeographicConfig.Regions.US-West.MaxNetworkHops` | number | `5` |
| `OASIS.OASISHyperDriveConfig.GeographicConfig.Regions.Europe` | section |  |
| `OASIS.OASISHyperDriveConfig.GeographicConfig.Regions.Europe.Name` | string | `"Europe"` |
| `OASIS.OASISHyperDriveConfig.GeographicConfig.Regions.Europe.Country` | string | `"United Kingdom"` |
| `OASIS.OASISHyperDriveConfig.GeographicConfig.Regions.Europe.City` | string | `"London"` |
| `OASIS.OASISHyperDriveConfig.GeographicConfig.Regions.Europe.Latitude` | number | `51.5074` |
| `OASIS.OASISHyperDriveConfig.GeographicConfig.Regions.Europe.Longitude` | number | `-0.1278` |
| `OASIS.OASISHyperDriveConfig.GeographicConfig.Regions.Europe.TimeZone` | string | `"GMT"` |
| `OASIS.OASISHyperDriveConfig.GeographicConfig.Regions.Europe.MaxLatencyMs` | number | `150` |
| `OASIS.OASISHyperDriveConfig.GeographicConfig.Regions.Europe.MaxNetworkHops` | number | `7` |
| `OASIS.OASISHyperDriveConfig.GeographicConfig.Regions.Asia` | section |  |
| `OASIS.OASISHyperDriveConfig.GeographicConfig.Regions.Asia.Name` | string | `"Asia"` |
| `OASIS.OASISHyperDriveConfig.GeographicConfig.Regions.Asia.Country` | string | `"Japan"` |
| `OASIS.OASISHyperDriveConfig.GeographicConfig.Regions.Asia.City` | string | `"Tokyo"` |
| `OASIS.OASISHyperDriveConfig.GeographicConfig.Regions.Asia.Latitude` | number | `35.6762` |
| `OASIS.OASISHyperDriveConfig.GeographicConfig.Regions.Asia.Longitude` | number | `139.6503` |
| `OASIS.OASISHyperDriveConfig.GeographicConfig.Regions.Asia.TimeZone` | string | `"JST"` |
| `OASIS.OASISHyperDriveConfig.GeographicConfig.Regions.Asia.MaxLatencyMs` | number | `200` |
| `OASIS.OASISHyperDriveConfig.GeographicConfig.Regions.Asia.MaxNetworkHops` | number | `10` |
| `OASIS.OASISHyperDriveConfig.CostConfig` | section |  |
| `OASIS.OASISHyperDriveConfig.CostConfig.IsEnabled` | bool | `true` |
| `OASIS.OASISHyperDriveConfig.CostConfig.Currency` | string | `"USD"` |
| `OASIS.OASISHyperDriveConfig.CostConfig.MaxCostPerOperation` | number | `1.0` |
| `OASIS.OASISHyperDriveConfig.CostConfig.MaxStorageCostPerGB` | number | `0.1` |
| `OASIS.OASISHyperDriveConfig.CostConfig.MaxComputeCostPerHour` | number | `0.5` |
| `OASIS.OASISHyperDriveConfig.CostConfig.MaxNetworkCostPerGB` | number | `0.05` |
| `OASIS.OASISHyperDriveConfig.CostConfig.ProviderCosts` | section |  |
| `OASIS.OASISHyperDriveConfig.CostConfig.ProviderCosts.MongoDBOASIS` | section |  |
| `OASIS.OASISHyperDriveConfig.CostConfig.ProviderCosts.MongoDBOASIS.ProviderType` | string | `"MongoDBOASIS"` |
| `OASIS.OASISHyperDriveConfig.CostConfig.ProviderCosts.MongoDBOASIS.StorageCostPerGB` | number | `0.05` |
| `OASIS.OASISHyperDriveConfig.CostConfig.ProviderCosts.MongoDBOASIS.ComputeCostPerHour` | number | `0.1` |
| `OASIS.OASISHyperDriveConfig.CostConfig.ProviderCosts.MongoDBOASIS.NetworkCostPerGB` | number | `0.02` |
| `OASIS.OASISHyperDriveConfig.CostConfig.ProviderCosts.MongoDBOASIS.TransactionCost` | number | `0.001` |
| `OASIS.OASISHyperDriveConfig.CostConfig.ProviderCosts.MongoDBOASIS.ApiCallCost` | number | `0.0001` |
| `OASIS.OASISHyperDriveConfig.CostConfig.ProviderCosts.MongoDBOASIS.TotalCost` | number | `0.15` |
| `OASIS.OASISHyperDriveConfig.CostConfig.ProviderCosts.MongoDBOASIS.Currency` | string | `"USD"` |
| `OASIS.OASISHyperDriveConfig.CostConfig.ProviderCosts.MongoDBOASIS.LastUpdated` | string | `"2026-02-25T20:56:14.2892476Z"` |
| `OASIS.OASISHyperDriveConfig.CostConfig.ProviderCosts.MongoDBOASIS.CostEfficiencyScore` | number | `85` |
| `OASIS.OASISHyperDriveConfig.CostConfig.ProviderCosts.SQLLiteDBOASIS` | section |  |
| `OASIS.OASISHyperDriveConfig.CostConfig.ProviderCosts.SQLLiteDBOASIS.ProviderType` | string | `"SQLLiteDBOASIS"` |
| `OASIS.OASISHyperDriveConfig.CostConfig.ProviderCosts.SQLLiteDBOASIS.StorageCostPerGB` | number | `0.01` |
| `OASIS.OASISHyperDriveConfig.CostConfig.ProviderCosts.SQLLiteDBOASIS.ComputeCostPerHour` | number | `0.05` |
| `OASIS.OASISHyperDriveConfig.CostConfig.ProviderCosts.SQLLiteDBOASIS.NetworkCostPerGB` | number | `0` |
| `OASIS.OASISHyperDriveConfig.CostConfig.ProviderCosts.SQLLiteDBOASIS.TransactionCost` | number | `0.0001` |
| `OASIS.OASISHyperDriveConfig.CostConfig.ProviderCosts.SQLLiteDBOASIS.ApiCallCost` | number | `1e-05` |
| `OASIS.OASISHyperDriveConfig.CostConfig.ProviderCosts.SQLLiteDBOASIS.TotalCost` | number | `0.06` |
| `OASIS.OASISHyperDriveConfig.CostConfig.ProviderCosts.SQLLiteDBOASIS.Currency` | string | `"USD"` |
| `OASIS.OASISHyperDriveConfig.CostConfig.ProviderCosts.SQLLiteDBOASIS.LastUpdated` | string | `"2026-02-25T20:56:14.2892886Z"` |
| `OASIS.OASISHyperDriveConfig.CostConfig.ProviderCosts.SQLLiteDBOASIS.CostEfficiencyScore` | number | `95` |
| `OASIS.OASISHyperDriveConfig.CostConfig.ProviderCosts.EthereumOASIS` | section |  |
| `OASIS.OASISHyperDriveConfig.CostConfig.ProviderCosts.EthereumOASIS.ProviderType` | string | `"EthereumOASIS"` |
| `OASIS.OASISHyperDriveConfig.CostConfig.ProviderCosts.EthereumOASIS.StorageCostPerGB` | number | `0.2` |
| `OASIS.OASISHyperDriveConfig.CostConfig.ProviderCosts.EthereumOASIS.ComputeCostPerHour` | number | `0.5` |
| `OASIS.OASISHyperDriveConfig.CostConfig.ProviderCosts.EthereumOASIS.NetworkCostPerGB` | number | `0.1` |
| `OASIS.OASISHyperDriveConfig.CostConfig.ProviderCosts.EthereumOASIS.TransactionCost` | number | `0.01` |
| `OASIS.OASISHyperDriveConfig.CostConfig.ProviderCosts.EthereumOASIS.ApiCallCost` | number | `0.001` |
| `OASIS.OASISHyperDriveConfig.CostConfig.ProviderCosts.EthereumOASIS.TotalCost` | number | `0.81` |
| `OASIS.OASISHyperDriveConfig.CostConfig.ProviderCosts.EthereumOASIS.Currency` | string | `"USD"` |
| `OASIS.OASISHyperDriveConfig.CostConfig.ProviderCosts.EthereumOASIS.LastUpdated` | string | `"2026-02-25T20:56:14.2892889Z"` |
| `OASIS.OASISHyperDriveConfig.CostConfig.ProviderCosts.EthereumOASIS.CostEfficiencyScore` | number | `60` |
| `OASIS.OASISHyperDriveConfig.CostConfig.ProviderCosts.IPFSOASIS` | section |  |
| `OASIS.OASISHyperDriveConfig.CostConfig.ProviderCosts.IPFSOASIS.ProviderType` | string | `"IPFSOASIS"` |
| `OASIS.OASISHyperDriveConfig.CostConfig.ProviderCosts.IPFSOASIS.StorageCostPerGB` | number | `0.03` |
| `OASIS.OASISHyperDriveConfig.CostConfig.ProviderCosts.IPFSOASIS.ComputeCostPerHour` | number | `0.15` |
| `OASIS.OASISHyperDriveConfig.CostConfig.ProviderCosts.IPFSOASIS.NetworkCostPerGB` | number | `0.01` |
| `OASIS.OASISHyperDriveConfig.CostConfig.ProviderCosts.IPFSOASIS.TransactionCost` | number | `0.0005` |
| `OASIS.OASISHyperDriveConfig.CostConfig.ProviderCosts.IPFSOASIS.ApiCallCost` | number | `0.0001` |
| `OASIS.OASISHyperDriveConfig.CostConfig.ProviderCosts.IPFSOASIS.TotalCost` | number | `0.19` |
| `OASIS.OASISHyperDriveConfig.CostConfig.ProviderCosts.IPFSOASIS.Currency` | string | `"USD"` |
| `OASIS.OASISHyperDriveConfig.CostConfig.ProviderCosts.IPFSOASIS.LastUpdated` | string | `"2026-02-25T20:56:14.2892892Z"` |
| `OASIS.OASISHyperDriveConfig.CostConfig.ProviderCosts.IPFSOASIS.CostEfficiencyScore` | number | `80` |
| `OASIS.OASISHyperDriveConfig.PerformanceConfig` | section |  |
| `OASIS.OASISHyperDriveConfig.PerformanceConfig.IsEnabled` | bool | `true` |
| `OASIS.OASISHyperDriveConfig.PerformanceConfig.MaxResponseTimeMs` | number | `1000` |
| `OASIS.OASISHyperDriveConfig.PerformanceConfig.MaxErrorRate` | number | `0.05` |
| `OASIS.OASISHyperDriveConfig.PerformanceConfig.MinUptime` | number | `99.0` |
| `OASIS.OASISHyperDriveConfig.PerformanceConfig.MinThroughputMbps` | number | `10` |
| `OASIS.OASISHyperDriveConfig.PerformanceConfig.MaxConcurrentConnections` | number | `100` |
| `OASIS.OASISHyperDriveConfig.PerformanceConfig.QueueDepthThreshold` | number | `50` |
| `OASIS.OASISHyperDriveConfig.PerformanceConfig.MaxCpuUsage` | number | `80.0` |
| `OASIS.OASISHyperDriveConfig.PerformanceConfig.MaxMemoryUsage` | number | `80.0` |
| `OASIS.OASISHyperDriveConfig.SecurityConfig` | section |  |
| `OASIS.OASISHyperDriveConfig.SecurityConfig.IsEnabled` | bool | `true` |
| `OASIS.OASISHyperDriveConfig.SecurityConfig.RequireEncryption` | bool | `true` |
| `OASIS.OASISHyperDriveConfig.SecurityConfig.RequireAuthentication` | bool | `true` |
| `OASIS.OASISHyperDriveConfig.SecurityConfig.RequireAuthorization` | bool | `true` |
| `OASIS.OASISHyperDriveConfig.SecurityConfig.MaxRetryAttempts` | number | `3` |
| `OASIS.OASISHyperDriveConfig.SecurityConfig.SessionTimeoutMs` | number | `300000` |
| `OASIS.OASISHyperDriveConfig.SecurityConfig.MaxConcurrentSessions` | number | `10` |
| `OASIS.OASISHyperDriveConfig.SecurityConfig.AllowedIPs` | list | `[]` |
| `OASIS.OASISHyperDriveConfig.SecurityConfig.BlockedIPs` | list | `[]` |
| `OASIS.OASISHyperDriveConfig.SecurityConfig.SecurityHeaders` | section |  |
| `OASIS.OASISHyperDriveConfig.SecurityConfig.SecurityHeaders.X-Content-Type-Options` | string | `"nosniff"` |
| `OASIS.OASISHyperDriveConfig.SecurityConfig.SecurityHeaders.X-Frame-Options` | string | `"DENY"` |
| `OASIS.OASISHyperDriveConfig.SecurityConfig.SecurityHeaders.X-XSS-Protection` | string | `"1; mode=block"` |
| `OASIS.OASISHyperDriveConfig.MonitoringConfig` | section |  |
| `OASIS.OASISHyperDriveConfig.MonitoringConfig.IsEnabled` | bool | `true` |
| `OASIS.OASISHyperDriveConfig.MonitoringConfig.MetricsCollectionIntervalMs` | number | `30000` |
| `OASIS.OASISHyperDriveConfig.MonitoringConfig.MaxMetricsHistory` | number | `100` |
| `OASIS.OASISHyperDriveConfig.MonitoringConfig.AlertThreshold` | number | `5` |
| `OASIS.OASISHyperDriveConfig.MonitoringConfig.EnableRealTimeMonitoring` | bool | `true` |
| `OASIS.OASISHyperDriveConfig.MonitoringConfig.EnablePerformanceProfiling` | bool | `true` |
| `OASIS.OASISHyperDriveConfig.MonitoringConfig.EnableCostTracking` | bool | `true` |
| `OASIS.OASISHyperDriveConfig.MonitoringConfig.EnableGeographicTracking` | bool | `true` |
| `OASIS.OASISHyperDriveConfig.MonitoringConfig.MonitoringEndpoints` | list | `[]` |
| `OASIS.OASISHyperDriveConfig.MonitoringConfig.CustomMetrics` | section |  |
| `OASIS.DataDirectory` | string | `"oasis-data"` |
| `OASIS.OLand` | section |  |
| `OASIS.OLand.Enabled` | bool | `false` |
| `OASIS.OLand.MaximumParcelsPerOrder` | number | `1024` |
| `OASIS.OLand.FulfilmentPollSeconds` | number | `10` |
| `OASIS.OLand.QuoteMinutes` | number | `10` |
| `OASIS.OLand.CheckoutMinutes` | number | `30` |
| `OASIS.OLand.MongoDatabase` | string | `"oasis_oland"` |
| `OASIS.OLand.StripeWebhookSecret` | string | `""` |
| `OASIS.OLand.PublicApiBaseUrl` | string | `""` |
| `OASIS.OLand.SuccessUrl` | string | `""` |
| `OASIS.OLand.CancelUrl` | string | `""` |
| `OASIS.OLand.CoinGeckoDemoApiKey` | string | `""` |
| `OASIS.OLand.Chains` | section |  |
| `OASIS.NFT` | section |  |
| `OASIS.NFT.PaidPlanMaximumNumberToMint` | number | `10` |
| `OASIS.NFT.MaximumNumberToMint` | number | `1024` |
| `OASIS.NFT.PaidPlanMintChains` | list | `["SolanaOASIS"]` |
| `OASIS.NFT.PaidPlanMintStorageProviders` | list | `["Default", "None", "MongoDBOASIS", "SQLLiteDBOASIS", "SQ...` |
| `OASIS.IsProduction` | bool | `false` |

<!-- dna-key-index:end -->
