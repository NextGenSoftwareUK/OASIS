using System;
using System.Collections.Generic;
using NextGenSoftware.ErrorHandling;
using NextGenSoftware.Logging;
using NextGenSoftware.OASIS.API.Core.Configuration;

namespace NextGenSoftware.OASIS.API.DNA
{
    public class AlgorandOASISProviderSettings : ProviderSettingsBase
    {
        public string AlgodUrl { get; set; } = "https://mainnet-api.algonode.cloud";
        public string IndexerUrl { get; set; } = "https://mainnet-idx.algonode.cloud";
        public string AlgodTokenEnvironmentVariable { get; set; }
        public string IndexerTokenEnvironmentVariable { get; set; }
        public AlgorandRecordStorageSettings RecordStorage { get; set; }
    }

    public class AlgorandRecordStorageSettings
    {
        public ulong ApplicationId { get; set; }
        public string GenesisHash { get; set; }
        public string WriterAddress { get; set; }
        public string ApprovalProgramSha256 { get; set; }
        public string StorageKeyEnvironmentVariable { get; set; }
        public string WriterSeedEnvironmentVariable { get; set; }
        public ulong MaximumFee { get; set; } = 1000;
    }

    public class BitcoinOASISProviderSettings : ProviderSettingsBase
    {
        public string RpcEndpoint { get; set; } = "https://blockstream.info/api";
        public string Network { get; set; } = "mainnet";
    }

    public class CardanoOASISProviderSettings : ProviderSettingsBase
    {
        public string RpcEndpoint { get; set; } = "https://cardano-mainnet.blockfrost.io/api/v0";
        public string NetworkId { get; set; } = "mainnet";
        public string ProjectId { get; set; }
    }

    public class PolkadotOASISProviderSettings : ProviderSettingsBase
    {
        public string RpcEndpoint { get; set; } = "wss://rpc.polkadot.io";
        public string Network { get; set; } = "polkadot";
        public string GenesisHash { get; set; }
        public string ChainPrivateKey { get; set; }
        public string StorageContractAccountId { get; set; }
        public string StorageCodeHash { get; set; }
        public string StorageOwnerAccountId { get; set; }
    }

    public class BNBChainOASISProviderSettings : ProviderSettingsBase
    {
        public string RpcEndpoint { get; set; } = "https://bsc-dataseed.binance.org";
        public string NetworkId { get; set; } = "56";
        public string ChainId { get; set; } = "0x38";
        public string ChainPrivateKey { get; set; } = "";
        public string ContractAddress { get; set; } = "";
    }

    public class FantomOASISProviderSettings : ProviderSettingsBase
    {
        public string RpcEndpoint { get; set; } = "https://rpc.ftm.tools";
        public string NetworkId { get; set; } = "250";
        public string ChainId { get; set; } = "0xfa";
    }

    public class OptimismOASISProviderSettings : ProviderSettingsBase
    {
        public string RpcEndpoint { get; set; } = "https://mainnet.optimism.io";
        public string NetworkId { get; set; } = "10";
        public string ChainId { get; set; } = "0xa";
    }

    public class ChainLinkOASISProviderSettings : ProviderSettingsBase
    {
        public string RpcEndpoint { get; set; } = "https://mainnet.infura.io/v3/YOUR_PROJECT_ID";
        public string NetworkId { get; set; } = "1";
        public string ChainId { get; set; } = "0x1";
    }

    public class ElrondOASISProviderSettings : ProviderSettingsBase
    {
        public string RpcEndpoint { get; set; } = "https://api.elrond.com";
        public string Network { get; set; } = "mainnet";
        public string ChainId { get; set; } = "1";
    }

    public class AptosOASISProviderSettings : ProviderSettingsBase
    {
        // Network identity has no default: the boot loader refuses to register the provider until the DNA sets it.
        public string RpcEndpoint { get; set; } = "";
        public string Network { get; set; } = "";
        public string ChainId { get; set; } = "";
        public string PrivateKey { get; set; } = "";
        public string ContractAddress { get; set; } = "";
    }

    public class TRONOASISProviderSettings : ProviderSettingsBase
    {
        public string StorageContractAddress { get; set; } = "";
        public string StorageOwnerAddress { get; set; } = "";
        public string StorageSigningKeyEnvironmentVariable { get; set; } = "OASIS_TRON_STORAGE_PRIVATE_KEY";
        public string StorageEncryptionKeyEnvironmentVariable { get; set; } = "OASIS_TRON_STORAGE_ENCRYPTION_KEY";
        public long ContractFeeLimitSun { get; set; } = 100000000;
        public string ContractAddress { get; set; } = "";
        public string BridgePoolWalletAddress { get; set; } = "";
        public string EscrowContractAddress { get; set; } = "";
        public TronIdBoundEscrowSettings IdBoundTokenEscrow { get; set; }
        public string FullNodeGrpcEndpoint { get; set; } = "";
        public string SolidityNodeGrpcEndpoint { get; set; } = "";
        public string GenesisBlockId { get; set; } = "";
        public string SigningKeyEnvironmentVariable { get; set; } = "OASIS_TRON_PRIVATE_KEY";
        public string ApiKeyEnvironmentVariable { get; set; } = "OASIS_TRON_API_KEY";
        // Network identity has no default: the boot loader refuses to register the provider until the DNA sets it.
        public string RpcEndpoint { get; set; } = "";
        public string Network { get; set; } = "";
        public string ChainId { get; set; } = "";
    }

    public class TronIdBoundEscrowSettings
    {
        public string ContractAddress { get; set; }
        public string RuntimeSha256 { get; set; }
    }

    public class HashgraphOASISProviderSettings : ProviderSettingsBase
    {
        public string BridgePoolAccountId { get; set; } = "";
        public string BridgePoolSigningKeyEnvironmentVariable { get; set; } = "OASIS_HEDERA_BRIDGE_POOL_PRIVATE_KEY";
        public string RawTransferAccountId { get; set; }
        public string RawTransferSigningKeyEnvironmentVariable { get; set; } = "OASIS_HEDERA_RAW_TRANSFER_PRIVATE_KEY";
        public string NftEscrowContractId { get; set; } = "";
        public string NftEscrowRuntimeCodeHash { get; set; } = "";
        public long NftEscrowGasLimit { get; set; }
        public long NftEscrowMaxFeeTinybars { get; set; }
        public string TokenEscrowContractId { get; set; } = "";
        public string TokenEscrowProtocol { get; set; } = "aggregate-v1";
        public string TokenEscrowRuntimeCodeHash { get; set; } = "";
        public long TokenEscrowGasLimit { get; set; }
        public long TokenEscrowMaxFeeTinybars { get; set; }
        public string StorageContractId { get; set; } = "";
        public string StorageOperatorAccountId { get; set; } = "";
        public string StorageSigningKeyType { get; set; } = "der";
        public string StorageSigningKeyEnvironmentVariable { get; set; } = "OASIS_HEDERA_STORAGE_PRIVATE_KEY";
        public string StorageEncryptionKeyEnvironmentVariable { get; set; } = "OASIS_HEDERA_STORAGE_ENCRYPTION_KEY";
        public long StorageGasLimit { get; set; }
        public long StorageMaxFeeTinybars { get; set; }
        // Optional admission ceilings; absence must not implicitly enable sponsored paid queries.
        public HashgraphStorageQueryPreparationSettings StorageQueryPreparation { get; set; }
        public System.Collections.Generic.Dictionary<string, string> ConsensusNodes { get; set; } = new();
        // Network identity has no default: the boot loader refuses to register the provider until the DNA sets it.
        public string RpcEndpoint { get; set; } = "";
        public string Network { get; set; } = "";
        public string ChainId { get; set; } = "";
    }

    public class HashgraphStorageQueryPreparationSettings
    {
        public string[] AuthorizedNodeAccountIds { get; set; }
        public long MaxPaymentTinybars { get; set; }
        public long MaxTransactionFeeTinybars { get; set; }
        public int MaximumRequestsPerInvocation { get; set; } = 64;
        public int PersistenceTimeoutMs { get; set; } = 10000;
    }

    public class AvalancheOASISProviderSettings : ProviderSettingsBase
    {
        public string RpcEndpoint { get; set; } = "https://api.avax.network/ext/bc/C/rpc";
        public string NetworkId { get; set; } = "43114";
        public string ChainId { get; set; } = "0xa86a";
        public string ChainPrivateKey { get; set; } = "";
        public string ContractAddress { get; set; } = "";
    }

    public class CosmosIdBoundTokenEscrowSettings
    {
        public string ContractAddress { get; set; } = "";
        public string CodeSha256 { get; set; } = "";
    }

    public class CosmosBlockChainOASISProviderSettings : ProviderSettingsBase
    {
        /// <summary>Optional explicit per-transaction fee+tip ceilings: denomination to positive integer unit text.
        /// Absent means unconfigured; not a USD budget or sponsorship grant.</summary>
        public Dictionary<string,string> MaximumFeeUnitsByDenomination { get; set; }
        public CosmosIdBoundTokenEscrowSettings IdBoundTokenEscrow { get; set; }
        public string StorageEncryptionKeyEnvironmentVariable { get; set; } = "OASIS_COSMOS_STORAGE_ENCRYPTION_KEY";
        public string RpcEndpoint { get; set; } = "https://cosmos-rpc.polkachu.com";
        public string Network { get; set; } = "cosmos";
        public string ChainId { get; set; } = "cosmoshub-4";
        public string PrivateKey { get; set; } = "";
        public string ContractAddress { get; set; } = "";
        public string AddressPrefix { get; set; } = "cosmos";
        public string GasPrice { get; set; } = "0.025uatom";
        public string NativeDenom { get; set; } = "uatom";
        public int NativeDecimals { get; set; } = 6;
    }

    public class NEAROASISProviderSettings : ProviderSettingsBase
    {
        // Network identity has no default: the boot loader refuses to register the provider until the DNA sets it.
        public string RpcEndpoint { get; set; } = "";
        public string Network { get; set; } = "";
        public string ChainId { get; set; } = "";
        public string ContractAddress { get; set; } = "";
        public string AccountId { get; set; } = "";
        public string PrivateKey { get; set; } = "";
    }

    public class BaseOASISProviderSettings : ProviderSettingsBase
    {
        // Network identity has no default: the boot loader refuses to register the provider until the DNA sets it.
        public string RpcEndpoint { get; set; } = "";
        public string NetworkId { get; set; } = "";
        public string ChainId { get; set; } = "";
        public string ChainPrivateKey { get; set; } = "";
        public string ContractAddress { get; set; } = "";
    }

    /// <summary>zkSync Era (EVM). The provider is not registered by the boot loader yet; the settings are kept so every DNA copy has them.</summary>
    public class ZkSyncOASISProviderSettings : ProviderSettingsBase
    {
        public string RpcEndpoint { get; set; } = "https://mainnet.era.zksync.io";
        public string NetworkId { get; set; } = "mainnet";
        public string ChainId { get; set; } = "0x144";
        public string ChainPrivateKey { get; set; } = "";
        public string ContractAddress { get; set; } = "";
    }

    /// <summary>Linea (EVM). The provider is not registered by the boot loader yet; the settings are kept so every DNA copy has them.</summary>
    public class LineaOASISProviderSettings : ProviderSettingsBase
    {
        public string RpcEndpoint { get; set; } = "https://rpc.linea.build";
        public string NetworkId { get; set; } = "mainnet";
        public string ChainId { get; set; } = "0xe708";
        public string ChainPrivateKey { get; set; } = "";
        public string ContractAddress { get; set; } = "";
    }

    /// <summary>Scroll (EVM). The provider is not registered by the boot loader yet; the settings are kept so every DNA copy has them.</summary>
    public class ScrollOASISProviderSettings : ProviderSettingsBase
    {
        public string RpcEndpoint { get; set; } = "https://rpc.scroll.io";
        public string NetworkId { get; set; } = "mainnet";
        public string ChainId { get; set; } = "0x82750";
        public string ChainPrivateKey { get; set; } = "";
        public string ContractAddress { get; set; } = "";
    }

    /// <summary>XRP Ledger. The provider is not registered by the boot loader yet; the settings are kept so every DNA copy has them.</summary>
    public class XRPLOASISProviderSettings : ProviderSettingsBase
    {
        public string RpcEndpoint { get; set; } = "https://s1.ripple.com:51234";
        public string Network { get; set; } = "mainnet";
        /// <summary>XRPL account that holds archived OASIS data. The default is a placeholder, not a real account.</summary>
        public string ArchiveAccount { get; set; } = "rXXXXXXXXXXXXXXXXXXXXXXXXXXXXXXXX";
    }

    public class SuiOASISProviderSettings : ProviderSettingsBase
    {
        /// <summary>Optional canonical positive u64 MIST ceiling as decimal text (precision-safe in JSON).
        /// Null leaves the provider unconfigured; this is not aggregate reservation or sponsorship authorization.</summary>
        public string MaximumGasBudgetMist { get; set; }
        public SuiIdBoundTokenEscrowSettings IdBoundTokenEscrow { get; set; }
        public string StorageEncryptionKeyEnvironmentVariable { get; set; } = "OASIS_SUI_STORAGE_ENCRYPTION_KEY";
        public string RpcEndpoint { get; set; } = "https://fullnode.mainnet.sui.io:443";
        public string Network { get; set; } = "mainnet";
        public string ChainId { get; set; } = "";
        public string PrivateKey { get; set; } = "";
        public string ContractAddress { get; set; } = "";
        public string StorageObjectId { get; set; } = "";
        public string CurrencyObjectId { get; set; } = "";
    }

    public class SuiIdBoundTokenEscrowSettings
    {
        public string EscrowObjectId { get; set; } = "";
    }

    public class MoralisOASISProviderSettings : ProviderSettingsBase
    {
        public string ApiKey { get; set; }
        public string RpcEndpoint { get; set; } = "https://speedy-nodes-nyc.moralis.io/YOUR_API_KEY/eth/mainnet";
        public string Network { get; set; } = "mainnet";
    }

    public class AztecOASISProviderSettings : ProviderSettingsBase
    {
        /// <summary>Base URL of the Aztec node API (e.g. http://localhost:8080 for sandbox or a testnet/mainnet endpoint).</summary>
        public string ApiBaseUrl { get; set; } = "http://localhost:8080";
        /// <summary>Optional API key for the Aztec node.</summary>
        public string ApiKey { get; set; } = "";
        /// <summary>Deployed Aztec bridge contract address. Required for Deposit/Withdraw operations.</summary>
        public string BridgeContractAddress { get; set; } = "";
        /// <summary>Alias of the OASIS operator account registered in the aztec-wallet CLI. Used for deposit transactions.</summary>
        public string OperatorAccountAlias { get; set; } = "oasis_operator";
        /// <summary>Network name passed to aztec-wallet CLI (e.g. "sandbox", "testnet", "mainnet").</summary>
        public string Network { get; set; } = "sandbox";
    }

    public class TelosOASISProviderSettings : ProviderSettingsBase
    {
        public string RpcEndpoint { get; set; } = "https://api.telos.net";
        public string Network { get; set; } = "mainnet";
        public string ChainId { get; set; } = "4667b205c6838ef70ff7988f6e8257e8be0e1284a2f59699054a018f743b1d11";
        public string AccountName { get; set; }
        public string AccountPrivateKey { get; set; }
    }

    public class ActivityPubOASISProviderSettings : ProviderSettingsBase
    {
        public string BaseUrl { get; set; } = "https://mastodon.social";
        /// <summary>Explicit instance enrollment for native multi-status CQL reads.</summary>
        public bool EnableCqlStatusKeySets { get; set; }
        /// <summary>Optional server-owned token reference; never a requesting avatar's JWT.</summary>
        public string AccessTokenEnvironmentVariable { get; set; }
        public string UserAgent { get; set; } = "OASIS-ActivityPub-Provider/1.0";
        public string AcceptHeader { get; set; } = "application/json";
        public int TimeoutSeconds { get; set; } = 30;
        public bool EnableCaching { get; set; } = true;
        public int CacheExpirationMinutes { get; set; } = 15;
    }

    public class GoogleCloudOASISProviderSettings : ProviderSettingsBase
    {
        public bool IsVersionControlEnabled { get; set; }
        public string ProjectId { get; set; } = "oasis-project";
        public string BucketName { get; set; } = "oasis-storage";
        public string CredentialsPath { get; set; }
        public string FirestoreDatabaseId { get; set; } = "(default)";
        public string BigQueryDatasetId { get; set; } = "oasis_data";
        public bool EnableStorage { get; set; } = true;
        public bool EnableFirestore { get; set; } = true;
        public bool EnableBigQuery { get; set; } = true;
    }

    /// <summary>
    /// ONET (OASIS Network) P2P configuration. Controls how this node discovers peers, identifies
    /// itself on the network, and which P2P transport layer to use.
    ///
    /// NetworkType options:
    ///   "Internal"  — custom Kademlia DHT + mDNS + TCP :38470 (default, no extra deps)
    ///   "HoloNET"   — delegates P2P to Holochain/HoloNET; requires HoloOASIS as storage provider
    ///                 and a running Holochain conductor (conductor URL comes from StorageProviders.HoloOASIS)
    ///
    /// NodeId / NodePublicKey / NodePrivateKey are generated automatically on first ONODE start if blank.
    /// For User DNA the private key is DPAPI-protected on disk; for System DNA it lives in the encrypted blob.
    /// </summary>
    public class ONETConfig
    {
        /// <summary>
        /// Servers used to bootstrap peer discovery. ONETDiscovery calls GET {server}/api/v1/onet/network/nodes
        /// on each entry to retrieve the initial peer list. At least one entry is required for non-LAN deployments.
        /// </summary>
        // Replaced, not appended: a configured list is the list, otherwise it is added to these defaults.
        [Newtonsoft.Json.JsonProperty(ObjectCreationHandling = Newtonsoft.Json.ObjectCreationHandling.Replace)]
        public List<string> BootstrapServers { get; set; } = new List<string>
        {
            "https://api.web4.oasisomniverse.one"
        };

        /// <summary>
        /// P2P transport layer: "Internal" (Kademlia/mDNS/TCP) or "HoloNET" (Holochain conductor).
        /// HoloNET mode requires StorageProviders.HoloOASIS to be configured and a conductor running.
        /// </summary>
        public string NetworkType { get; set; } = "Internal";

        /// <summary>
        /// Local address the ONET TCP responder and mDNS responder listen on. "0.0.0.0" (default) accepts
        /// connections on every network interface. A loopback address ("127.0.0.1") keeps the node private
        /// to this machine and turns local-network (mDNS) discovery off.
        /// </summary>
        public string ListenAddress { get; set; } = "0.0.0.0";

        /// <summary>Stable node identifier — SHA-256 of NodePublicKey. Auto-generated on first run if blank.</summary>
        public string NodeId { get; set; } = "";

        /// <summary>Base-64 encoded ECDSA-P256 public key for this node. Auto-generated on first run if blank.</summary>
        public string NodePublicKey { get; set; } = "";

        /// <summary>
        /// Base-64 encoded ECDSA-P256 private key. Auto-generated on first run if blank.
        /// In User DNA this field is encrypted by DPAPI before being written to disk.
        /// In System DNA it is protected by the AES key embedded in DNALoader.
        /// Never store this in plaintext in source control.
        /// </summary>
        public string NodePrivateKey { get; set; } = "";

        /// <summary>TCP port ONETProtocol listens on for peer connections. Default matches the hardcoded constant in ONETProtocol.</summary>
        public int TcpPort { get; set; } = 38470;

        /// <summary>
        /// Externally reachable host:port of this node's ONET TCP listener, sent (with a proof-of-key signature)
        /// when registering with bootstrap servers so peers can connect. Leave empty for nodes that only dial out.
        /// </summary>
        public string AdvertisedAddress { get; set; } = "";

        /// <summary>
        /// Stable identifier for this node deployment, used to persist its ONET identity and peers through the
        /// storage provider across ephemeral restarts. Falls back to RAILWAY_SERVICE_ID; give each replica its own
        /// value when running more than one. The identity is only persisted when OASIS_ONET_STATE_KEY is set.
        /// </summary>
        public string InstanceId { get; set; } = "";

        /// <summary>Enable mDNS local-network peer discovery (Internal mode only).</summary>
        public bool EnableMDNS { get; set; } = true;

        /// <summary>
        /// Register this node with each bootstrap server on startup via POST /api/v1/onet/nodes/register,
        /// supplying NodeId and NodePublicKey so the server can verify future ECDSA-signed requests.
        /// </summary>
        public bool AutoRegisterOnBootstrap { get; set; } = true;

        /// <summary>
        /// Shared secret a caller sends in the X-ONET-API-Key header of POST /onet/nodes/register to register a node
        /// key and a NodeAddress this server will connect to. Empty means no caller can present a key; then only a
        /// Wizard, or a node whose address host is one of BootstrapServers, may register an address. Set a strong
        /// random value on bootstrap servers.
        /// </summary>
        public string ONETApiKey { get; set; } = "";

        /// <summary>
        /// Lets any caller register a node public key (without a NodeAddress) through POST /onet/nodes/register, so
        /// community nodes can authenticate their signed peer-exchange requests. Off by default: registration then
        /// needs ONETApiKey or a Wizard. Registering a NodeAddress always needs ONETApiKey, a Wizard or a bootstrap host.
        /// </summary>
        public bool AllowOpenNodeRegistration { get; set; } = false;

        /// <summary>
        /// Sent as X-ONET-API-Key when this node registers with each of BootstrapServers (their ONETApiKey). Only with a
        /// key does this node send its AdvertisedAddress; without one it registers its public key only.
        /// </summary>
        public string BootstrapApiKey { get; set; } = "";

        /// <summary>
        /// Starts the authenticated ONET application channel and hosts HyperDrive synchronization on this
        /// ONODE. Enable only on nodes whose default provider implements hosted sync and peer bindings.
        /// </summary>
        public bool EnableHyperDriveSyncHost { get; set; } = false;

        /// <summary>
        /// ProviderType names this node is explicitly permitted to advertise for remote ONET routing.
        /// A provider is advertised only when it is also registered, activated and healthy. Empty means
        /// no provider capabilities are remotely advertised.
        /// </summary>
        public List<string> RemotelyAdvertisedProviderTypes { get; set; } = new List<string>();

        /// <summary>Authenticated ONET node ids of peer capability registries used for signed-lease gossip.</summary>
        public List<string> CapabilityRegistryNodeIds { get; set; } = new List<string>();

        /// <summary>Minimum peer registry responses required for each reconciliation cycle.</summary>
        public int CapabilityRegistryQuorum { get; set; } = 1;

        /// <summary>Interval between capability-registry reconciliation cycles.</summary>
        public int CapabilityRegistryReconciliationSeconds { get; set; } = 30;
    }
}
