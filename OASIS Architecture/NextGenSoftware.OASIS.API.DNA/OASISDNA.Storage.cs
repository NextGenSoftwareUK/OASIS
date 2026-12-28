using System;
using System.Collections.Generic;
using NextGenSoftware.ErrorHandling;
using NextGenSoftware.Logging;
using NextGenSoftware.OASIS.API.Core.Configuration;

namespace NextGenSoftware.OASIS.API.DNA
{
    public class StorageProviderSettings
    {
        //public bool LogSwitchingProvidersToConsole { get; set; } = true;
        //public bool LogSwitchingProvidersToFile { get; set; } = true;
        public bool LogSwitchingProviders { get; set; } = true;
        public int ProviderMethodCallTimeOutSeconds { get; set; } = 10;
        /// <summary>Seconds a sign-in may wait for the login scope and for its avatar lookup before it fails fast, so one slow provider cannot hang or queue every login.</summary>
        public int AvatarLoginTimeoutSeconds { get; set; } = 10;
        public int ActivateProviderTimeOutSeconds { get; set; } = 10;
        public int DectivateProviderTimeOutSeconds { get; set; } = 10;
        public bool AutoReplicationEnabled { get; set; }
        public bool AutoFailOverEnabled { get; set; }
        //public bool AutoFailOverEnabledForAvatarLogin { get; set; }
        //public bool AutoFailOverEnabledForCheckIfEmailAlreadyInUse { get; set; }
        //public bool AutoFailOverEnabledForCheckIfUsernameAlreadyInUse { get; set; }
        public bool AutoLoadBalanceEnabled { get; set; }
        public int AutoLoadBalanceReadPollIntervalMins { get; set; }
        public int AutoLoadBalanceWritePollIntervalMins { get; set; }
        public string AutoReplicationProviders { get; set; }
        public string AutoLoadBalanceProviders { get; set; }
        public string AutoFailOverProviders { get; set; }
        public string AutoFailOverProvidersForAvatarLogin { get; set; }
        public string AutoFailOverProvidersForCheckIfEmailAlreadyInUse { get; set; }
        public string AutoFailOverProvidersForCheckIfUsernameAlreadyInUse { get; set; }
        public string AutoFailOverProvidersForCheckIfOASISSystemAccountExists { get; set; }
        /// <summary>When true, <see cref="AutoFailOverLocalProviders"/> is used by native/offline-first hosts to walk local-capable storage providers (e.g. SQLite, MongoDB, LocalFile, HoloOASIS) without treating remote APIs as the next hop.</summary>
        public bool AutoFailOverLocalProvidersEnabled { get; set; }
        /// <summary>Comma-separated <see cref="NextGenSoftware.OASIS.API.Core.Enums.ProviderType"/> names tried in order when switching to offline-first / local storage failover (HyperDrive native path).</summary>
        public string AutoFailOverLocalProviders { get; set; }
        public string OASISProviderBootType { get; set; }
        public AzureOASISProviderSettings AzureCosmosDBOASIS { get; set; }
        public AWSOASISProviderSettings AWSOASIS { get; set; }
        public AWSOASISProviderSettings DynamoDBOASIS { get; set; }
        public AWSS3OASISSettings AWSS3OASIS { get; set; }
        public AzureStorageOASISProviderSettings AzureStorageOASIS { get; set; }
        public HoloOASISProviderSettings HoloOASIS { get; set; }
        public MongoDBOASISProviderSettings MongoDBOASIS { get; set; }
        public EOSIOASISProviderSettings EOSIOOASIS { get; set; }
        public TelosOASISProviderSettings TelosOASIS { get; set; }
        public SEEDSOASISProviderSettings SEEDSOASIS { get; set; }
        public ThreeFoldOASISProviderSettings ThreeFoldOASIS { get; set; }
        public EthereumOASISProviderSettings EthereumOASIS { get; set; }
        public ArbitrumOASISProviderSettings ArbitrumOASIS { get; set; }
        public RootstockOASISProviderSettings RootstockOASIS { get; set; }
        public PolygonOASISProviderSettings PolygonOASIS { get; set; }
        public ProviderSettingsBase PocketBaseOASIS { get; set; }
        public ProviderSettingsBase TursoOASIS { get; set; }
        public ProviderSettingsBase SQLServerDBOASIS { get; set; }
        public SQLLiteDBOASISSettings SQLLiteDBOASIS { get; set; }
        public OracleDBOASISSettings OracleDBOASIS { get; set; }
        public OracleObjectStorageOASISSettings OracleObjectStorageOASIS { get; set; }
        public IPFSOASISSettings IPFSOASIS { get; set; }
        public Neo4jOASISSettings Neo4jOASIS { get; set; }
        public SolanaOASISSettings SolanaOASIS { get; set; }
        public CargoOASISSettings CargoOASIS { get; set; }
        public LocalFileOASISSettings LocalFileOASIS { get; set; }
        public PinataOASISSettings PinataOASIS { get; set; }
        public ArweaveOASISSettings ArweaveOASIS { get; set; }

        // Missing Blockchain Providers
        public AlgorandOASISProviderSettings AlgorandOASIS { get; set; }
        public BitcoinOASISProviderSettings BitcoinOASIS { get; set; }
        public CardanoOASISProviderSettings CardanoOASIS { get; set; }
        public PolkadotOASISProviderSettings PolkadotOASIS { get; set; }
        public BNBChainOASISProviderSettings BNBChainOASIS { get; set; }
        public FantomOASISProviderSettings FantomOASIS { get; set; }
        public OptimismOASISProviderSettings OptimismOASIS { get; set; }
        public ChainLinkOASISProviderSettings ChainLinkOASIS { get; set; }
        public ElrondOASISProviderSettings ElrondOASIS { get; set; }
        public AptosOASISProviderSettings AptosOASIS { get; set; }
        public TRONOASISProviderSettings TRONOASIS { get; set; }
        public HashgraphOASISProviderSettings HashgraphOASIS { get; set; }
        public AvalancheOASISProviderSettings AvalancheOASIS { get; set; }
        public CosmosBlockChainOASISProviderSettings CosmosBlockChainOASIS { get; set; }
        public NEAROASISProviderSettings NEAROASIS { get; set; }
        public BaseOASISProviderSettings BaseOASIS { get; set; }
        public ZkSyncOASISProviderSettings ZkSyncOASIS { get; set; }
        public LineaOASISProviderSettings LineaOASIS { get; set; }
        public ScrollOASISProviderSettings ScrollOASIS { get; set; }
        public XRPLOASISProviderSettings XRPLOASIS { get; set; }
        public SuiOASISProviderSettings SuiOASIS { get; set; }
        public MoralisOASISProviderSettings MoralisOASIS { get; set; }
        public AztecOASISProviderSettings AztecOASIS { get; set; }

        // Network Providers
        public SolidOASISProviderSettings SOLIDOASIS { get; set; }
        public ActivityPubOASISProviderSettings ActivityPubOASIS { get; set; }
        public GoogleCloudOASISProviderSettings GoogleCloudOASIS { get; set; }
        public BlockscoutOASISProviderSettings BlockscoutOASIS { get; set; }
    }

    public class BlockscoutOASISProviderSettings : ProviderSettingsBase
    {
        /// <summary>Blockscout REST v2 base URL. The number after the host is the chain id (1 is Ethereum mainnet).</summary>
        public string BaseUrl { get; set; } = "https://api.blockscout.com/1/api/v2";
        /// <summary>Blockscout API key (starts proapi_), free from https://dev.blockscout.com. Required for api.blockscout.com. Secret.</summary>
        public string ApiKey { get; set; } = "";
    }

    public class AWSOASISProviderSettings : ProviderSettingsBase
    {
        public bool IsVersionControlEnabled { get; set; }
        public string Region { get; set; } = "us-east-1";
        public string AccessKey { get; set; }
        public string SecretKey { get; set; }
        public string SessionToken { get; set; }
        public bool UseDefaultCredentials { get; set; }
        public string ServiceUrl { get; set; }
    }

    public class AzureStorageOASISProviderSettings : ProviderSettingsBase
    {
        public bool IsVersionControlEnabled { get; set; }
        public string HolonContainer { get; set; } = "oasis-holons";
        public string AvatarContainer { get; set; } = "oasis-avatars";
        public string AvatarDetailContainer { get; set; } = "oasis-avatar-details";
    }

    public class EmailSettings
    {
        public string EmailFrom { get; set; }
        public string SmtpHost { get; set; }
        public int SmtpPort { get; set; }
        public string SmtpUser { get; set; }
        public string SmtpPass { get; set; }
        public string ResendKey { get; set; }
        public bool DisableAllEmails { get; set; } //This overrides the SendVerificationEmail setting below. MAKE SURE THIS IS FALSE FOR LIVE!
        public bool SendVerificationEmail { get; set; }
        public string OASISWebSiteURL { get; set; }

        /// <summary>The reset pages a caller-supplied password-reset return address may name: the OASIS portals and approved partner
        /// apps that keep their own reset page. Each entry is an exact https URL (scheme, host and path); a return address is
        /// accepted only when its host (case-insensitive) and path (exact) equal an entry's, with no user info, port, query or
        /// fragment. A host-only entry (no scheme, for example PIPER until its reset page is known) still accepts any path on that
        /// host. Without a return address the link goes to OASISWebSiteURL/reset-password.html.</summary>
        // Replaced, not appended: a configured list is the whole list.
        [Newtonsoft.Json.JsonProperty(ObjectCreationHandling = Newtonsoft.Json.ObjectCreationHandling.Replace)]
        public List<string> PasswordResetReturnHosts { get; set; } = new List<string>
        {
            "https://oportal.oasisomniverse.one/reset-password.html", "https://portal.oasisomniverse.one/reset-password.html", "piper.oasisomniverse.one"
        };
    }

    public class ProviderSettingsBase : IHostedProviderSettings
    {
        public string ConnectionString { get; set; }
        /// <summary>How this node reaches the provider. External (default) uses the settings as they are.</summary>
        public ProviderConnectionMode ConnectionMode { get; set; } = ProviderConnectionMode.External;
        /// <summary>Address used when ConnectionMode is Local.</summary>
        public string LocalAddress { get; set; } = "";
    }

    public class OracleDBOASISSettings : ProviderSettingsBase
    {
        public bool IsVersionControlEnabled { get; set; }
    }

    public class PinataOASISSettings : ProviderSettingsBase
    {
        public string ConnectionString { get; set; }
    }

    public class ArweaveOASISSettings : ProviderSettingsBase
    {
        // ConnectionString format: "wallet=/path/to/wallet.json&gateway=https://arweave.net"
        // Or with embedded JWK:   "walletjson=<base64>&gateway=https://arweave.net"
    }

    public class CargoOASISSettings : ProviderSettingsBase
    {
        public string SingingMessage { get; set; }
        public string PrivateKey { get; set; }
        public string HostUrl { get; set; }
    }

    public class SolanaOASISSettings : ProviderSettingsBase
    {
        public string WalletMnemonicWords { get; set; }
        public string PrivateKey { get; set; }
        public string PublicKey { get; set; }
        /// <summary>Comma-separated program addresses whose accounts native data import may read.</summary>
        public string NativeImportPrograms { get; set; }
        /// <summary>RPC endpoint that serves the Metaplex DAS API, used to load compressed NFTs.</summary>
        public string DasRpcUrl { get; set; } = "";
        /// <summary>Bubblegum v2 Merkle tree compressed NFTs are minted into. Empty: compression is not set up.</summary>
        public string MerkleTree { get; set; } = "";
        /// <summary>Tree used once <see cref="MerkleTree"/> is full.</summary>
        public string NextMerkleTree { get; set; } = "";
        /// <summary>MPL-Core collection (with the BubblegumV2 plugin) compressed NFTs belong to.</summary>
        public string CoreCollection { get; set; } = "";
        /// <summary>Priority fee of a compressed mint, in micro-lamports per compute unit. 0 adds none.</summary>
        public ulong PriorityFeeMicroLamports { get; set; } = 10000;
    }

    //public class HoloOASISProviderSettings : ProviderSettingsBase
    public class HoloOASISProviderSettings : IHostedProviderSettings
    {
        /// <summary>How this node reaches the provider. External (default) uses the settings as they are.</summary>
        public ProviderConnectionMode ConnectionMode { get; set; } = ProviderConnectionMode.External;
        /// <summary>Address used when ConnectionMode is Local.</summary>
        public string LocalAddress { get; set; } = "";
        //public HolochainVersion HolochainVersion { get; set; }
        //public string HolochainVersion { get; set; }
        public bool UseLocalNode { get; set; }
        public bool UseHoloNetwork { get; set; }
        public string HoloNetworkURI { get; set; }
        public string LocalNodeURI {  get; set; }
        public bool HoloNETORMUseReflection { get; set; }
        /// <summary>Network of a conductor an OASIS host starts itself. "Offline" (default): bootstrap and relay on the same computer only.
        /// "Public": Holochain's public servers, so it can reach other peers. Conductors you run yourself are not affected.</summary>
        public string HostedConductorNetwork { get; set; } = "Offline";

        // Rust DNA Template Configuration (moved from STARDNA). Paths use forward slashes for cross-platform; .NET Path.Combine normalizes.
        /// <summary>Legacy name of STARBasePath, still present in the deployed Railway DNA. Not read by code; set STARBasePath instead.</summary>
        public string BaseSTARPath { get; set; } = "";
        public string STARBasePath { get; set; } = ""; // Base path for STAR/Rust templates. Blank = resolve at runtime (e.g. same folder as app); then Rust paths below are relative to this or absolute.
        public string RustDNARSMTemplateFolder { get; set; } = "DNATemplates/RustDNATemplates/RSM";  // Rust DNA Templates that hAPPs are built from (relative to STARBasePath).
        public string RustTemplateLib { get; set; } = "core/lib.rs"; // relative to RustDNARSMTemplateFolder above.
        public string RustTemplateHolon { get; set; } = "core/holon.rs"; // relative to RustDNARSMTemplateFolder above.
        public string RustTemplateValidation { get; set; } = "core/validation.rs"; // relative to RustDNARSMTemplateFolder above.
        public string RustTemplateCreate { get; set; } = "crud/create.rs"; // relative to RustDNARSMTemplateFolder above.
        public string RustTemplateRead { get; set; } = "crud/read.rs";  // relative to RustDNARSMTemplateFolder above.
        public string RustTemplateUpdate { get; set; } = "crud/update.rs"; // relative to RustDNARSMTemplateFolder above.
        public string RustTemplateDelete { get; set; } = "crud/delete.rs"; // relative to RustDNARSMTemplateFolder above.
        public string RustTemplateList { get; set; } = "crud/list.rs"; // relative to RustDNARSMTemplateFolder above.
        public string RustTemplateInt { get; set; } = "types/int.rs"; // relative to RustDNARSMTemplateFolder above.
        public string RustTemplateString { get; set; } = "types/string.rs"; // relative to RustDNARSMTemplateFolder above.
        public string RustTemplateBool { get; set; } = "types/bool.rs"; // relative to RustDNARSMTemplateFolder above.

        // Holochain 0.7.0 / 0.7.1 hApp templates (what STAR generates hApps from now; the RSM templates above are for the old hdk 0.0.50).
        public string RustDNAHolochain07TemplateFolder { get; set; } = "DNATemplates/RustDNATemplates/Holochain07"; // relative to STARBasePath; see its README.txt for the placeholders.
        public string HolochainVersion { get; set; } = "0.7.1"; // Holochain version generated hApps target: "0.7.1" or "0.7.0".
    }

    public class MongoDBOASISProviderSettings : ProviderSettingsBase
    {
        public string DBName { get; set; }
        /// <summary>Database on the same deployment holding other applications' data for native import; must differ from DBName.</summary>
        public string NativeImportDBName { get; set; }
    }

    public class EOSIOASISProviderSettings : ProviderSettingsBase
    {
        public string AccountName { get; set; }
        public string AccountPrivateKey { get; set; }
        public string ChainId { get; set; }
    }


    public class SEEDSOASISProviderSettings : ProviderSettingsBase
    {
    }

    public class ThreeFoldOASISProviderSettings : ProviderSettingsBase
    {

    }

    public class EthereumOASISProviderSettings : ProviderSettingsBase
    {
        public bool IsVersionControlEnabled { get; set; }
        public string ChainPrivateKey { get; set; }
        public long ChainId { get; set; }
        public string ContractAddress { get; set; }
        public string TokenEscrowContractAddress { get; set; }
    }

    public class ArbitrumOASISProviderSettings : ProviderSettingsBase
    {
        public bool IsVersionControlEnabled { get; set; }
        public string ChainPrivateKey { get; set; }
        public long ChainId { get; set; }
        public string ContractAddress { get; set; }
        public string TokenEscrowContractAddress { get; set; }
    }

    public class PolygonOASISProviderSettings : ProviderSettingsBase
    {
        public bool IsVersionControlEnabled { get; set; }
        public string ChainPrivateKey { get; set; }
        public long ChainId { get; set; } = 137;
        public string ContractAddress { get; set; }
        public string TokenEscrowContractAddress { get; set; }
        public string Abi { get; set; }
    }

    public class RootstockOASISProviderSettings : ProviderSettingsBase
    {
        public long ChainId { get; set; } = 30;
        public string ChainPrivateKey { get; set; }
        public string ContractAddress { get; set; }
        public string Abi { get; set; }
    }

    public class SQLLiteDBOASISSettings : ProviderSettingsBase
    {
        /// <summary>SQLite database (another application's file) to read for native import; must not be the OASIS database.</summary>
        public string NativeImportConnectionString { get; set; }
    }

    public class IPFSOASISSettings : ProviderSettingsBase
    {
        public string LookUpIPFSAddress { get; set; }
        /// <summary>Durable file that holds the current catalogue root CID. When set, it is authoritative over
        /// <see cref="LookUpIPFSAddress"/> (which then only seeds a store whose pointer file does not exist yet) and every
        /// catalogue publication writes it atomically. Set it on hosts whose DNA file is regenerated at boot (Railway writes
        /// OASIS_DNA_JSON to /app/OASIS_DNA.json on every start), e.g. /data/IPFS/catalogue-root. Empty keeps the root in the
        /// DNA file, which must then be durable.</summary>
        public string CatalogueRootPointerPath { get; set; }
        /// <summary>Explicitly enroll bounded CID membership over the configured authenticated catalogue.</summary>
        public bool EnableCqlCidKeySets { get; set; }
        /// <summary>Comma-separated /ipfs/&lt;cid&gt; or /ipns/&lt;name&gt; directories native data import may read.</summary>
        public string NativeImportPaths { get; set; }
    }

    public class Neo4jOASISSettings : ProviderSettingsBase
    {
        public string Username { get; set; }
        public string Password { get; set; }
        /// <summary>Comma-separated node labels other applications own that native import may read. Nothing else is exposed.</summary>
        public string NativeImportLabels { get; set; }
    }

    public class LocalFileOASISSettings : IHostedProviderSettings
    {
        /// <summary>How this node reaches the provider. External (default) uses the settings as they are.</summary>
        public ProviderConnectionMode ConnectionMode { get; set; } = ProviderConnectionMode.External;
        /// <summary>Address used when ConnectionMode is Local.</summary>
        public string LocalAddress { get; set; } = "";
        public string FilePath { get; set; }
        public string StorageDirectory { get; set; }
    }

    public class AzureOASISProviderSettings : IHostedProviderSettings
    {
        /// <summary>How this node reaches the provider. External (default) uses the settings as they are.</summary>
        public ProviderConnectionMode ConnectionMode { get; set; } = ProviderConnectionMode.External;
        /// <summary>Address used when ConnectionMode is Local.</summary>
        public string LocalAddress { get; set; } = "";
        /// <summary>Retain record versions in the same Cosmos item. Existing archives remain retained when disabled.</summary>
        public bool IsVersionControlEnabled { get; set; }
        public string ServiceEndpoint { get; set; }
        public string AuthKey { get; set; }
        public string DBName { get; set; }
        public string CollectionNames { get; set; }
        /// <summary>Database other applications own, which native data import may read (Cosmos only).</summary>
        public string NativeImportDatabaseName { get; set; }
        /// <summary>Comma-separated containers in <see cref="NativeImportDatabaseName"/> native import may read (Cosmos only).</summary>
        public string NativeImportContainers { get; set; }
    }

    // Enhanced HyperDrive Configuration Classes
    public class ReplicationRulesConfig
    {
        public string Mode { get; set; } = "Auto";
        public bool IsEnabled { get; set; } = true;
        public int MaxReplicationsPerMonth { get; set; } = 1000;
        public decimal CostThreshold { get; set; } = 10.00m;
        public bool FreeProvidersOnly { get; set; } = true;
        public decimal GasFeeThreshold { get; set; } = 0.01m;
        public List<ReplicationTriggerConfig> ReplicationTriggers { get; set; } = new List<ReplicationTriggerConfig>();
        public List<ProviderReplicationRuleConfig> ProviderRules { get; set; } = new List<ProviderReplicationRuleConfig>();
        public List<DataTypeReplicationRuleConfig> DataTypeRules { get; set; } = new List<DataTypeReplicationRuleConfig>();
        public List<ScheduleRuleConfig> ScheduleRules { get; set; } = new List<ScheduleRuleConfig>();
        public CostOptimizationRuleConfig CostOptimization { get; set; } = new CostOptimizationRuleConfig();
        public IntelligentSelectionRuleConfig IntelligentSelection { get; set; } = new IntelligentSelectionRuleConfig();
    }

    public class FailoverRulesConfig
    {
        public string Mode { get; set; } = "Auto";
        public bool IsEnabled { get; set; } = true;
        public int MaxFailoversPerMonth { get; set; } = 100;
        public decimal CostThreshold { get; set; } = 5.00m;
        public bool FreeProvidersOnly { get; set; } = true;
        public decimal GasFeeThreshold { get; set; } = 0.01m;
        public List<FailoverTriggerConfig> FailoverTriggers { get; set; } = new List<FailoverTriggerConfig>();
        public List<ProviderFailoverRuleConfig> ProviderRules { get; set; } = new List<ProviderFailoverRuleConfig>();
        public IntelligentSelectionRuleConfig IntelligentSelection { get; set; } = new IntelligentSelectionRuleConfig();
        public List<EscalationRuleConfig> EscalationRules { get; set; } = new List<EscalationRuleConfig>();
    }

    /// <summary>NFTs one avatar may mint in a UTC month. NFTs and GeoNFTs share a number; nothing rolls over.</summary>
    public class MonthlyMintLimit
    {
        public int Normal { get; set; }
        public int Compressed { get; set; }
    }

    /// <summary>What a Founder holder gets on top of the plan they pay for.</summary>
    public class FounderGrant
    {
        public int ExtraNormal { get; set; }
        public int ExtraCompressed { get; set; }
        /// <summary>The plan whose limits the holder has free for life, or null for none.</summary>
        public string FreePlan { get; set; }
        /// <summary>Replaces the free plan's normal limit. Never applies to a plan the holder pays for.</summary>
        public int? FreePlanNormal { get; set; }
        /// <summary>Replaces the free plan's compressed limit. Never applies to a plan the holder pays for.</summary>
        public int? FreePlanCompressed { get; set; }
        /// <summary>Monthly API requests, AI budget and storage of the free plan; null leaves the plan's own.</summary>
        public int? FreePlanRequests { get; set; }
        public decimal? FreePlanAiBudgetUsd { get; set; }
        public int? FreePlanStorageGB { get; set; }
    }

    public class FounderGrantsConfig
    {
        /// <summary>Off until compressed minting works: holders were promised monthly NFTs that only compressed minting can give.</summary>
        public bool Enabled { get; set; } = false;
        /// <summary>The secret the Founders shop sends, as X-OASIS-Shop-Key, when it records a sale. At least 32 bytes; empty refuses every sale.</summary>
        public string ShopKey { get; set; } = "";
        public FounderGrant Genesis { get; set; } = new FounderGrant
        {
            FreePlan = "gold", FreePlanNormal = 0, FreePlanCompressed = 750,
            FreePlanRequests = 3000000, FreePlanAiBudgetUsd = 1m, FreePlanStorageGB = 10
        };
        public FounderGrant CoreBuilder { get; set; } = new FounderGrant { ExtraCompressed = 250 };
        public FounderGrant EarlySupporter { get; set; } = new FounderGrant { ExtraCompressed = 50 };
    }

    /// <summary>Monthly mint limits by active paid plan.</summary>
    public class MintLimitsConfig
    {
        public MonthlyMintLimit Free { get; set; } = new MonthlyMintLimit();
        public MonthlyMintLimit Bronze { get; set; } = new MonthlyMintLimit { Normal = 2, Compressed = 50 };
        public MonthlyMintLimit Silver { get; set; } = new MonthlyMintLimit { Normal = 7, Compressed = 250 };
        public MonthlyMintLimit Gold { get; set; } = new MonthlyMintLimit { Normal = 22, Compressed = 1000 };
        /// <summary>Per contract: nothing until a number is entered.</summary>
        public MonthlyMintLimit Enterprise { get; set; } = new MonthlyMintLimit();
        public FounderGrantsConfig Founders { get; set; } = new FounderGrantsConfig();
    }

    public class SubscriptionConfig
    {
        /// <summary>Monthly mint limits per plan.</summary>
        public MintLimitsConfig MintLimits { get; set; } = new MintLimitsConfig();
        /// <summary>
        /// Enables the legacy process-local HyperDrive quota counter. Disabled by default because this counter
        /// has no authenticated subscription identity; hosted runtimes must enforce quotas through the
        /// authoritative subscription service instead of sharing one process-wide allowance.
        /// </summary>
        public bool EnforceLocalQuota { get; set; } = false;
        public string PlanType { get; set; } = "Free";
        public int MaxReplicationsPerMonth { get; set; } = 100;
        public int MaxFailoversPerMonth { get; set; } = 10;
        /// <summary>Real, configurable per-month cap for general (non-replication, non-failover) requests, used by OASISHyperDrive.GetQuotaLimit's "Requests" operation type - previously hardcoded to a fixed 1000 with no DNA-configurable field to back it.</summary>
        public int MaxRequestsPerMonth { get; set; } = 1000;
        public int MaxStorageGB { get; set; } = 1;
        public bool PayAsYouGoEnabled { get; set; } = false;
        public decimal CostPerReplication { get; set; } = 0.01m;
        public decimal CostPerFailover { get; set; } = 0.05m;
        public decimal CostPerGB { get; set; } = 0.10m;
        public string Currency { get; set; } = "USD";
        public string BillingCycle { get; set; } = "Monthly";
        public List<UsageAlertConfig> UsageAlerts { get; set; } = new List<UsageAlertConfig>();
        public List<QuotaNotificationConfig> QuotaNotifications { get; set; } = new List<QuotaNotificationConfig>();
        // Payment provider config for this subscription tier
        public StripeSettings Stripe { get; set; } = new StripeSettings();
        /// <summary>
        /// Web origins (scheme, host and optional port, no path) that Stripe may send a subscriber back to after checkout or the billing portal.
        /// Return URLs on any other origin are refused, so the OASIS-branded Stripe pages cannot redirect to an arbitrary site.
        /// Deployments may override the list with the STRIPE_RETURN_ORIGINS setting (comma separated).
        /// </summary>
        // Replaced, not appended: a configured list is the whole list, so a deployment can leave out any default.
        [Newtonsoft.Json.JsonProperty(ObjectCreationHandling = Newtonsoft.Json.ObjectCreationHandling.Replace)]
        public List<string> AllowedReturnOrigins { get; set; } = new List<string>
        {
            "https://oasisomniverse.one", "https://www.oasisomniverse.one", "https://web4.oasisomniverse.one",
            "https://sandbox.oasisomniverse.one", "https://oportal.oasisomniverse.one", "https://oasisweb4.one"
        };
        /// <summary>What happens to a usage reservation whose provider outcome is still unknown.</summary>
        public PlatformExposureConfig PlatformExposure { get; set; } = new PlatformExposureConfig();
    }

    /// <summary>
    /// A reservation whose provider outcome stays unknown leaves the user's budget and grant and becomes a
    /// platform-exposure record. It is never recorded as zero cost, and later evidence still settles it.
    /// </summary>
    public class PlatformExposureConfig
    {
        /// <summary>Hours after the execution lease expired before the hold moves to the platform.</summary>
        public int UnknownOutcomeHoldHours { get; set; } = 24;
        /// <summary>Most that can move per user per month, as a percentage of the plan's monthly AI budget. Above it the hold stays and is flagged for an administrator.</summary>
        public decimal MonthlyUserCapPercentOfAiBudget { get; set; } = 25m;
        /// <summary>The cap for plans with no monthly AI budget (Enterprise: a budget of 0 means unlimited, so a percentage cannot size it).</summary>
        public decimal UnlimitedPlanMonthlyUserCapUsd { get; set; } = 50m;
        /// <summary>A warning is logged when one month's total platform exposure passes this.</summary>
        public decimal MonthlyAlertThresholdUsd { get; set; } = 100m;
        /// <summary>False: holds authorized before this policy first ran are only reported (dry run), never changed.</summary>
        public bool ApplyToExistingHolds { get; set; } = false;
    }

    // StripeSettings defined in OASISDNA.Payments.cs

    public class DataPermissionsConfig
    {
        public AvatarPermissionsConfig AvatarPermissions { get; set; } = new AvatarPermissionsConfig();
        public HolonPermissionsConfig HolonPermissions { get; set; } = new HolonPermissionsConfig();
        public ProviderPermissionsConfig ProviderPermissions { get; set; } = new ProviderPermissionsConfig();
        public FieldLevelPermissionsConfig FieldLevelPermissions { get; set; } = new FieldLevelPermissionsConfig();
        public AccessControlConfig AccessControl { get; set; } = new AccessControlConfig();
    }

    public class IntelligentModeConfig
    {
        public bool IsEnabled { get; set; } = true;
        public bool AutoOptimization { get; set; } = true;
        public bool CostAwareness { get; set; } = true;
        public bool PerformanceOptimization { get; set; } = true;
        public bool SecurityOptimization { get; set; } = true;
        public bool LearningEnabled { get; set; } = true;
        public string AdaptationSpeed { get; set; } = "Medium";
        public List<OptimizationGoalConfig> OptimizationGoals { get; set; } = new List<OptimizationGoalConfig>();
    }

    // Supporting configuration classes
    public class ReplicationTriggerConfig
    {
        public string Id { get; set; }
        public string Name { get; set; }
        public ReplicationConditionConfig Condition { get; set; }
        public string Priority { get; set; } = "Medium";
        public bool IsEnabled { get; set; } = true;
        public ReplicationActionConfig Action { get; set; }
    }

    public class ReplicationConditionConfig
    {
        public string Type { get; set; }
        public string Operator { get; set; }
        public object Value { get; set; }
        public string Field { get; set; }
        public string ProviderType { get; set; }
        public TimeWindowConfig TimeWindow { get; set; }
    }

    public class ReplicationActionConfig
    {
        public string Type { get; set; }
        public List<string> TargetProviders { get; set; } = new List<string>();
        public List<string> DataTypes { get; set; } = new List<string>();
        public DataPermissionsConfig Permissions { get; set; }
        public decimal CostLimit { get; set; }
        public ScheduleConfig Schedule { get; set; }
    }

    public class ProviderReplicationRuleConfig
    {
        public string ProviderType { get; set; }
        public bool IsEnabled { get; set; } = true;
        public int Priority { get; set; } = 1;
        public decimal CostLimit { get; set; }
        public decimal GasFeeLimit { get; set; }
        public List<string> DataTypes { get; set; } = new List<string>();
        public DataPermissionsConfig Permissions { get; set; }
        public List<ReplicationConditionConfig> Conditions { get; set; } = new List<ReplicationConditionConfig>();
        public ScheduleConfig Schedule { get; set; }
    }

    public class DataTypeReplicationRuleConfig
    {
        public string DataType { get; set; }
        public bool IsEnabled { get; set; } = true;
        public List<string> RequiredProviders { get; set; } = new List<string>();
        public List<string> OptionalProviders { get; set; } = new List<string>();
        public DataPermissionsConfig Permissions { get; set; }
        public decimal CostLimit { get; set; }
        public ScheduleConfig Schedule { get; set; }
    }

    public class ScheduleRuleConfig
    {
        public string Name { get; set; }
        public bool IsEnabled { get; set; } = true;
        public ScheduleConfig Schedule { get; set; }
        public List<string> DataTypes { get; set; } = new List<string>();
        public List<string> Providers { get; set; } = new List<string>();
        public DataPermissionsConfig Permissions { get; set; }
    }

    public class CostOptimizationRuleConfig
    {
        public bool IsEnabled { get; set; } = true;
        public decimal MaxCostPerReplication { get; set; } = 0.01m;
        public decimal MaxCostPerMonth { get; set; } = 10.00m;
        public List<string> PreferredFreeProviders { get; set; } = new List<string>();
        public bool AvoidHighGasProviders { get; set; } = true;
        public decimal GasFeeThreshold { get; set; } = 0.01m;
        public decimal CostAlertThreshold { get; set; } = 5.00m;
    }

    public class IntelligentSelectionRuleConfig
    {
        public bool IsEnabled { get; set; } = true;
        public string Algorithm { get; set; } = "Intelligent";
        public SelectionWeightsConfig Weights { get; set; } = new SelectionWeightsConfig();
        public bool LearningEnabled { get; set; } = true;
        public string AdaptationSpeed { get; set; } = "Medium";
        public List<OptimizationGoalConfig> OptimizationGoals { get; set; } = new List<OptimizationGoalConfig>();
    }

    public class FailoverTriggerConfig
    {
        public string Id { get; set; }
        public string Name { get; set; }
        public FailoverConditionConfig Condition { get; set; }
        public string Priority { get; set; } = "Medium";
        public bool IsEnabled { get; set; } = true;
        public FailoverActionConfig Action { get; set; }
    }

    public class FailoverConditionConfig
    {
        public string Type { get; set; }
        public string Operator { get; set; }
        public object Value { get; set; }
        public string ProviderType { get; set; }
        public TimeWindowConfig TimeWindow { get; set; }
        public decimal? Threshold { get; set; }
    }

    public class FailoverActionConfig
    {
        public string Type { get; set; }
        public string TargetProvider { get; set; }
        public List<string> FallbackProviders { get; set; } = new List<string>();
        public decimal CostLimit { get; set; }
        public ScheduleConfig Schedule { get; set; }
    }

    public class ProviderFailoverRuleConfig
    {
        public string ProviderType { get; set; }
        public bool IsEnabled { get; set; } = true;
        public int Priority { get; set; } = 1;
        public decimal CostLimit { get; set; }
        public decimal GasFeeLimit { get; set; }
        public List<FailoverConditionConfig> Conditions { get; set; } = new List<FailoverConditionConfig>();
        public List<string> FallbackProviders { get; set; } = new List<string>();
    }

    public class EscalationRuleConfig
    {
        public string Name { get; set; }
        public string Level { get; set; } = "Medium";
        public FailoverConditionConfig Condition { get; set; }
        public FailoverActionConfig Action { get; set; }
        public NotificationRuleConfig Notification { get; set; }
    }

    public class AvatarPermissionsConfig
    {
        public bool IsEnabled { get; set; } = true;
        public List<AvatarFieldPermissionConfig> Fields { get; set; } = new List<AvatarFieldPermissionConfig>();
        public string DefaultPermission { get; set; } = "Read";
        public Dictionary<string, List<AvatarFieldPermissionConfig>> ProviderOverrides { get; set; } = new Dictionary<string, List<AvatarFieldPermissionConfig>>();
    }

    public class AvatarFieldPermissionConfig
    {
        public string FieldName { get; set; }
        public string Permission { get; set; } = "Read";
        public bool IsEncrypted { get; set; } = false;
        public bool IsRequired { get; set; } = false;
        public List<string> ProviderTypes { get; set; } = new List<string>();
    }

    public class HolonPermissionsConfig
    {
        public bool IsEnabled { get; set; } = true;
        public List<HolonTypePermissionConfig> HolonTypes { get; set; } = new List<HolonTypePermissionConfig>();
        public string DefaultPermission { get; set; } = "Read";
        public Dictionary<string, List<HolonTypePermissionConfig>> ProviderOverrides { get; set; } = new Dictionary<string, List<HolonTypePermissionConfig>>();
    }

    public class HolonTypePermissionConfig
    {
        public string HolonType { get; set; }
        public string Permission { get; set; } = "Read";
        public bool IsEncrypted { get; set; } = false;
        public bool IsRequired { get; set; } = false;
        public List<string> ProviderTypes { get; set; } = new List<string>();
        public List<HolonFieldPermissionConfig> Fields { get; set; } = new List<HolonFieldPermissionConfig>();
    }

    public class HolonFieldPermissionConfig
    {
        public string FieldName { get; set; }
        public string Permission { get; set; } = "Read";
        public bool IsEncrypted { get; set; } = false;
        public bool IsRequired { get; set; } = false;
    }

    public class ProviderPermissionsConfig
    {
        public bool IsEnabled { get; set; } = true;
        public List<ProviderPermissionConfig> Providers { get; set; } = new List<ProviderPermissionConfig>();
    }

    public class ProviderPermissionConfig
    {
        public string ProviderType { get; set; }
        public string Permission { get; set; } = "Read";
        public List<string> AllowedDataTypes { get; set; } = new List<string>();
        public decimal CostLimit { get; set; }
        public decimal GasFeeLimit { get; set; }
        public ScheduleConfig Schedule { get; set; }
    }

    public class FieldLevelPermissionsConfig
    {
        public bool IsEnabled { get; set; } = true;
        public List<FieldPermissionRuleConfig> Rules { get; set; } = new List<FieldPermissionRuleConfig>();
    }

    public class FieldPermissionRuleConfig
    {
        public string FieldPath { get; set; }
        public string DataType { get; set; }
        public Dictionary<string, string> Permissions { get; set; } = new Dictionary<string, string>();
        public Dictionary<string, bool> Encryption { get; set; } = new Dictionary<string, bool>();
        public Dictionary<string, bool> Required { get; set; } = new Dictionary<string, bool>();
    }

    public class AccessControlConfig
    {
        public bool IsEnabled { get; set; } = true;
        public bool AuthenticationRequired { get; set; } = true;
        public string AuthorizationLevel { get; set; } = "Authenticated";
        public string EncryptionLevel { get; set; } = "Standard";
        public bool AuditLogging { get; set; } = true;
        public List<AccessPolicyConfig> AccessPolicies { get; set; } = new List<AccessPolicyConfig>();
    }

    public class AccessPolicyConfig
    {
        public string Name { get; set; }
        public AccessConditionConfig Condition { get; set; }
        public string Permissions { get; set; } = "Read";
        public List<string> Providers { get; set; } = new List<string>();
        public List<string> DataTypes { get; set; } = new List<string>();
    }

    public class AccessConditionConfig
    {
        public string UserRole { get; set; }
        public string SubscriptionPlan { get; set; }
        public TimeWindowConfig TimeWindow { get; set; }
        public string Location { get; set; }
        public string DeviceType { get; set; }
    }

    public class UsageAlertConfig
    {
        public string Id { get; set; }
        public string Name { get; set; }
        public decimal Threshold { get; set; }
        public string ThresholdType { get; set; } = "Percentage";
        public List<string> NotificationChannels { get; set; } = new List<string>();
        public bool IsEnabled { get; set; } = true;
    }

    public class QuotaNotificationConfig
    {
        public string Id { get; set; }
        public string Name { get; set; }
        public string QuotaType { get; set; }
        public decimal Threshold { get; set; }
        public List<string> NotificationChannels { get; set; } = new List<string>();
        public List<QuotaActionConfig> Actions { get; set; } = new List<QuotaActionConfig>();
        public bool IsEnabled { get; set; } = true;
    }

    public class QuotaActionConfig
    {
        public string Type { get; set; }
        public object Value { get; set; }
        public ScheduleConfig Schedule { get; set; }
    }

    public class NotificationRuleConfig
    {
        public List<string> Channels { get; set; } = new List<string>();
        public string Message { get; set; }
        public string Priority { get; set; } = "Medium";
        public bool IsEnabled { get; set; } = true;
    }

    public class ScheduleConfig
    {
        public string Type { get; set; } = "Immediate";
        public int? Interval { get; set; }
        public string IntervalUnit { get; set; } = "Hours";
        public string CronExpression { get; set; }
        public string TimeZone { get; set; } = "UTC";
        public string StartTime { get; set; }
        public string EndTime { get; set; }
        public List<string> DaysOfWeek { get; set; } = new List<string>();
        public List<int> DaysOfMonth { get; set; } = new List<int>();
    }

    public class TimeWindowConfig
    {
        public string Start { get; set; }
        public string End { get; set; }
        public string TimeZone { get; set; } = "UTC";
        public List<string> DaysOfWeek { get; set; } = new List<string>();
    }

    public class SelectionWeightsConfig
    {
        public decimal Cost { get; set; } = 0.3m;
        public decimal Performance { get; set; } = 0.3m;
        public decimal Reliability { get; set; } = 0.2m;
        public decimal Security { get; set; } = 0.1m;
        public decimal Geographic { get; set; } = 0.05m;
        public decimal Availability { get; set; } = 0.05m;
    }

    public class OptimizationGoalConfig
    {
        public string Type { get; set; }
        public decimal Weight { get; set; }
        public decimal Target { get; set; }
        public bool IsEnabled { get; set; } = true;
    }

}
