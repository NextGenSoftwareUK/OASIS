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
        /// <summary>Longest wait, in seconds, for one call to a provider before it is treated as failed.</summary>
        public int ProviderMethodCallTimeOutSeconds { get; set; } = 10;
        /// <summary>Seconds a sign-in may wait for the login scope and for its avatar lookup before it fails fast, so one slow provider cannot hang or queue every login.</summary>
        public int AvatarLoginTimeoutSeconds { get; set; } = 10;
        /// <summary>Longest wait, in seconds, for a provider to activate.</summary>
        public int ActivateProviderTimeOutSeconds { get; set; } = 10;
        /// <summary>Longest wait, in seconds, for a provider to deactivate. (The key keeps its historical spelling.)</summary>
        public int DectivateProviderTimeOutSeconds { get; set; } = 10;
        /// <summary>When true saved data is automatically replicated to the providers listed in AutoReplicationProviders.</summary>
        public bool AutoReplicationEnabled { get; set; }
        /// <summary>When true a failing provider is automatically replaced by the next one in AutoFailOverProviders.</summary>
        public bool AutoFailOverEnabled { get; set; }
        //public bool AutoFailOverEnabledForAvatarLogin { get; set; }
        //public bool AutoFailOverEnabledForCheckIfEmailAlreadyInUse { get; set; }
        //public bool AutoFailOverEnabledForCheckIfUsernameAlreadyInUse { get; set; }
        public bool AutoLoadBalanceEnabled { get; set; }
        /// <summary>How often, in minutes, read load balancing re-evaluates which provider to read from.</summary>
        public int AutoLoadBalanceReadPollIntervalMins { get; set; }
        /// <summary>How often, in minutes, write load balancing re-evaluates which provider to write to.</summary>
        public int AutoLoadBalanceWritePollIntervalMins { get; set; }
        /// <summary>Comma-separated providers that data is replicated to when auto-replication is on.</summary>
        public string AutoReplicationProviders { get; set; }
        /// <summary>Comma-separated providers that reads and writes are balanced across.</summary>
        public string AutoLoadBalanceProviders { get; set; }
        /// <summary>Comma-separated providers tried in order when the current provider fails.</summary>
        public string AutoFailOverProviders { get; set; }
        /// <summary>Providers tried in order when signing an avatar in, overriding AutoFailOverProviders for that call.</summary>
        public string AutoFailOverProvidersForAvatarLogin { get; set; }
        /// <summary>Providers tried in order for the email-already-in-use check, overriding AutoFailOverProviders for that call.</summary>
        public string AutoFailOverProvidersForCheckIfEmailAlreadyInUse { get; set; }
        /// <summary>Providers tried in order for the username-already-in-use check, overriding AutoFailOverProviders for that call.</summary>
        public string AutoFailOverProvidersForCheckIfUsernameAlreadyInUse { get; set; }
        /// <summary>Providers tried in order for the OASIS system account existence check, overriding AutoFailOverProviders for that call.</summary>
        public string AutoFailOverProvidersForCheckIfOASISSystemAccountExists { get; set; }
        /// <summary>When true, <see cref="AutoFailOverLocalProviders"/> is used by native/offline-first hosts to walk local-capable storage providers (e.g. SQLite, MongoDB, LocalFile, HoloOASIS) without treating remote APIs as the next hop.</summary>
        public bool AutoFailOverLocalProvidersEnabled { get; set; }
        /// <summary>Comma-separated <see cref="NextGenSoftware.OASIS.API.Core.Enums.ProviderType"/> names tried in order when switching to offline-first / local storage failover (HyperDrive native path).</summary>
        public string AutoFailOverLocalProviders { get; set; }
        /// <summary>Provider boot type: Hot (the default), Warm or Cold. Hot providers are activated when a request needs them; see ProviderManager.</summary>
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
    }

    public class AWSOASISProviderSettings : ProviderSettingsBase
    {
        /// <summary>When true the AWS provider keeps earlier versions of a saved holon instead of overwriting it.</summary>
        public bool IsVersionControlEnabled { get; set; }
        /// <summary>AWS region the provider uses.</summary>
        public string Region { get; set; } = "us-east-1";
        /// <summary>Access key id the AWS provider authenticates with. Secret: set per environment; never commit a real value.</summary>
        public string AccessKey { get; set; }
        /// <summary>Secret key (or secret access key) the AWS provider authenticates with. Secret: set per environment; never commit a real value.</summary>
        public string SecretKey { get; set; }
        /// <summary>Temporary session token used with the access key for AWS. Secret: set per environment; never commit a real value.</summary>
        public string SessionToken { get; set; }
        /// <summary>When true the AWS provider uses the default credential chain of the host (environment, profile or instance role) instead of the keys in this section.</summary>
        public bool UseDefaultCredentials { get; set; }
        /// <summary>Custom service URL for AWS-compatible endpoints; leave empty for AWS itself.</summary>
        public string ServiceUrl { get; set; }
    }

    public class AzureStorageOASISProviderSettings : ProviderSettingsBase
    {
        /// <summary>When true the AzureStorage provider keeps earlier versions of a saved holon instead of overwriting it.</summary>
        public bool IsVersionControlEnabled { get; set; }
        /// <summary>Blob container that holons are stored in.</summary>
        public string HolonContainer { get; set; } = "oasis-holons";
        /// <summary>Blob container that avatars are stored in.</summary>
        public string AvatarContainer { get; set; } = "oasis-avatars";
        /// <summary>Blob container that avatar details are stored in.</summary>
        public string AvatarDetailContainer { get; set; } = "oasis-avatar-details";
    }

    public class EmailSettings
    {
        /// <summary>Address outgoing OASIS emails are sent from.</summary>
        public string EmailFrom { get; set; }
        /// <summary>SMTP server host used to send email.</summary>
        public string SmtpHost { get; set; }
        /// <summary>SMTP server port.</summary>
        public int SmtpPort { get; set; }
        /// <summary>SMTP account user name.</summary>
        public string SmtpUser { get; set; }
        /// <summary>SMTP account password. Secret: set per environment; never commit a real value.</summary>
        public string SmtpPass { get; set; }
        /// <summary>API key for the Resend email service. Secret: set per environment; never commit a real value.</summary>
        public string ResendKey { get; set; }
        /// <summary>When true no email is sent (useful for development and tests).</summary>
        public bool DisableAllEmails { get; set; } //This overrides the SendVerificationEmail setting below. MAKE SURE THIS IS FALSE FOR LIVE!
        /// <summary>When true a verification email is sent when an avatar registers.</summary>
        public bool SendVerificationEmail { get; set; }
        /// <summary>Base URL of the OASIS website used in links inside emails.</summary>
        public string OASISWebSiteURL { get; set; }

        /// <summary>Hosts a password-reset link may point at, besides the host of OASISWebSiteURL: the OASIS portals and approved
        /// partner apps that keep their own reset page (for example PIPER). A caller-supplied return address must also be https on
        /// the default port with no query; anything else gets no reset token.</summary>
        // Replaced, not appended: a configured list is the whole list.
        [Newtonsoft.Json.JsonProperty(ObjectCreationHandling = Newtonsoft.Json.ObjectCreationHandling.Replace)]
        public List<string> PasswordResetReturnHosts { get; set; } = new List<string>
        {
            "oportal.oasisomniverse.one", "dev.oportal.oasisomniverse.one", "portal.oasisomniverse.one", "piper.oasisomniverse.one"
        };
    }

    public class ProviderSettingsBase : IHostedProviderSettings
    {
        /// <summary>Connection string or endpoint URL the ProviderSettingsBase provider uses to reach its backend; the format depends on the provider. Secret: set per environment; never commit a real value.</summary>
        public string ConnectionString { get; set; }
        /// <summary>How this node reaches the provider. External (default) uses the settings as they are.</summary>
        public ProviderConnectionMode ConnectionMode { get; set; } = ProviderConnectionMode.External;
        /// <summary>Address used when ConnectionMode is Local.</summary>
        public string LocalAddress { get; set; } = "";
    }

    public class OracleDBOASISSettings : ProviderSettingsBase
    {
        /// <summary>When true the OracleDB provider keeps earlier versions of a saved holon instead of overwriting it.</summary>
        public bool IsVersionControlEnabled { get; set; }
    }

    public class PinataOASISSettings : ProviderSettingsBase
    {
        /// <summary>Connection string or endpoint URL the Pinata provider uses to reach its backend; the format depends on the provider. Secret: set per environment; never commit a real value.</summary>
        public string ConnectionString { get; set; }
    }

    public class ArweaveOASISSettings : ProviderSettingsBase
    {
        // ConnectionString format: "wallet=/path/to/wallet.json&gateway=https://arweave.net"
        // Or with embedded JWK:   "walletjson=<base64>&gateway=https://arweave.net"
    }

    public class CargoOASISSettings : ProviderSettingsBase
    {
        /// <summary>Message signed to prove ownership of the Cargo account. (The key keeps its historical spelling.)</summary>
        public string SingingMessage { get; set; }
        /// <summary>Private key of the account the Cargo provider signs transactions with. Secret: set per environment; never commit a real value.</summary>
        public string PrivateKey { get; set; }
        /// <summary>Base URL of the Cargo host.</summary>
        public string HostUrl { get; set; }
    }

    public class SolanaOASISSettings : ProviderSettingsBase
    {
        /// <summary>Mnemonic words of the Solana wallet the provider signs with. Secret: set per environment; never commit a real value.</summary>
        public string WalletMnemonicWords { get; set; }
        /// <summary>Private key of the account the Solana provider signs transactions with. Secret: set per environment; never commit a real value.</summary>
        public string PrivateKey { get; set; }
        /// <summary>Public key of the Solana wallet the provider uses.</summary>
        public string PublicKey { get; set; }
        /// <summary>Comma-separated program addresses whose accounts native data import may read.</summary>
        public string NativeImportPrograms { get; set; }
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
        /// <summary>When true the provider connects to the Holo network instead of a local Holochain node.</summary>
        public bool UseHoloNetwork { get; set; }
        /// <summary>URI of the Holo network gateway.</summary>
        public string HoloNetworkURI { get; set; }
        /// <summary>WebSocket URI of the local Holochain conductor the provider connects to.</summary>
        public string LocalNodeURI {  get; set; }
        /// <summary>When true HoloNET ORM maps holons to zome data using reflection.</summary>
        public bool HoloNETORMUseReflection { get; set; }
        
        // Rust DNA Template Configuration (moved from STARDNA). Paths use forward slashes for cross-platform; .NET Path.Combine normalizes.
        /// <summary>Legacy name of STARBasePath, still present in the deployed Railway DNA. Not read by code; set STARBasePath instead.</summary>
        public string BaseSTARPath { get; set; } = "";
        /// <summary>Folder of the STAR installation the Holochain templates and builds are read from.</summary>
        public string STARBasePath { get; set; } = ""; // Base path for STAR/Rust templates. Blank = resolve at runtime (e.g. same folder as app); then Rust paths below are relative to this or absolute.
        /// <summary>Folder holding the Rust DNA (RSM) templates used to generate Holochain zomes.</summary>
        public string RustDNARSMTemplateFolder { get; set; } = "DNATemplates/RustDNATemplates/RSM";  // Rust DNA Templates that hAPPs are built from (relative to STARBasePath).
        /// <summary>Path, inside the Rust DNA template folder, of the template used to generate the lib part of a zome (default core/lib.rs).</summary>
        public string RustTemplateLib { get; set; } = "core/lib.rs"; // relative to RustDNARSMTemplateFolder above.
        /// <summary>Path, inside the Rust DNA template folder, of the template used to generate the holon part of a zome (default core/holon.rs).</summary>
        public string RustTemplateHolon { get; set; } = "core/holon.rs"; // relative to RustDNARSMTemplateFolder above.
        /// <summary>Path, inside the Rust DNA template folder, of the template used to generate the validation part of a zome (default core/validation.rs).</summary>
        public string RustTemplateValidation { get; set; } = "core/validation.rs"; // relative to RustDNARSMTemplateFolder above.
        /// <summary>Path, inside the Rust DNA template folder, of the template used to generate the create part of a zome (default crud/create.rs).</summary>
        public string RustTemplateCreate { get; set; } = "crud/create.rs"; // relative to RustDNARSMTemplateFolder above.
        /// <summary>Path, inside the Rust DNA template folder, of the template used to generate the read part of a zome (default crud/read.rs).</summary>
        public string RustTemplateRead { get; set; } = "crud/read.rs";  // relative to RustDNARSMTemplateFolder above.
        /// <summary>Path, inside the Rust DNA template folder, of the template used to generate the update part of a zome (default crud/update.rs).</summary>
        public string RustTemplateUpdate { get; set; } = "crud/update.rs"; // relative to RustDNARSMTemplateFolder above.
        /// <summary>Path, inside the Rust DNA template folder, of the template used to generate the delete part of a zome (default crud/delete.rs).</summary>
        public string RustTemplateDelete { get; set; } = "crud/delete.rs"; // relative to RustDNARSMTemplateFolder above.
        /// <summary>Path, inside the Rust DNA template folder, of the template used to generate the list part of a zome (default crud/list.rs).</summary>
        public string RustTemplateList { get; set; } = "crud/list.rs"; // relative to RustDNARSMTemplateFolder above.
        /// <summary>Path, inside the Rust DNA template folder, of the template used to generate the int part of a zome (default types/int.rs).</summary>
        public string RustTemplateInt { get; set; } = "types/int.rs"; // relative to RustDNARSMTemplateFolder above.
        /// <summary>Path, inside the Rust DNA template folder, of the template used to generate the string part of a zome (default types/string.rs).</summary>
        public string RustTemplateString { get; set; } = "types/string.rs"; // relative to RustDNARSMTemplateFolder above.
        /// <summary>Path, inside the Rust DNA template folder, of the template used to generate the bool part of a zome (default types/bool.rs).</summary>
        public string RustTemplateBool { get; set; } = "types/bool.rs"; // relative to RustDNARSMTemplateFolder above.

        // Holochain 0.7.0 / 0.7.1 hApp templates (what STAR generates hApps from now; the RSM templates above are for the old hdk 0.0.50).
        public string RustDNAHolochain07TemplateFolder { get; set; } = "DNATemplates/RustDNATemplates/Holochain07"; // relative to STARBasePath; see its README.txt for the placeholders.
        /// <summary>Version of Holochain the provider targets.</summary>
        public string HolochainVersion { get; set; } = "0.7.1"; // Holochain version generated hApps target: "0.7.1" or "0.7.0".
    }

    public class MongoDBOASISProviderSettings : ProviderSettingsBase
    {
        /// <summary>Name of the MongoDB database the provider uses. It must be the environment database named in this DNA, never a per-feature database.</summary>
        public string DBName { get; set; }
        /// <summary>Database on the same deployment holding other applications' data for native import; must differ from DBName.</summary>
        public string NativeImportDBName { get; set; }
    }

    public class EOSIOASISProviderSettings : ProviderSettingsBase
    {
        /// <summary>Name of the EOSI account the provider acts as.</summary>
        public string AccountName { get; set; }
        /// <summary>Private key of the EOSI account the provider signs transactions with. Secret: set per environment; never commit a real value.</summary>
        public string AccountPrivateKey { get; set; }
        /// <summary>Identifier of the EOSI chain or network the provider connects to.</summary>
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
        /// <summary>When true the Ethereum provider keeps earlier versions of a saved holon instead of overwriting it.</summary>
        public bool IsVersionControlEnabled { get; set; }
        /// <summary>Private key of the account the Ethereum provider signs transactions with. Secret: set per environment; never commit a real value.</summary>
        public string ChainPrivateKey { get; set; }
        /// <summary>Identifier of the Ethereum chain or network the provider connects to.</summary>
        public long ChainId { get; set; }
        /// <summary>Address of the OASIS smart contract the Ethereum provider reads and writes holons through.</summary>
        public string ContractAddress { get; set; }
        /// <summary>Address of the ID-bound token escrow contract the Ethereum provider uses to hold tokens for an avatar.</summary>
        public string TokenEscrowContractAddress { get; set; }
    }

    public class ArbitrumOASISProviderSettings : ProviderSettingsBase
    {
        /// <summary>When true the Arbitrum provider keeps earlier versions of a saved holon instead of overwriting it.</summary>
        public bool IsVersionControlEnabled { get; set; }
        /// <summary>Private key of the account the Arbitrum provider signs transactions with. Secret: set per environment; never commit a real value.</summary>
        public string ChainPrivateKey { get; set; }
        /// <summary>Identifier of the Arbitrum chain or network the provider connects to.</summary>
        public long ChainId { get; set; }
        /// <summary>Address of the OASIS smart contract the Arbitrum provider reads and writes holons through.</summary>
        public string ContractAddress { get; set; }
        /// <summary>Address of the ID-bound token escrow contract the Arbitrum provider uses to hold tokens for an avatar.</summary>
        public string TokenEscrowContractAddress { get; set; }
    }

    public class PolygonOASISProviderSettings : ProviderSettingsBase
    {
        /// <summary>When true the Polygon provider keeps earlier versions of a saved holon instead of overwriting it.</summary>
        public bool IsVersionControlEnabled { get; set; }
        /// <summary>Private key of the account the Polygon provider signs transactions with. Secret: set per environment; never commit a real value.</summary>
        public string ChainPrivateKey { get; set; }
        /// <summary>Identifier of the Polygon chain or network the provider connects to.</summary>
        public long ChainId { get; set; } = 137;
        /// <summary>Address of the OASIS smart contract the Polygon provider reads and writes holons through.</summary>
        public string ContractAddress { get; set; }
        /// <summary>Address of the ID-bound token escrow contract the Polygon provider uses to hold tokens for an avatar.</summary>
        public string TokenEscrowContractAddress { get; set; }
        /// <summary>ABI (JSON) of the OASIS contract on Polygon.</summary>
        public string Abi { get; set; }
    }

    public class RootstockOASISProviderSettings : ProviderSettingsBase
    {
        /// <summary>Identifier of the Rootstock chain or network the provider connects to.</summary>
        public long ChainId { get; set; } = 30;
        /// <summary>Private key of the account the Rootstock provider signs transactions with. Secret: set per environment; never commit a real value.</summary>
        public string ChainPrivateKey { get; set; }
        /// <summary>Address of the OASIS smart contract the Rootstock provider reads and writes holons through.</summary>
        public string ContractAddress { get; set; }
        /// <summary>ABI (JSON) of the OASIS contract on Rootstock.</summary>
        public string Abi { get; set; }
    }

    public class SQLLiteDBOASISSettings : ProviderSettingsBase
    {
        /// <summary>SQLite database (another application's file) to read for native import; must not be the OASIS database.</summary>
        public string NativeImportConnectionString { get; set; }
    }

    public class IPFSOASISSettings : ProviderSettingsBase
    {
        /// <summary>IPFS address of the lookup used to find stored holons.</summary>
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
        /// <summary>Neo4j user name.</summary>
        public string Username { get; set; }
        /// <summary>Neo4j password. Secret: set per environment; never commit a real value.</summary>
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
        /// <summary>Path of the file the provider stores data in.</summary>
        public string FilePath { get; set; }
        /// <summary>Folder the provider stores its files in.</summary>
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
        /// <summary>Endpoint URL of the Azure Cosmos DB account.</summary>
        public string ServiceEndpoint { get; set; }
        /// <summary>Authorisation key of the Azure Cosmos DB account. Secret: set per environment; never commit a real value.</summary>
        public string AuthKey { get; set; }
        /// <summary>Name of the Cosmos DB database the provider uses.</summary>
        public string DBName { get; set; }
        /// <summary>Names of the Cosmos DB containers the provider stores avatars, avatar details and holons in.</summary>
        public string CollectionNames { get; set; }
        /// <summary>Database other applications own, which native data import may read (Cosmos only).</summary>
        public string NativeImportDatabaseName { get; set; }
        /// <summary>Comma-separated containers in <see cref="NativeImportDatabaseName"/> native import may read (Cosmos only).</summary>
        public string NativeImportContainers { get; set; }
    }

    // Enhanced HyperDrive Configuration Classes
    public class ReplicationRulesConfig
    {
        /// <summary>Replication mode (for example Auto or Manual).</summary>
        public string Mode { get; set; } = "Auto";
        /// <summary>Turns this section on or off.</summary>
        public bool IsEnabled { get; set; } = true;
        /// <summary>Most replications allowed per month.</summary>
        public int MaxReplicationsPerMonth { get; set; } = 1000;
        /// <summary>Cost threshold for replication.</summary>
        public decimal CostThreshold { get; set; } = 10.00m;
        /// <summary>When true data is only replicated to free providers.</summary>
        public bool FreeProvidersOnly { get; set; } = true;
        /// <summary>Gas fee threshold for replication.</summary>
        public decimal GasFeeThreshold { get; set; } = 0.01m;
        /// <summary>Events that start a replication.</summary>
        public List<ReplicationTriggerConfig> ReplicationTriggers { get; set; } = new List<ReplicationTriggerConfig>();
        /// <summary>Per-provider replication rules.</summary>
        public List<ProviderReplicationRuleConfig> ProviderRules { get; set; } = new List<ProviderReplicationRuleConfig>();
        /// <summary>Replication rules per type of data.</summary>
        public List<DataTypeReplicationRuleConfig> DataTypeRules { get; set; } = new List<DataTypeReplicationRuleConfig>();
        /// <summary>Replication rules that run on a schedule.</summary>
        public List<ScheduleRuleConfig> ScheduleRules { get; set; } = new List<ScheduleRuleConfig>();
        public CostOptimizationRuleConfig CostOptimization { get; set; } = new CostOptimizationRuleConfig();
        public IntelligentSelectionRuleConfig IntelligentSelection { get; set; } = new IntelligentSelectionRuleConfig();
    }

    public class FailoverRulesConfig
    {
        /// <summary>Failover mode (for example Auto or Manual).</summary>
        public string Mode { get; set; } = "Auto";
        /// <summary>Turns this section on or off.</summary>
        public bool IsEnabled { get; set; } = true;
        /// <summary>Most failovers allowed per month.</summary>
        public int MaxFailoversPerMonth { get; set; } = 100;
        /// <summary>Cost threshold for failover.</summary>
        public decimal CostThreshold { get; set; } = 5.00m;
        /// <summary>When true failover only goes to free providers.</summary>
        public bool FreeProvidersOnly { get; set; } = true;
        /// <summary>Gas fee threshold for failover.</summary>
        public decimal GasFeeThreshold { get; set; } = 0.01m;
        /// <summary>Events that start a failover.</summary>
        public List<FailoverTriggerConfig> FailoverTriggers { get; set; } = new List<FailoverTriggerConfig>();
        /// <summary>Per-provider failover rules.</summary>
        public List<ProviderFailoverRuleConfig> ProviderRules { get; set; } = new List<ProviderFailoverRuleConfig>();
        public IntelligentSelectionRuleConfig IntelligentSelection { get; set; } = new IntelligentSelectionRuleConfig();
        /// <summary>Rules for escalating when failover does not recover.</summary>
        public List<EscalationRuleConfig> EscalationRules { get; set; } = new List<EscalationRuleConfig>();
    }

    public class SubscriptionConfig
    {
        /// <summary>
        /// Enables the legacy process-local HyperDrive quota counter. Disabled by default because this counter
        /// has no authenticated subscription identity; hosted runtimes must enforce quotas through the
        /// authoritative subscription service instead of sharing one process-wide allowance.
        /// </summary>
        public bool EnforceLocalQuota { get; set; } = false;
        /// <summary>Subscription plan type.</summary>
        public string PlanType { get; set; } = "Free";
        /// <summary>Replications included per month.</summary>
        public int MaxReplicationsPerMonth { get; set; } = 100;
        /// <summary>Failovers included per month.</summary>
        public int MaxFailoversPerMonth { get; set; } = 10;
        /// <summary>Real, configurable per-month cap for general (non-replication, non-failover) requests, used by OASISHyperDrive.GetQuotaLimit's "Requests" operation type - previously hardcoded to a fixed 1000 with no DNA-configurable field to back it.</summary>
        public int MaxRequestsPerMonth { get; set; } = 1000;
        /// <summary>Storage included, in GB.</summary>
        public int MaxStorageGB { get; set; } = 1;
        /// <summary>When true usage beyond the plan is charged.</summary>
        public bool PayAsYouGoEnabled { get; set; } = false;
        /// <summary>Price of one replication beyond the plan.</summary>
        public decimal CostPerReplication { get; set; } = 0.01m;
        /// <summary>Price of one failover beyond the plan.</summary>
        public decimal CostPerFailover { get; set; } = 0.05m;
        /// <summary>Price per GB of storage beyond the plan.</summary>
        public decimal CostPerGB { get; set; } = 0.10m;
        /// <summary>Currency the prices are in.</summary>
        public string Currency { get; set; } = "USD";
        /// <summary>How often the plan is billed (for example Monthly).</summary>
        public string BillingCycle { get; set; } = "Monthly";
        /// <summary>Alerts raised as usage nears the plan limits.</summary>
        public List<UsageAlertConfig> UsageAlerts { get; set; } = new List<UsageAlertConfig>();
        /// <summary>Notifications sent when a quota is reached.</summary>
        public List<QuotaNotificationConfig> QuotaNotifications { get; set; } = new List<QuotaNotificationConfig>();
        // Payment provider config for this subscription tier
        public StripeSettings Stripe { get; set; } = new StripeSettings();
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
        /// <summary>Turns this section on or off.</summary>
        public bool IsEnabled { get; set; } = true;
        /// <summary>When true the OASIS adjusts weights and strategies from observed results.</summary>
        public bool AutoOptimization { get; set; } = true;
        /// <summary>When true cost data feeds optimisation.</summary>
        public bool CostAwareness { get; set; } = true;
        /// <summary>When true latency and throughput data feed optimisation.</summary>
        public bool PerformanceOptimization { get; set; } = true;
        /// <summary>When true providers with a better security posture are preferred.</summary>
        public bool SecurityOptimization { get; set; } = true;
        /// <summary>When true the learning loop is on.</summary>
        public bool LearningEnabled { get; set; } = true;
        /// <summary>How quickly weights shift: Slow, Medium or Fast.</summary>
        public string AdaptationSpeed { get; set; } = "Medium";
        /// <summary>Goals that optimisation aims for (for example MinimiseCost).</summary>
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
        /// <summary>Turns this section on or off.</summary>
        public bool IsEnabled { get; set; } = true;
        /// <summary>Most one replication may cost.</summary>
        public decimal MaxCostPerReplication { get; set; } = 0.01m;
        /// <summary>Most replication may cost in total per month.</summary>
        public decimal MaxCostPerMonth { get; set; } = 10.00m;
        /// <summary>Free providers that are preferred when costs matter.</summary>
        public List<string> PreferredFreeProviders { get; set; } = new List<string>();
        /// <summary>When true providers on chains whose gas fee is above GasFeeThreshold are avoided.</summary>
        public bool AvoidHighGasProviders { get; set; } = true;
        /// <summary>Gas fee above which a chain counts as expensive.</summary>
        public decimal GasFeeThreshold { get; set; } = 0.01m;
        /// <summary>Cost above which an alert is raised.</summary>
        public decimal CostAlertThreshold { get; set; } = 5.00m;
    }

    public class IntelligentSelectionRuleConfig
    {
        /// <summary>Turns this section on or off.</summary>
        public bool IsEnabled { get; set; } = true;
        /// <summary>Name of the algorithm that scores providers.</summary>
        public string Algorithm { get; set; } = "Intelligent";
        public SelectionWeightsConfig Weights { get; set; } = new SelectionWeightsConfig();
        /// <summary>When true selection learns from past results.</summary>
        public bool LearningEnabled { get; set; } = true;
        /// <summary>How quickly selection adapts: Slow, Medium or Fast.</summary>
        public string AdaptationSpeed { get; set; } = "Medium";
        /// <summary>Goals selection optimises for (for example MinimiseCost).</summary>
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
        /// <summary>Turns this section on or off.</summary>
        public bool IsEnabled { get; set; } = true;
        /// <summary>Permissions for individual avatar fields.</summary>
        public List<AvatarFieldPermissionConfig> Fields { get; set; } = new List<AvatarFieldPermissionConfig>();
        /// <summary>Permission applied to avatar fields that have no rule.</summary>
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
        /// <summary>Turns this section on or off.</summary>
        public bool IsEnabled { get; set; } = true;
        /// <summary>Permissions per holon type.</summary>
        public List<HolonTypePermissionConfig> HolonTypes { get; set; } = new List<HolonTypePermissionConfig>();
        /// <summary>Permission applied to holon types that have no rule.</summary>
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
        /// <summary>Turns this section on or off.</summary>
        public bool IsEnabled { get; set; } = true;
        /// <summary>Permissions per provider.</summary>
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
        /// <summary>Turns this section on or off.</summary>
        public bool IsEnabled { get; set; } = true;
        /// <summary>Permission rules for individual fields.</summary>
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
        /// <summary>Turns this section on or off.</summary>
        public bool IsEnabled { get; set; } = true;
        /// <summary>When true callers must authenticate.</summary>
        public bool AuthenticationRequired { get; set; } = true;
        /// <summary>Level of authorization that is enforced.</summary>
        public string AuthorizationLevel { get; set; } = "Authenticated";
        /// <summary>Level of encryption that is enforced.</summary>
        public string EncryptionLevel { get; set; } = "Standard";
        /// <summary>When true access is written to the audit log.</summary>
        public bool AuditLogging { get; set; } = true;
        /// <summary>Access policies that apply.</summary>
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
        /// <summary>Weight given to cost when scoring providers.</summary>
        public decimal Cost { get; set; } = 0.3m;
        /// <summary>Weight given to performance when scoring providers.</summary>
        public decimal Performance { get; set; } = 0.3m;
        /// <summary>Weight given to reliability when scoring providers.</summary>
        public decimal Reliability { get; set; } = 0.2m;
        /// <summary>Weight given to security when scoring providers.</summary>
        public decimal Security { get; set; } = 0.1m;
        /// <summary>Weight given to geographic closeness when scoring providers.</summary>
        public decimal Geographic { get; set; } = 0.05m;
        /// <summary>Weight given to availability when scoring providers.</summary>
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
