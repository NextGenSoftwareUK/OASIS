using System;
using System.Collections.Generic;
using NextGenSoftware.ErrorHandling;
using NextGenSoftware.Logging;
using NextGenSoftware.OASIS.API.Core.Configuration;

namespace NextGenSoftware.OASIS.API.DNA
{
    public static class HyperDriveModes
    {
        public const string Legacy = "Legacy";
        public const string V2 = "OASISHyperDrive2";
    }

    public class OASISDNA
    {
        public OASIS OASIS { get; set; } = new OASIS();
    }

    /// <summary>OASIS.NFT: minting settings.</summary>
    public class NFTSettings
    {
        public const int DefaultMaximumNumberToMint = 1024;
        public const int DefaultPaidPlanMaximumNumberToMint = 10;

        /// <summary>Whether avatars on a paid plan may mint yet. While false only Wizards mint, and a paid user is told
        /// it is not available yet.</summary>
        public bool PaidPlanMintingEnabled { get; set; } = false;

        /// <summary>The most NFTs one mint or remint request may create for a Wizard or this node's own work, counting every
        /// Web3 entry and its NumberToMint. The default matches the largest OLAND order. Below 1 means the default.</summary>
        public int MaximumNumberToMint { get; set; } = DefaultMaximumNumberToMint;

        /// <summary>The most NFTs one request may create for an avatar that is not a Wizard. Below 1 means the default.</summary>
        public int PaidPlanMaximumNumberToMint { get; set; } = DefaultPaidPlanMaximumNumberToMint;

        /// <summary>The chains (ProviderType names) an avatar that is not a Wizard may mint on, because this node pays the
        /// fee. An array, so a configured list replaces the default rather than adding to it.</summary>
        public string[] PaidPlanMintChains { get; set; } = { "SolanaOASIS" };

        /// <summary>Where the data of an NFT minted by an avatar that is not a Wizard may be saved. A chain here would be a
        /// transaction this node pays for.</summary>
        public string[] PaidPlanMintStorageProviders { get; set; } =
            { "Default", "None", "MongoDBOASIS", "SQLLiteDBOASIS", "SQLServerDBOASIS", "Neo4jOASIS", "IPFSOASIS", "PinataOASIS" };
    }

    public class OASIS
    {
        //public string CurrentLiveVersion { get; set; }
        //public string CurrentStagingVersion { get; set; }
        //public string OASISVersion { get; set; }
        /// <summary>True in the production deployment's DNA (Railway production sets it). Informational: no code branches on it yet.</summary>
        public bool IsProduction { get; set; } = false;
        public string Terms { get; set; }
        public LoggingSettings Logging { get; set; }
        public ErrorHandlingSettings ErrorHandling { get; set; }
        public SecuritySettings Security { get; set; }
        public EmailSettings Email { get; set; }
        public StorageProviderSettings StorageProviders { get; set; }
        /// <summary>The host this node runs on. Decides which providers it can use.</summary>
        public ONODEHostingSettings ONODE { get; set; } = new ONODEHostingSettings();
        public OASISHyperDriveConfig OASISHyperDriveConfig { get; set; }
        public NativeImportSettings NativeImport { get; set; } = new NativeImportSettings();
        public SandboxSettings Sandbox { get; set; } = new SandboxSettings();
        /// <summary>Opt-in record of who read a holon (ids only). Off by default.</summary>
        public AccessLogSettings AccessLog { get; set; } = new AccessLogSettings();
        /// <summary>Opt-in tamper-evident holon version history: master switch and key. Off by default; avatars and apps choose per owner/app.</summary>
        public HolonSealSettings HolonSeal { get; set; } = new HolonSealSettings();
        /// <summary>OCHAIN: tamper-evident, publicly provable holons. Off by default. See <see cref="OChainSettings"/>.</summary>
        public OChainSettings OChain { get; set; } = new OChainSettings();

        /// <summary>Opt-in purge of earlier saved versions of deleted holons (master switch, default off). See <see cref="VersionPurgeSettings"/>.</summary>
        public VersionPurgeSettings VersionPurge { get; set; } = new VersionPurgeSettings();
        /// <summary>Owner usage views, usage warnings (with email) and app pay-as-you-go. Node defaults; people and apps can override.</summary>
        public UsageVisibilitySettings UsageVisibility { get; set; } = new UsageVisibilitySettings();
        public OLandCommerceSettings OLand { get; set; } = new OLandCommerceSettings();
        /// <summary>NFT settings: the most NFTs one mint request may create. See <see cref="NFTSettings"/>.</summary>
        public NFTSettings NFT { get; set; } = new NFTSettings();
        public CqlSettings Cql { get; set; } = new CqlSettings();
        public Web6Settings Web6 { get; set; } = new Web6Settings();
        /// <summary>Competition boards (leaderboards).</summary>
        public CompetitionSettings Competition { get; set; } = new CompetitionSettings();
        /// <summary>WEB8 mesh settings. See <see cref="Web8Settings"/>.</summary>
        public Web8Settings Web8 { get; set; } = new Web8Settings();
        
        // HyperDrive mode switch: "Legacy" or "OASISHyperDrive2"
        public string HyperDriveMode { get; set; } = HyperDriveModes.Legacy;
        
        // Enhanced HyperDrive Configuration
        public ReplicationRulesConfig ReplicationRules { get; set; } = new ReplicationRulesConfig();
        public FailoverRulesConfig FailoverRules { get; set; } = new FailoverRulesConfig();
        public SubscriptionConfig SubscriptionConfig { get; set; } = new SubscriptionConfig();
        public DataPermissionsConfig DataPermissions { get; set; } = new DataPermissionsConfig();
        public IntelligentModeConfig IntelligentMode { get; set; } = new IntelligentModeConfig();
        
        public ONETConfig ONET { get; set; } = new ONETConfig();
        public OfflineSessionGrantSettings OfflineSessionGrants { get; set; } = new OfflineSessionGrantSettings();
        public MessagingPushSettings MessagingPush { get; set; } = new MessagingPushSettings();
        /// <summary>Per-avatar send and group-invitation limits. See <see cref="MessagingSettings"/>.</summary>
        public MessagingSettings Messaging { get; set; } = new MessagingSettings();

        /// <summary>The id of the OASIS system account. Boot finds that account by its email and sets this every boot, discarding any
        /// value configured here, so leave it empty: a copied id that matches no record is never used.</summary>
        public string OASISSystemAccountId { get; set; }
        public string OASISAPIURL { get; set; }
        public string NetworkId { get; set; } = "onet-network";
        /// <summary>Directory where OASIS persists runtime state (quota counters, discovered ONET peers, etc.). Relative paths are resolved against the working directory.</summary>
        public string DataDirectory { get; set; } = "oasis-data";
        public Guid SettingsLookupHolonId { get; set; } = Guid.Empty;
        // Stats caching controls
        public bool StatsCacheEnabled { get; set; } = false;
        public int StatsCacheTtlSeconds { get; set; } = 45;
    }

    /// <summary>
    /// Native data import: whether the server may reach private addresses, and every limit and timeout the readers apply. All
    /// values are written here once; the readers take them from DNA and never carry their own copies.
    /// </summary>
    public class NativeImportSettings
    {
        /// <summary>
        /// Lets native data import connect to loopback, private and link-local addresses. Leave false on any hosted node: a stranger
        /// supplying "localhost" would otherwise reach the server's own network. Enable it only on a development machine that imports
        /// from local services.
        /// </summary>
        public bool AllowPrivateAddresses { get; set; } = false;

        /// <summary>Records one import may read per source on the sandbox (<see cref="SandboxSettings.Enabled"/>).</summary>
        public int SandboxMaximumRecordsPerSource { get; set; } = 500;
        /// <summary>Records one import may read per source for a signed-in avatar that is not a Wizard and imports its own database. Wizards are not capped.</summary>
        public int UserMaximumRecordsPerSource { get; set; } = 5000;
        /// <summary>Records a preview returns when a request does not say.</summary>
        public int DefaultPreviewRecords { get; set; } = 5;
        /// <summary>The most records a preview may ask for.</summary>
        public int MaximumPreviewRecords { get; set; } = 20;
        /// <summary>Records per page a reader is asked for.</summary>
        public int MaximumPageSize { get; set; } = 1000;

        /// <summary>Seconds a reader waits to open a connection to a caller's system.</summary>
        public int ConnectTimeoutSeconds { get; set; } = 10;
        /// <summary>Seconds a single read from a caller's system may take.</summary>
        public int ReadTimeoutSeconds { get; set; } = 30;
        /// <summary>Seconds a host name may take to resolve before it is refused.</summary>
        public int DnsTimeoutSeconds { get; set; } = 5;

        /// <summary>Records per page when a request does not say.</summary>
        public int DefaultPageSize { get; set; } = 200;
        /// <summary>Records per source one import reads when a request does not say.</summary>
        public int DefaultMaximumRecordsPerSource { get; set; } = 10000;

        /// <summary>Largest SQLite file a caller may upload, in megabytes.</summary>
        public int MaximumSqliteUploadMegabytes { get; set; } = 8;
        /// <summary>Most accounts one Solana program may own for an import to proceed; more is refused rather than partly imported.</summary>
        public int MaximumSolanaAccountsPerProgram { get; set; } = 10000;
        /// <summary>Seconds one Solana getProgramAccounts snapshot is reused so every page of an import is consistent.</summary>
        public int SolanaSnapshotSeconds { get; set; } = 60;
        /// <summary>Largest IPFS directory listing read from a node, in megabytes.</summary>
        public int MaximumIpfsListingMegabytes { get; set; } = 4;
        /// <summary>Largest SOLID resource read, in megabytes.</summary>
        public int MaximumSolidResourceMegabytes { get; set; } = 1;
        /// <summary>Most node labels listed when a Neo4j connection does not name them.</summary>
        public int MaximumNeo4jDiscoveredLabels { get; set; } = 200;

        /// <summary>Secret that encrypts connections an avatar saves for later imports (AES-256-GCM). Leave empty to refuse saving connections; set a long random value on any node that offers them.</summary>
        public string ConnectionEncryptionKey { get; set; } = "";
        /// <summary>Most connections one avatar may save.</summary>
        public int MaximumSavedConnectionsPerAvatar { get; set; } = 10;
    }

    /// <summary>How CQL queries apply what holon owners have chosen to share (see Docs/Devs/HOLON_PERMISSIONS.md).</summary>
    public class CqlSettings
    {
        /// <summary>
        /// Queries also return holons whose owner granted the caller (or a group they are in, or everyone) read. Off: queries
        /// return only the caller's own and public holons, as before.
        /// </summary>
        public bool SharedReads { get; set; } = true;
        /// <summary>
        /// Also return holons below one that granted read to everything beneath it. Used only on a provider that can walk up
        /// the parent chain natively (MongoDBOASIS, SQLLiteDBOASIS and Neo4jOASIS); other providers keep the plain shared rule.
        /// </summary>
        public bool InheritedReads { get; set; } = true;
        /// <summary>Seconds a caller's group list is reused between queries; group membership changes take effect within this time.</summary>
        public int GroupCacheSeconds { get; set; } = 15;
    }

    public class SandboxSidecarSettings
    {
        /// <summary>Start each sidecar when its source is first used and stop it when idle, instead of running all of them all the time.</summary>
        public bool OnDemand { get; set; } = false;
        /// <summary>Minutes without a request before a sidecar is stopped. At least 2.</summary>
        public int IdleMinutes { get; set; } = 10;
        /// <summary>Comma-separated source providers whose sidecars always run, for example during a live demo.</summary>
        public string AlwaysOn { get; set; } = "";
        /// <summary>Runs the sandbox IPFS (Kubo) node. The environment variable OASIS_SANDBOX_IPFS (true or false), when set, overrides this.</summary>
        public bool IPFS { get; set; } = false;
        /// <summary>Runs the sandbox Solid community server. The environment variable OASIS_SANDBOX_SOLID (true or false), when set, overrides this.</summary>
        public bool Solid { get; set; } = false;
        /// <summary>Runs the sandbox PouchDB source. The environment variable OASIS_SANDBOX_POUCHDB (true or false), when set, overrides this.</summary>
        public bool PouchDB { get; set; } = false;
        /// <summary>Runs the sandbox OrbitDB source. The environment variable OASIS_SANDBOX_ORBITDB (true or false), when set, overrides this.</summary>
        public bool OrbitDB { get; set; } = false;
        /// <summary>Runs the sandbox Gun relay. The environment variable OASIS_SANDBOX_GUN (true or false), when set, overrides this.</summary>
        public bool Gun { get; set; } = false;
        /// <summary>Runs the sandbox Waku (Logos Delivery) node. The environment variable OASIS_SANDBOX_WAKU (true or false), when set, overrides this.</summary>
        public bool Waku { get; set; } = false;
        /// <summary>Runs the sandbox DuckDB source. The environment variable OASIS_SANDBOX_DUCKDB (true or false), when set, overrides this.</summary>
        public bool DuckDB { get; set; } = false;
        /// <summary>Runs the sandbox NATS server. The environment variable OASIS_SANDBOX_NATS (true or false), when set, overrides this.</summary>
        public bool NATS { get; set; } = false;
        /// <summary>Runs the sandbox Dapr sidecar. The environment variable OASIS_SANDBOX_DAPR (true or false), when set, overrides this.</summary>
        public bool Dapr { get; set; } = false;
        /// <summary>Runs the sandbox OpenVINO model server. The environment variable OASIS_SANDBOX_OPENVINO (true or false), when set, overrides this.</summary>
        public bool OpenVINO { get; set; } = false;
        /// <summary>Runs the sandbox HoloNET sandbox (it uses WEB4's own Holochain conductor and needs OnDemand). The environment variable OASIS_SANDBOX_HOLONET (true or false), when set, overrides this.</summary>
        public bool HoloNET { get; set; } = false;
    }

    /// <summary>The public sandbox: whether this node is one, how its throwaway demo avatars are named, limited and cleaned up.</summary>
    public class SandboxSettings
    {
        /// <summary>Allows the fixed Development WEB4 website origin to use browser session cookies on a Development server.</summary>
        public bool EnableDevelopmentWeb4Preview { get; set; }

        /// <summary>Turns the sandbox endpoints and the demo avatar cleanup on. Only the sandbox deployment sets this.</summary>
        public bool Enabled { get; set; } = false;
        /// <summary>How the container runs the sandbox source sidecars. Read by Docker/host-sandbox-ondemand.cjs.</summary>
        public SandboxSidecarSettings Sidecars { get; set; } = new SandboxSidecarSettings();
        /// <summary>The providers a demo avatar's HyperDrive settings route across, comma-separated.</summary>
        public string Providers { get; set; } = "MongoDBOASIS, SQLLiteDBOASIS, Neo4jOASIS";

        /// <summary>Demo avatars are named <c>&lt;prefix&gt;&lt;random hex&gt;</c>. Cleanup only ever removes an avatar with this prefix AND the email domain below.</summary>
        public string DemoAvatarUsernamePrefix { get; set; } = "sandbox-";
        /// <summary>Demo avatars get the email <c>&lt;username&gt;@&lt;domain&gt;</c>.</summary>
        public string DemoAvatarEmailDomain { get; set; } = "sandbox.oasisomniverse.one";

        /// <summary>Minutes after creation that a demo avatar and everything it owns is removed.</summary>
        public int DemoAvatarRetentionMinutes { get; set; } = 1440;
        /// <summary>Minutes between cleanup sweeps.</summary>
        public int CleanupIntervalMinutes { get; set; } = 15;
        /// <summary>Minutes after start-up before the first cleanup sweep.</summary>
        public int CleanupInitialDelayMinutes { get; set; } = 1;
        /// <summary>Most demo avatars one sweep removes, oldest first.</summary>
        public int MaximumAvatarsRemovedPerSweep { get; set; } = 50;

        /// <summary>Seconds a visitor's provider stays offline when the request does not say.</summary>
        public int ProviderOfflineDefaultSeconds { get; set; } = 60;
        /// <summary>Shortest and longest time a visitor may take a provider offline for, in seconds, so a demo can never leave one down.</summary>
        public int ProviderOfflineMinimumSeconds { get; set; } = 5;
        public int ProviderOfflineMaximumSeconds { get; set; } = 120;

        /// <summary>The Neo4j label of the demo shop's loyalty members. It must also be listed in Neo4jOASIS.NativeImportLabels for the demo to be readable.</summary>
        public string DemoNeo4jLabel { get; set; } = "ShopLoyaltyMember";

        /// <summary>Demo avatars one address may create per hour.</summary>
        public int MaximumSessionsPerAddressPerHour { get; set; } = 20;
        /// <summary>Demo avatars the whole sandbox may create per 24 hours.</summary>
        public int MaximumSessionsPerDay { get; set; } = 1000;
    }


    public class OfflineSessionGrantSettings
    {
        /// <summary>Enables authenticated issuance of signed, device-bound Edge Runtime offline grants.</summary>
        public bool Enabled { get; set; }
        /// <summary>Name of the environment variable containing the base64 PKCS#8 ECDSA P-256 private key. The private key is never stored in OASISDNA.</summary>
        public string SigningPrivateKeyEnvironmentVariable { get; set; } = "OASIS_OFFLINE_GRANT_SIGNING_PRIVATE_KEY";
        /// <summary>Optional environment variable containing the base64 SubjectPublicKeyInfo. Use this to pin a different signing identity per deployment environment.</summary>
        public string SigningPublicKeyEnvironmentVariable { get; set; } = string.Empty;
        /// <summary>Base64 SubjectPublicKeyInfo for the signing key, pinned into Edge client release configuration.</summary>
        public string SigningPublicKey { get; set; } = string.Empty;
        /// <summary>Maximum grant lifetime. Requested lifetimes must be positive and are capped at this value.</summary>
        public int MaximumLifetimeMinutes { get; set; } = 1440;
        /// <summary>Exact scopes this ONODE is authorized to issue. Empty means no scopes can be issued.</summary>
        public List<string> AllowedScopes { get; set; } = new List<string>();
    }

    /// <summary>Competition boards (leaderboards).</summary>
    public class CompetitionSettings
    {
        /// <summary>
        /// Most points one avatar can gain on one competition board (one competition type and season) in one UTC day.
        /// Further gains that day are not added and the caller gets a warning. Karma boards are exempt: they mirror
        /// karma, which has its own rules. 0 turns the cap off.
        /// </summary>
        public long MaxScoreGainPerDay { get; set; } = 500;
    }

    /// <summary>
    /// WEB8 galactic mesh. A node's endpoint URL is contacted by the server when a message is relayed, so by default only https
    /// URLs whose host resolves to public addresses are accepted, at registration and again on every connection.
    /// </summary>
    public class Web8Settings
    {
        /// <summary>
        /// Lets mesh nodes use http URLs and loopback, private or link-local addresses. Development machines only: on a hosted
        /// node it would let any registered endpoint point the relay at the server's own network. Default false.
        /// </summary>
        public bool AllowDevelopmentMeshEndpoints { get; set; } = false;
    }

    /// <summary>
    /// Settings for WEB6 - the unified AI abstraction/aggregation layer (NextGenSoftware.OASIS.Web6.*), covering
    /// the multi-provider completion router (AIProviderManager), the FAHRN reasoning-network controller agent
    /// (FAHRNManager) and the Holonic BRAID shared reasoning-graph memory (HolonicBraidManager).
    /// </summary>
    public class Web6Settings
    {
        /// <summary>Default AIProviderType (e.g. "Auto", "OpenAI", "Anthropic", "OpenServ") used by /v1/complete when CompletionRequest.Provider is "auto" or not set.</summary>
        public string DefaultProvider { get; set; } = "Auto";

        public string OllamaBaseUrl { get; set; } = "";
        public string OllamaFreeModel { get; set; } = "";

        /// <summary>Default model id used when CompletionRequest.Model is "auto" or not set and the resolved provider is OpenServ.</summary>
        public string DefaultOpenServModel { get; set; } = "gpt-5.4";

        /// <summary>Routing priority used by AIProviderManager.ResolveProviderCandidates when Provider is "auto" and Routing.Priority is not set on the request: "quality", "latency", or "cost" (default).</summary>
        public string DefaultRoutingPriority { get; set; } = "cost";

        /// <summary>When true, AIProviderManager.CompleteAsync fails over to the next configured provider candidate on error (overridable per-request via CompletionRequest.Routing.Fallback).</summary>
        public bool DefaultRoutingFallbackEnabled { get; set; } = true;

        /// <summary>
        /// When true and CompletionRequest.Provider is "auto", route through the OpenServ SERV gateway instead of
        /// calling providers directly. OpenServ reaches OpenAI, Anthropic, Google, xAI, Qwen and DeepSeek behind a
        /// single SERV_API_KEY / ApiKeys.OpenServ. Overridable per-request via CompletionRequest.Routing.UseOpenServ.
        /// </summary>
        public bool PreferOpenServ { get; set; } = false;

        /// <summary>
        /// When true, /v1/complete automatically runs the FAHRN reasoning-network dispatch step before calling the
        /// AI provider, injecting the returned Mermaid execution plan into the system context. This improves
        /// multi-step reasoning at the cost of extra latency. Overridable per-request via CompletionRequest.UseFAHRN.
        /// </summary>
        public bool EnableFAHRN { get; set; } = false;

        /// <summary>
        /// When true, /v1/complete fetches the shared Holonic BRAID reasoning graph for the request's task type
        /// and injects it into the system context before calling the provider. Reasoning patterns compound globally
        /// across all users. Overridable per-request via CompletionRequest.UseHolonicBraid.
        /// </summary>
        public bool EnableHolonicBraid { get; set; } = false;

        /// <summary>
        /// Key that seals the secrets WEB6 keeps in holon metadata (avatar provider keys, orchestrator adapter tokens)
        /// with AES-256-GCM: the base64 of 32 random bytes. Required: WEB6 refuses to start without it. When empty, the
        /// WEB6_VAULT_KEY environment variable is used. A secret: set it only in the deployed DNA (Railway
        /// OASIS_DNA_JSON) or a local untracked DNA, never in a committed file.
        /// </summary>
        public string VaultKey { get; set; } = "";

        public OpenServSettings OpenServ { get; set; } = new OpenServSettings();
        public FAHRNSettings FAHRN { get; set; } = new FAHRNSettings();
        public HolonicBraidSettings HolonicBraid { get; set; } = new HolonicBraidSettings();
        public HolonicMemorySettings HolonicMemory { get; set; } = new HolonicMemorySettings();
        public LeelaAISettings LeelaAI { get; set; } = new LeelaAISettings();

        /// <summary>
        /// AI provider API keys. Environment variables always take priority (OPENAI_API_KEY, ANTHROPIC_API_KEY, etc.)
        /// and override these values at runtime. Set keys here for local development so you don't need to configure
        /// environment variables on your machine. Leave blank in production and use environment variables instead.
        /// </summary>
        public Web6ApiKeysSettings ApiKeys { get; set; } = new Web6ApiKeysSettings();

        /// <summary>Base URL for Web4 API — used by avatar context injection and StarnetContextManager. Env var WEB4_API_BASE_URL takes priority.</summary>
        public string Web4BaseUrl { get; set; } = "https://api.oasisomniverse.one";

        /// <summary>Base URL for Web5 API — used by avatar context injection and StarnetContextManager. Env var WEB5_API_BASE_URL takes priority.</summary>
        public string Web5BaseUrl { get; set; } = "https://api.star.oasisomniverse.one";

        /// <summary>
        /// Public base URL of this deployment's WEB6 API, used by WEB4's CQL ask route (POST api/data/query-cql/ask) to draft a
        /// query; the caller's bearer token is sent there. Env var OASIS_WEB6_BASE_URL takes priority. Never derived from a
        /// request's Host header. Empty by default so a deployment whose DNA does not name its WEB6 never sends a bearer
        /// token to another environment's WEB6: the ask route then answers that it is not configured. Every environment's
        /// DNA sets its own WEB6 URL.
        /// </summary>
        public string Web6BaseUrl { get; set; } = "";

        /// <summary>When true, inject avatar context (Web4 karma + Web5 quests) into every completion request that has an AvatarId set. Overridable per-request via CompletionRequest.InjectAvatarContext.</summary>
        public bool InjectAvatarContext { get; set; } = false;

        /// <summary>When true, Web6 registers itself as an MCP orchestrator in its own registry on startup so FAHRN agents can call back into any OASIS tool.</summary>
        public bool SelfRegisterAsOrchestrator { get; set; } = true;

        /// <summary>Per-avatar monthly USD spend limit. 0 = no limit. CompletionController returns 429 when exceeded.</summary>
        public double DefaultMonthlyBudgetUSD { get; set; } = 0;

        /// <summary>Per-avatar daily token limit (prompt + completion). 0 = no limit.</summary>
        public int DefaultDailyTokenLimit { get; set; } = 0;

        /// <summary>Settings for the semantic response cache (Priority 13).</summary>
        public Web6CacheSettings Cache { get; set; } = new Web6CacheSettings();
    }

    public class Web6CacheSettings
    {
        /// <summary>Default TTL in seconds for cached completions (0 = disabled globally). Overridable per-request via CompletionRequest.CacheTtlSeconds.</summary>
        public int DefaultTtlSeconds { get; set; } = 3600;

        /// <summary>Cosine similarity threshold (0–1) above which a cached response is returned. Overridable per-request via CompletionRequest.CacheSimilarityThreshold.</summary>
        public double SimilarityThreshold { get; set; } = 0.95;

        /// <summary>Maximum number of cached entries to keep in memory (LRU eviction when exceeded).</summary>
        public int MaxEntries { get; set; } = 1000;
    }

    /// <summary>
    /// API keys for every AI provider supported by WEB6's AIProviderManager.
    /// Environment variables (OPENAI_API_KEY, ANTHROPIC_API_KEY, etc.) always win over these values.
    /// These are the fallback used when the corresponding environment variable is absent or empty.
    /// Do NOT commit real keys to source control — use environment variables in production.
    /// </summary>
    public class Web6ApiKeysSettings
    {
        public string OpenAI { get; set; } = "";
        public string Anthropic { get; set; } = "";
        public string Gemini { get; set; } = "";
        public string GeminiFree { get; set; } = "";
        public string OpenRouter { get; set; } = "";
        public string Groq { get; set; } = "";
        public string Mistral { get; set; } = "";
        public string Cohere { get; set; } = "";
        public string XAI { get; set; } = "";
        public string DeepSeek { get; set; } = "";
        public string HuggingFace { get; set; } = "";
        public string AzureOpenAI { get; set; } = "";
        public string StabilityAI { get; set; } = "";
        /// <summary>OpenServ SERV gateway key — reaches OpenAI, Anthropic, Google, xAI, Qwen, DeepSeek behind one key.</summary>
        public string OpenServ { get; set; } = "";
        /// <summary>Leela AI API key. Env var LEELA_API_KEY takes priority.</summary>
        public string LeelaAI { get; set; } = "";
    }

    /// <summary>Settings for Leela AI — spiritual intelligence / karmic-pattern reasoning provider.</summary>
    public class LeelaAISettings
    {
        /// <summary>Leela AI Lambda endpoint. Env var LEELA_BASE_URL takes priority.</summary>
        public string BaseUrl { get; set; } = "https://namozyqyvwf62hqxpzujt7e5hq0njhge.lambda-url.eu-west-1.on.aws/";
    }

    /// <summary>
    /// Settings for the OpenServ provider - the SERV inference gateway that reaches every model in the SERV
    /// catalog (OpenAI, Anthropic, Google, xAI, Qwen, DeepSeek) behind one SERV_API_KEY via an OpenAI-compatible
    /// chat/completions endpoint. See https://docs.openserv.ai/serv-reasoning/sdk-integration
    /// </summary>
    public class OpenServSettings
    {
        /// <summary>The OpenAI-compatible chat/completions base URL for the SERV inference gateway.</summary>
        public string BaseUrl { get; set; } = "https://inference-api.openserv.ai/v1/chat/completions";

        /// <summary>Default model id used when none is specified on the request (kept in sync with OpenServCatalog.DefaultModel in NextGenSoftware.OASIS.Web6.Core).</summary>
        public string DefaultModel { get; set; } = "gpt-5.4";

        /// <summary>The full list of model ids in the SERV catalog. Mirrors NextGenSoftware.OASIS.Web6.Core.Models.OpenServCatalog.Models and the OASIS IDE's OPENSERV_MODELS list - kept here too so the catalog is configurable/overridable per deployment without a code change.</summary>
        // Replaced, not appended: a configured list is the list, otherwise it is added to these defaults.
        [Newtonsoft.Json.JsonProperty(ObjectCreationHandling = Newtonsoft.Json.ObjectCreationHandling.Replace)]
        public List<string> AvailableModels { get; set; } = new List<string>
        {
            "gpt-5.5", "gpt-5.4", "gpt-5.4-mini", "gpt-5.4-nano",
            "o3", "o3-mini", "o3-pro", "o4-mini",
            "claude-opus-4.6", "claude-sonnet-4.6", "claude-haiku-4.5",
            "gemini-flash-latest", "gemini-pro-latest", "gemma-4-26b-a4b-it", "gemma-4-31b-it",
            "grok-4.3", "grok-4.20",
            "qwen3.6-flash", "qwen3.6-max-preview",
            "deepseek-v4-pro", "deepseek-v4-flash"
        };
    }

    /// <summary>
    /// Settings for FAHRN - the Fractal Adaptive Holonic Reasoning Network controller agent (FAHRNManager) that
    /// scores, routes (Serial/Parallel/Decomposed), runs loop detection over, and learns from every registered
    /// reasoning agent.
    /// </summary>
    public class FAHRNSettings
    {
        /// <summary>The smoothing factor for the Exponential Moving Average used to update agent scores after every dispatch outcome (mirrors FAHRNManager.EMAAlpha). 0-1, higher reacts faster to recent outcomes.</summary>
        public double EMAAlpha { get; set; } = 0.2;

        /// <summary>Default DispatchMode ("Serial", "Parallel", or "Decomposed") used when a DispatchRequest does not specify one.</summary>
        public string DefaultDispatchMode { get; set; } = "Serial";

        /// <summary>When true, the WEB6 host automatically calls FAHRNManager.SeedDefaultOpenServAgentsAsync() once at startup so the reasoning network has agents to score/dispatch against without a manual seed call.</summary>
        public bool AutoSeedOpenServAgentsOnStartup { get; set; } = true;

        /// <summary>Maximum number of agents considered "leads" in Decomposed dispatch mode (mirrors the Take(3) used in FAHRNManager.DispatchDecomposedAsync).</summary>
        public int MaxDecomposedSubProblems { get; set; } = 3;

        /// <summary>Global default token ceiling for a full dispatch run (null = unlimited). Per-request MaxTotalTokens takes priority.</summary>
        public int? DefaultMaxTotalTokens { get; set; }

        /// <summary>Global default USD cost ceiling for a full dispatch run (null = unlimited). Per-request MaxCostUsd takes priority.</summary>
        public decimal? DefaultMaxCostUsd { get; set; }

        /// <summary>Global default token ceiling per individual agent call (null = unlimited). Per-request MaxTokensPerAgent takes priority.</summary>
        public int? DefaultMaxTokensPerAgent { get; set; }
    }

    /// <summary>Settings for the Holonic BRAID shared reasoning-graph memory (HolonicBraidManager) - persisted per task-type Mermaid execution plans that any agent can re-use at zero generation cost.</summary>
    public class HolonicBraidSettings
    {
        /// <summary>When true, a winning dispatch's Mermaid plan is persisted as the shared graph for its task type if none exists yet (mirrors the behaviour in FAHRNManager.DispatchAsync).</summary>
        public bool AutoPersistWinningPlan { get; set; } = true;
    }

    /// <summary>Settings for the Holonic Memory hierarchy (HolonicMemoryManager) - the fractal User/Agent/Session memory levels that FAHRN records dispatch outcomes into.</summary>
    public class HolonicMemorySettings
    {
        /// <summary>Default RetentionPolicy applied to newly-created HolonicMemory holons when none is specified.</summary>
        public string DefaultRetentionPolicy { get; set; } = "Default";

        /// <summary>When true, FAHRNManager.DispatchAsync records a session memory item for every dispatch outcome (mirrors RecordSessionMemoryAsync).</summary>
        public bool RecordDispatchOutcomes { get; set; } = true;
    }

    public class SecuritySettings
    {
        /// <summary>
        /// When true (the default, also when a DNA file leaves the key out), avatars returned by the AvatarManager carry no
        /// email verification token. A caller can still ask for the token explicitly with
        /// <c>HideAuthDetails(avatar, hideVerificationToken: false)</c>; the register route does this for a Wizard caller or a
        /// permitted programmatic sign-up, so the token then travels in the avatar's own verificationToken property.
        /// </summary>
        public bool HideVerificationToken { get; set; } = true;
        /// <summary>
        /// When true, a username or email counts as free only when the current provider and every provider named in
        /// AutoFailOverProvidersForCheckIf...AlreadyInUse answered "not found"; any other answer refuses the sign-up or
        /// change with "please try again". When false (default), only the current provider is asked and a failed lookup
        /// counts as free. Turn it on only once each of those providers reports a missing avatar as not found.
        /// </summary>
        public bool StrictAvatarAvailabilityCheck { get; set; } = false;
        /// <summary>
        /// When true (the default, also when a DNA file leaves the key out), avatars returned by the AvatarManager carry no
        /// refresh tokens. Sign-in and refresh replies still carry the caller's own refreshToken, set after hiding.
        /// An explicit <c>hideRefreshTokens</c> argument to <c>HideAuthDetails</c> wins over this setting.
        /// </summary>
        public bool HideRefreshTokens { get; set; } = true;
        public string SecretKey { get; set; }
        /// <summary>
        /// The secret that fixes server-made record ids (for example an avatar's map visit score record). It is its own key, never the
        /// JWT <see cref="SecretKey"/>: rotating the JWT key must not change record ids (that would orphan every record and reset the
        /// daily and season caps). Rotate it only with a migration. Empty means features that need it refuse to record. Default empty.
        /// </summary>
        public string RecordIdKey { get; set; } = "";
        public int RemoveOldRefreshTokensAfterXDays { set; get; }
        /// <summary>JWT (access token) expiration in minutes. Industry standard 5–60; default 15. Used when issuing tokens on authenticate/refresh.</summary>
        public int JwtTokenExpirationMinutes { get; set; } = 15;
        /// <summary>Refresh token expiration in days. Industry standard 1–30; default 7. Used when issuing refresh tokens and setting auth cookie expiry.</summary>
        public int RefreshTokenExpirationDays { get; set; } = 7;
        /// <summary>Optional second sign-in step (authenticator app). Off by default.</summary>
        public MfaSettings Mfa { get; set; } = new MfaSettings();
        public EncryptionSettings AvatarPassword { get; set; }
        public EncryptionSettings OASISProviderPrivateKeys { get; set; }
        /// <summary>Encryption settings applied to holon MetaData at rest. All layers are reversible (no BCrypt). Overridable per SaveHolon call via Holon.DataEncryptionOverride.</summary>
        public EncryptionSettings HolonDataEncryption { get; set; }
        /// <summary>When true each avatar is assigned a W3C DID (did:oasis:&lt;avatarId&gt;) and the DID is included in issued JWT tokens.</summary>
        public bool DIDEnabled { get; set; }
        /// <summary>DID challenge nonce store configuration.</summary>
        public DIDChallengeStoreSettings DIDChallengeStore { get; set; } = new();
        /// <summary>
        /// When true, all non-exempt requests must include the X-OASIS-API-Key header.
        /// Toggle on when you want to lock down the API to known clients only.
        /// Defaults to false so existing deployments are unaffected.
        /// </summary>
        public bool RequireApiKey { get; set; } = false;
        /// <summary>
        /// The expected value of the X-OASIS-API-Key header when RequireApiKey is true.
        /// OASIS_API_KEY environment variable takes priority over this at runtime (use for Railway secrets).
        /// Leave empty to disable the key check even when RequireApiKey is true.
        /// </summary>
        public string ApiKey { get; set; } = "";
        /// <summary>Per-IP rate limiting. Configurable per deployment; defaults provide sensible protection out of the box.</summary>
        public RateLimitingSettings RateLimiting { get; set; } = new RateLimitingSettings();
        /// <summary>
        /// Networks (CIDR) of the proxies in front of this host. Every OASIS web host (WEB4 to WEB10, STAR) takes the client
        /// address and scheme from X-Forwarded-For and X-Forwarded-Proto only when the connection comes from one of these
        /// networks, and never honours X-Forwarded-Host. Rate limits, session and sign-in records and audit entries use that
        /// address. An empty list trusts no proxy (the connecting address is the client).
        /// The default is the private and loopback ranges: on Railway a container is reachable only through Railway's edge,
        /// which connects from a private address, and a public client can never arrive from a private source address, so the
        /// defaults trust the edge without trusting any caller. Narrow it to the edge's actual range where that is known.
        /// </summary>
        [Newtonsoft.Json.JsonProperty(ObjectCreationHandling = Newtonsoft.Json.ObjectCreationHandling.Replace)]
        public List<string> TrustedProxyNetworks { get; set; } = new List<string>(DefaultTrustedProxyNetworks);
        /// <summary>The default of <see cref="TrustedProxyNetworks"/>: RFC 1918, carrier-grade NAT, unique local IPv6 and loopback.</summary>
        public static readonly IReadOnlyList<string> DefaultTrustedProxyNetworks = new[]
        {
            "10.0.0.0/8", "172.16.0.0/12", "192.168.0.0/16", "100.64.0.0/10", "fc00::/7", "127.0.0.0/8", "::1/128"
        };
        /// <summary>OIDC / OAuth 2.0 provider settings for HerzID white-label SSO.</summary>
        public OidcSettings Oidc { get; set; } = new OidcSettings();
        /// <summary>HerzID registration, vouching, QEA seal and voice biometric settings.</summary>
        public HerzIdSettings HerzId { get; set; } = new HerzIdSettings();
        /// <summary>General biometric authentication settings for all OASIS Avatars (independent of HerzID).</summary>
        public BiometricSettings Biometric { get; set; } = new BiometricSettings();
    }

    public class OidcSettings
    {
        /// <summary>Base URL of this OASIS instance as published to OIDC clients (e.g. "https://api.web4.oasisomniverse.one"): the issuer of every OIDC token and the base of the discovery document. Required when Enabled is true: the OAuth endpoints answer a configuration error while it is empty, and it is never taken from the request (its Host and X-Forwarded-Host headers are set by the client or a proxy). An absolute https URL (http only on a loopback host) with no query or fragment.</summary>
        public string Issuer { get; set; } = "";
        /// <summary>Display name returned in the OIDC discovery document.</summary>
        public string ProviderName { get; set; } = "OASIS";
        /// <summary>When true the /.well-known/openid-configuration, /oauth/jwks, /oauth/userinfo, /oauth/authorize and /oauth/token endpoints are active.</summary>
        public bool Enabled { get; set; } = false;
        /// <summary>Seconds an authorisation code stays valid after /oauth/authorize issues it. A code works once, for the client and redirect URI it was issued to. Default 60.</summary>
        public int AuthorizationCodeLifetimeSeconds { get; set; } = 60;
        /// <summary>The origins of the OASIS sign-in hub page(s) that may call /oauth/authorize from a browser with fetch and read the answer. Only these origins get CORS headers on that endpoint, and only a request from one of them that prefers application/json gets the JSON answer; every other request gets the normal 302. A client application's own origin never does, because the answer carries an authorisation code. Exact origins (scheme, host and port, https or http on a loopback host, no path or trailing slash). Default: none, so no browser origin can read the answer; the real hub origin goes in each deployment's DNA once the hub is live. Use a dedicated origin for the hub (for example a sign-in subdomain with a strict CSP and no third-party scripts): every script on a hub origin can read codes.</summary>
        // Replaced, not appended: a configured list is the list, otherwise it is added to these defaults.
        [Newtonsoft.Json.JsonProperty(ObjectCreationHandling = Newtonsoft.Json.ObjectCreationHandling.Replace)]
        public System.Collections.Generic.List<string> HubOrigins { get; set; } = new System.Collections.Generic.List<string>();
        /// <summary>The OAuth clients allowed to use this OASIS instance as their sign-in. A client that is not listed here is refused, and a redirect URI is only used when it equals one of the client's RedirectUris exactly. Default: none, so nothing can sign in through /oauth/authorize until a client is registered.</summary>
        // Replaced, not appended: a configured list is the list, otherwise it is added to these defaults.
        [Newtonsoft.Json.JsonProperty(ObjectCreationHandling = Newtonsoft.Json.ObjectCreationHandling.Replace)]
        public System.Collections.Generic.List<OidcClientSettings> Clients { get; set; } = new System.Collections.Generic.List<OidcClientSettings>();
        /// <summary>The RSA keys that sign ID tokens and OAuth access tokens (RS256), published without their private parts at /oauth/jwks. Required when Enabled is true: with no usable key the OAuth endpoints answer a configuration error (no key is generated and nothing falls back to the shared secret). Each key is at least 2048 bits. The newest key whose NotBefore has passed signs; every key not yet past RetireAfter is published and accepted, so a new key can be published before it signs and an old one kept until its tokens expire. Default: none. Create a key with Scripts/Oidc/new_oidc_signing_key.py and set its PEM with Scripts/Security/rotate_dna_secret.py, never in a committed file.</summary>
        // Replaced, not appended: a configured list is the list, otherwise it is added to these defaults.
        [Newtonsoft.Json.JsonProperty(ObjectCreationHandling = Newtonsoft.Json.ObjectCreationHandling.Replace)]
        public System.Collections.Generic.List<OidcSigningKeySettings> SigningKeys { get; set; } = new System.Collections.Generic.List<OidcSigningKeySettings>();
    }

    /// <summary>One RSA key that signs OIDC tokens (see OidcSettings.SigningKeys).</summary>
    public class OidcSigningKeySettings
    {
        /// <summary>The key id (kid) in the token header and the key set. Unique, and never reused for another key.</summary>
        public string Kid { get; set; } = "";
        /// <summary>The RSA private key in PEM form (PKCS#8 "PRIVATE KEY" or PKCS#1 "RSA PRIVATE KEY"), at least 2048 bits. A secret: set it in the deployment's DNA only.</summary>
        public string PrivateKeyPem { get; set; } = "";
        /// <summary>UTC time from which the key may sign (null: now). Publish a new key with a later NotBefore so clients have its public part before it signs.</summary>
        public System.DateTime? NotBefore { get; set; }
        /// <summary>UTC time after which the key is neither published nor accepted (null: never). Keep an old key until the tokens it signed have expired.</summary>
        public System.DateTime? RetireAfter { get; set; }
    }

    /// <summary>One registered OAuth client (an application that signs avatars in through this OASIS instance).</summary>
    public class OidcClientSettings
    {
        /// <summary>The client_id the application sends. Must be unique.</summary>
        public string ClientId { get; set; } = "";
        /// <summary>Display name for administrators.</summary>
        public string Name { get; set; } = "";
        /// <summary>Lower-case hex SHA-256 of the client secret for a confidential client (a server-side application). Leave empty for a public client (a browser or mobile application), which must use PKCE with the S256 method. Store only the hash here; the secret itself stays with the application.</summary>
        public string ClientSecretSha256 { get; set; } = "";
        /// <summary>The redirect URIs this client may use, compared character for character (scheme, host, port, path and query). Absolute URIs without a fragment; http only for localhost.</summary>
        // Replaced, not appended: a configured list is the list, otherwise it is added to these defaults.
        [Newtonsoft.Json.JsonProperty(ObjectCreationHandling = Newtonsoft.Json.ObjectCreationHandling.Replace)]
        public System.Collections.Generic.List<string> RedirectUris { get; set; } = new System.Collections.Generic.List<string>();
        /// <summary>The scopes this client may be granted (default openid, profile and email). It gets the requested scopes that are
        /// listed here; a request naming none of them, or a scope the server does not know, is refused. Add herzid for the HerzID
        /// claims. oasis_api gives the client the avatar's full WEB4 session token (wallets included), so list it only for a
        /// first-party application; without it the access token only works at /oauth/userinfo.</summary>
        // Replaced, not appended: a configured list is the list, otherwise it is added to these defaults.
        [Newtonsoft.Json.JsonProperty(ObjectCreationHandling = Newtonsoft.Json.ObjectCreationHandling.Replace)]
        public System.Collections.Generic.List<string> AllowedScopes { get; set; } = new System.Collections.Generic.List<string> { "openid", "profile", "email" };
    }

    public class HerzIdSettings
    {
        /// <summary>When true, HerzID registration, vouching and QEA seal endpoints are active.</summary>
        public bool Enabled { get; set; } = false;
        /// <summary>
        /// Server-side private seed used to compute the QEA seal (14th HerzID character) via HMAC-SHA256.
        /// Keep this secret — it is the Wiccian root authority equivalent on the OASIS side.
        /// Set via OASIS_HERZID_QEA_SEED environment variable in production.
        /// </summary>
        public string QeaPrivateSeed { get; set; } = "";
        /// <summary>
        /// Optional URL of the Wiccian QEA Registry REST API (e.g. "https://registry.wiccian.io").
        /// When set, OASIS calls the registry to issue/verify QEA certificates in addition to local computation.
        /// Leave empty to use local HMAC computation only (sufficient for Phase 1).
        /// </summary>
        public string WiccianRegistryUrl { get; set; } = "";
        /// <summary>API key for the Wiccian QEA Registry. Set via OASIS_WICCIAN_API_KEY environment variable.</summary>
        public string WiccianApiKey { get; set; } = "";
        /// <summary>
        /// Optional URL of the Azure Cognitive Services Speech endpoint for voice biometric enrollment/verification.
        /// Format: "https://&lt;region&gt;.api.cognitive.microsoft.com". Leave empty to skip voice biometric integration.
        /// </summary>
        public string AzureSpeakerRecognitionEndpoint { get; set; } = "";
        /// <summary>Azure Cognitive Services subscription key. Set via OASIS_AZURE_SPEECH_KEY environment variable.</summary>
        public string AzureSpeakerRecognitionKey { get; set; } = "";
        /// <summary>Vouches gifted to every new HerzID member on assignment (default 12, per the 369 Principle).</summary>
        public int NewMemberVouches { get; set; } = 12;
        /// <summary>Number of sequential ID digits (default 10, giving capacity for 9,999,999,999 members).</summary>
        public int SequentialDigits { get; set; } = 10;
        /// <summary>QEA seal symbols shown in the HerzID display string. The stored character is always alphanumeric; this maps it to the display glyph.</summary>
        public string QeaSealDisplayGlyph { get; set; } = "✦";
    }

    public class BiometricSettings
    {
        /// <summary>Master switch — when false all biometric endpoints return 404 and biometric checks are skipped.</summary>
        public bool Enabled { get; set; } = false;
        /// <summary>Enable voice biometric enrollment and verification via Azure Speaker Recognition.</summary>
        public bool VoiceEnabled { get; set; } = false;
        /// <summary>When true, biometric verification is required in addition to password on login.</summary>
        public bool RequireForLogin { get; set; } = false;
        /// <summary>
        /// When true, sensitive operations (e.g. wallet transfers, clearance changes) require biometric confirmation.
        /// </summary>
        public bool RequireForSensitiveOps { get; set; } = false;
        /// <summary>
        /// Azure Cognitive Services Speech endpoint.
        /// Format: "https://&lt;region&gt;.api.cognitive.microsoft.com"
        /// Set via OASIS_AZURE_SPEECH_ENDPOINT environment variable in production.
        /// </summary>
        public string AzureSpeakerRecognitionEndpoint { get; set; } = "";
        /// <summary>Azure Cognitive Services subscription key. Set via OASIS_AZURE_SPEECH_KEY environment variable.</summary>
        public string AzureSpeakerRecognitionKey { get; set; } = "";
        /// <summary>Minimum Azure Speaker Recognition score (0.0–1.0) to accept a voice verification (default 0.5).</summary>
        public double VoiceVerificationMinScore { get; set; } = 0.5;
    }

    public class RateLimitingSettings
    {
        /// <summary>When false, rate limiting is completely disabled regardless of other settings.</summary>
        public bool Enabled { get; set; } = true;
        /// <summary>Maximum requests allowed per IP within the sliding window.</summary>
        public int RequestsPerWindow { get; set; } = 100;
        /// <summary>Sliding window size in seconds.</summary>
        public int WindowSeconds { get; set; } = 60;
        /// <summary>Number of segments the window is divided into (higher = smoother limiting).</summary>
        public int WindowSegments { get; set; } = 6;
        /// <summary>Requests that exceed the limit are queued up to this depth; 0 = reject immediately with 429.</summary>
        public int QueueLimit { get; set; } = 0;
    }

    public class DIDChallengeStoreSettings
    {
        /// <summary>
        /// Which backing store to use for DID challenge nonces.
        /// "InMemory" (default) — single-node, zero dependencies.
        /// "Redis"    — multi-node; requires <see cref="RedisConnectionString"/>.
        /// </summary>
        public string Provider { get; set; } = "InMemory";

        /// <summary>StackExchange.Redis connection string, e.g. "localhost:6379" or "redis.myhost.com:6379,password=secret".</summary>
        public string RedisConnectionString { get; set; }

        /// <summary>Redis key prefix to namespace OASIS nonces. Defaults to "oasis:did:challenge:".</summary>
        public string RedisKeyPrefix { get; set; } = "oasis:did:challenge:";

        /// <summary>Nonce TTL in seconds. Defaults to 300 (5 minutes).</summary>
        public int NonceTtlSeconds { get; set; } = 300;
    }

    public class ErrorHandlingSettings
    {
        public bool ShowStackTrace { get; set; }
        public bool ThrowExceptionsOnErrors { get; set; }
        public bool ThrowExceptionsOnWarnings { get; set; }
        public bool LogAllErrors { get; set; }
        public bool LogAllWarnings { get; set; }

        /// <summary>
        /// An enum that specifies what to do when an error occurs. The options are: `AlwaysThrowExceptionOnError`, `OnlyThrowExceptionIfNoErrorHandlerSubscribedToOnErrorEvent` & `NeverThrowExceptions`). The default is `OnlyThrowExceptionIfNoErrorHandlerSubscribedToOnErrorEvent` meaning it will only throw an error if the `OnError` event has not been subscribed to. This delegates error handling to the caller. If no event has been subscribed then OASIS will throw an error. `AlwaysThrowExceptionOnError` will always throw an error even if the `OnError` event has been subscribed to. The `NeverThrowException` enum option will never throw an error even if the `OnError` event has not been subscribed to. Regardless of what enum is selected, the error will always be logged using whatever ILogProvider's have been injected into the constructor or set on the static Logging.LogProviders property.
        /// </summary>
        //public ErrorHandlingBehaviour ErrorHandlingBehaviour { get; set; } = ErrorHandlingBehaviour.OnlyThrowExceptionIfNoErrorHandlerSubscribedToOnErrorEvent;

        /// <summary>
        /// An enum that specifies what to do when an warning occurs. The options are: `AlwaysThrowExceptionOnWarning`, `OnlyThrowExceptionIfNoWarningHandlerSubscribedToOnWarningEvent` & `NeverThrowExceptions`). The default is `OnlyThrowExceptionIfNoWarningHandlerSubscribedToOnWarningEvent` meaning it will only throw an error if the `OnWarning` event has not been subscribed to. This delegates error handling to the caller. If no event has been subscribed then OASIS will throw an error. `AlwaysThrowExceptionOnWarning` will always throw an error even if the `OnWarning` event has been subscribed to. The `NeverThrowException` enum option will never throw an error even if the `OnWarning` event has not been subscribed to. Regardless of what enum is selected, the error will always be logged using whatever ILogProvider`s have been injected into the constructor or set on the static Logging.LogProviders property.
        /// </summary>
        //public WarningHandlingBehaviour WarningHandlingBehaviour { get; set; } = WarningHandlingBehaviour.OnlyThrowExceptionIfNoWarningHandlerSubscribedToOnWarningEvent;

        /// <summary>
        /// An enum that specifies what to do when an error occurs. The options are: `AlwaysThrowExceptionOnError`, `OnlyThrowExceptionIfNoErrorHandlerSubscribedToOnErrorEvent` & `NeverThrowExceptions`). The default is `OnlyThrowExceptionIfNoErrorHandlerSubscribedToOnErrorEvent` meaning it will only throw an error if the `OnError` event has not been subscribed to. This delegates error handling to the caller. If no event has been subscribed then OASIS will throw an error. `AlwaysThrowExceptionOnError` will always throw an error even if the `OnError` event has been subscribed to. The `NeverThrowException` enum option will never throw an error even if the `OnError` event has not been subscribed to. Regardless of what enum is selected, the error will always be logged using whatever ILogProvider's have been injected into the constructor or set on the static Logging.LogProviders property.
        /// </summary>
        public ErrorHandlingBehaviour ErrorHandlingBehaviour
        {
            get
            {
                return ErrorHandling.ErrorHandling.ErrorHandlingBehaviour;
            }
            set
            {
                ErrorHandling.ErrorHandling.ErrorHandlingBehaviour = value;
            }
        }

        /// <summary>
        /// An enum that specifies what to do when an warning occurs. The options are: `AlwaysThrowExceptionOnWarning`, `OnlyThrowExceptionIfNoWarningHandlerSubscribedToOnWarningEvent` & `NeverThrowExceptions`). The default is `OnlyThrowExceptionIfNoWarningHandlerSubscribedToOnWarningEvent` meaning it will only throw an error if the `OnWarning` event has not been subscribed to. This delegates error handling to the caller. If no event has been subscribed then OASIS will throw an error. `AlwaysThrowExceptionOnWarning` will always throw an error even if the `OnWarning` event has been subscribed to. The `NeverThrowException` enum option will never throw an error even if the `OnWarning` event has not been subscribed to. Regardless of what enum is selected, the error will always be logged using whatever ILogProvider`s have been injected into the constructor or set on the static Logging.LogProviders property.
        /// </summary>
        public WarningHandlingBehaviour WarningHandlingBehaviour
        {
            get
            {
                return ErrorHandling.ErrorHandling.WarningHandlingBehaviour;
            }
            set
            {
                ErrorHandling.ErrorHandling.WarningHandlingBehaviour = value;
            }
        }
    }

    public class LoggingSettings
    {
        public string LoggingFramework { get; set; } = "Default";

        /// <summary>
        /// If the LoggingFramework is set to anything other than 'Default' then you can set this flag to true to also log to the Default LogProvider below.
        /// </summary>
        public bool AlsoUseDefaultLogProvider { get; set; } = false;

        /// <summary>
        /// This passes through to the static LogConfig.FileLoggingMode property in [NextGenSoftware.Logging](https://www.nuget.org/packages/NextGenSoftware.Logging) package. It can be either `WarningsErrorsInfoAndDebug`, `WarningsErrorsAndInfo`, `WarningsAndErrors` or `ErrorsOnly`.
        /// </summary>
        public LoggingMode FileLoggingMode
        {
            get
            {
                return LogConfig.FileLoggingMode;
            }
            set
            {
                LogConfig.FileLoggingMode = value;
            }
        }

        /// <summary>
        /// This passes through to the static LogConfig.ConsoleLoggingMode property in [NextGenSoftware.Logging](https://www.nuget.org/packages/NextGenSoftware.Logging) package. It can be either `WarningsErrorsInfoAndDebug`, `WarningsErrorsAndInfo`, `WarningsAndErrors` or `ErrorsOnly`.
        /// </summary>
        public LoggingMode ConsoleLoggingMode
        {
            get
            {
                return LogConfig.ConsoleLoggingMode;
            }
            set
            {
                LogConfig.ConsoleLoggingMode = value;
            }
        }

        /// <summary>
        /// Set this to true (default) if you wish HoloNET to log to the console. NOTE: This is only relevant if the built-in DefaultLogger is used.
        /// </summary>
        public bool LogToConsole { get; set; } = true;

        /// <summary>
        /// Set this to true to enable coloured logs in the console. NOTE: This is only relevant if the built-in DefaultLogger is used.
        /// </summary>
        public bool ShowColouredLogs { get; set; } = true;

        /// <summary>
        /// The colour to use for `Debug` log entries to the console NOTE: This is only relevant if the built-in DefaultLogger is used.
        /// </summary>
        public ConsoleColor DebugColour { get; set; } = ConsoleColor.White;

        /// <summary>
        /// The colour to use for `Info` log entries to the console. NOTE: This is only relevant if the built-in DefaultLogger is used.
        /// </summary>
        public ConsoleColor InfoColour { get; set; } = ConsoleColor.Green;

        /// <summary>
        /// The colour to use for `Warning` log entries to the console. NOTE: This is only relevant if the built-in DefaultLogger is used.
        /// </summary>
        public ConsoleColor WarningColour { get; set; } = ConsoleColor.Yellow;

        /// <summary>
        /// The colour to use for `Error` log entries to the console. NOTE: This is only relevant if the built-in DefaultLogger is used.
        /// </summary>
        public ConsoleColor ErrorColour { get; set; } = ConsoleColor.Red;

        /// <summary>
        /// Set this to true (default) if you wish HoloNET to log a log file. NOTE: This is only relevant if the built-in DefaultLogger is used.
        /// </summary>
        public bool LogToFile { get; set; } = true;

        /// <summary>
        /// The logging path (will defualt to AppData\Roaming\NextGenSoftware\OASIS\Logs). NOTE: This is only relevant if the built-in DefaultLogger is used.
        /// </summary>
        public string LogPath { get; set; } = $"{Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData)}\\NextGenSoftware\\OASIS\\Logs";

        /// <summary>
        /// The log file name (default is OASIS.log). NOTE: This is only relevant if the built-in DefaultLogger is used.
        /// </summary>
        public string LogFileName { get; set; } = "OASIS.log";

        /// <summary>
        /// This is the max file size the log file can be (in bytes) before it creates a new file. The default is 1000000 bytes (1 MB).
        /// </summary>
        public int MaxLogFileSize { get; set; } = 1000000;

        /// <summary>
        /// The number of attempts to attempt to log to the file if the first attempt fails. NOTE: This is only relevant if the built-in DefaultLogger is used.
        /// </summary>
        public int NumberOfRetriesToLogToFile { get; set; } = 3;

        /// <summary>
        /// The amount of time to wait in seconds between each attempt to log to the file. NOTE: This is only relevant if the built-in DefaultLogger is used.
        /// </summary>
        public int RetryLoggingToFileEverySeconds { get; set; } = 1;

        /// <summary>
        /// Set this to true to add additional space after the end of each log entry. NOTE: This is only relevant if the built-in DefaultLogger is used.
        /// </summary>
        public bool InsertExtraNewLineAfterLogMessage { get; set; } = false;

        /// <summary>
        /// The amount of space to indent the log message by. NOTE: This is only relevant if the built-in DefaultLogger is used.
        /// </summary>
        public int IndentLogMessagesBy { get; set; } = 1;
    }

    public class EncryptionSettings
    {
        public bool BCryptEncryptionEnabled { get; set; }
        public bool Rijndael256EncryptionEnabled { get; set; }
        public string Rijndael256Key { get; set; }
        /// <summary>Enables AES-256-GCM post-quantum symmetric encryption as the outermost password layer.</summary>
        public bool QuantumEncryptionEnabled { get; set; }
        /// <summary>Passphrase used to derive the AES-256-GCM key for the quantum encryption layer. Generate a long random string.</summary>
        public string QuantumEncryptionKey { get; set; }
        /// <summary>
        /// Extra MetaData keys that must remain in plain text so they can be used in
        /// LoadHolonsByMetaData queries. Add any [CustomOASISProperty] key names or
        /// application-level MetaData keys your app queries on. The built-in system
        /// keys (CreatedByAvatarId, Active, HolonType, _versionStamp, data) are always
        /// exempt and do not need to be listed here.
        /// </summary>
        public List<string> AdditionalQueryableKeys { get; set; } = new List<string>();
    }
}
