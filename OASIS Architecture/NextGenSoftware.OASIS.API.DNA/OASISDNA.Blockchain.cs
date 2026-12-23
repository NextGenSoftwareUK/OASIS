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
        /// <summary>RPC endpoint URL of the Bitcoin node the provider sends requests to.</summary>
        public string RpcEndpoint { get; set; } = "https://blockstream.info/api";
        /// <summary>Which Bitcoin network the provider connects to (for example mainnet or testnet).</summary>
        public string Network { get; set; } = "mainnet";
    }

    public class CardanoOASISProviderSettings : ProviderSettingsBase
    {
        /// <summary>RPC endpoint URL of the Cardano node the provider sends requests to.</summary>
        public string RpcEndpoint { get; set; } = "https://cardano-mainnet.blockfrost.io/api/v0";
        /// <summary>Identifier of the Cardano network the provider connects to.</summary>
        public string NetworkId { get; set; } = "mainnet";
        /// <summary>Identifier of the Cardano project the provider uses.</summary>
        public string ProjectId { get; set; }
    }

    public class PolkadotOASISProviderSettings : ProviderSettingsBase
    {
        /// <summary>RPC endpoint URL of the Polkadot node the provider sends requests to.</summary>
        public string RpcEndpoint { get; set; } = "wss://rpc.polkadot.io";
        /// <summary>Which Polkadot network the provider connects to (for example mainnet or testnet).</summary>
        public string Network { get; set; } = "polkadot";
        /// <summary>Genesis block hash of the Polkadot chain, used to check the node is on the expected network.</summary>
        public string GenesisHash { get; set; }
        /// <summary>Private key of the account the Polkadot provider signs transactions with. Secret: set per environment; never commit a real value.</summary>
        public string ChainPrivateKey { get; set; }
        /// <summary>Account id of the storage smart contract.</summary>
        public string StorageContractAccountId { get; set; }
        /// <summary>Code hash of the storage contract that must be deployed.</summary>
        public string StorageCodeHash { get; set; }
        /// <summary>Account id of the owner of the storage contract.</summary>
        public string StorageOwnerAccountId { get; set; }
    }

    public class BNBChainOASISProviderSettings : ProviderSettingsBase
    {
        /// <summary>RPC endpoint URL of the BNBChain node the provider sends requests to.</summary>
        public string RpcEndpoint { get; set; } = "https://bsc-dataseed.binance.org";
        /// <summary>Identifier of the BNBChain network the provider connects to.</summary>
        public string NetworkId { get; set; } = "56";
        /// <summary>Identifier of the BNBChain chain or network the provider connects to.</summary>
        public string ChainId { get; set; } = "0x38";
        /// <summary>Private key of the account the BNBChain provider signs transactions with. Secret: set per environment; never commit a real value.</summary>
        public string ChainPrivateKey { get; set; } = "";
        /// <summary>Address of the OASIS smart contract the BNBChain provider reads and writes holons through.</summary>
        public string ContractAddress { get; set; } = "";
    }

    public class FantomOASISProviderSettings : ProviderSettingsBase
    {
        /// <summary>RPC endpoint URL of the Fantom node the provider sends requests to.</summary>
        public string RpcEndpoint { get; set; } = "https://rpc.ftm.tools";
        /// <summary>Identifier of the Fantom network the provider connects to.</summary>
        public string NetworkId { get; set; } = "250";
        /// <summary>Identifier of the Fantom chain or network the provider connects to.</summary>
        public string ChainId { get; set; } = "0xfa";
    }

    public class OptimismOASISProviderSettings : ProviderSettingsBase
    {
        /// <summary>RPC endpoint URL of the Optimism node the provider sends requests to.</summary>
        public string RpcEndpoint { get; set; } = "https://mainnet.optimism.io";
        /// <summary>Identifier of the Optimism network the provider connects to.</summary>
        public string NetworkId { get; set; } = "10";
        /// <summary>Identifier of the Optimism chain or network the provider connects to.</summary>
        public string ChainId { get; set; } = "0xa";
    }

    public class ChainLinkOASISProviderSettings : ProviderSettingsBase
    {
        /// <summary>RPC endpoint URL of the ChainLink node the provider sends requests to.</summary>
        public string RpcEndpoint { get; set; } = "https://mainnet.infura.io/v3/YOUR_PROJECT_ID";
        /// <summary>Identifier of the ChainLink network the provider connects to.</summary>
        public string NetworkId { get; set; } = "1";
        /// <summary>Identifier of the ChainLink chain or network the provider connects to.</summary>
        public string ChainId { get; set; } = "0x1";
    }

    public class ElrondOASISProviderSettings : ProviderSettingsBase
    {
        /// <summary>RPC endpoint URL of the Elrond node the provider sends requests to.</summary>
        public string RpcEndpoint { get; set; } = "https://api.elrond.com";
        /// <summary>Which Elrond network the provider connects to (for example mainnet or testnet).</summary>
        public string Network { get; set; } = "mainnet";
        /// <summary>Identifier of the Elrond chain or network the provider connects to.</summary>
        public string ChainId { get; set; } = "1";
    }

    public class AptosOASISProviderSettings : ProviderSettingsBase
    {
        /// <summary>RPC endpoint URL of the Aptos node the provider sends requests to.</summary>
        public string RpcEndpoint { get; set; } = "https://api.mainnet.aptoslabs.com/v1";
        /// <summary>Which Aptos network the provider connects to (for example mainnet or testnet).</summary>
        public string Network { get; set; } = "mainnet";
        /// <summary>Identifier of the Aptos chain or network the provider connects to.</summary>
        public string ChainId { get; set; } = "1";
        /// <summary>Private key of the account the Aptos provider signs transactions with. Secret: set per environment; never commit a real value.</summary>
        public string PrivateKey { get; set; } = "";
        /// <summary>Address of the OASIS smart contract the Aptos provider reads and writes holons through.</summary>
        public string ContractAddress { get; set; } = "0x1";
    }

    public class TRONOASISProviderSettings : ProviderSettingsBase
    {
        /// <summary>Address of the storage smart contract on TRON.</summary>
        public string StorageContractAddress { get; set; } = "";
        /// <summary>Address of the account that owns the storage contract.</summary>
        public string StorageOwnerAddress { get; set; } = "";
        /// <summary>Name of the environment variable that holds the key the TRON storage contract calls are signed with. The key itself is never in the DNA.</summary>
        public string StorageSigningKeyEnvironmentVariable { get; set; } = "OASIS_TRON_STORAGE_PRIVATE_KEY";
        /// <summary>Name of the environment variable that holds the key used to encrypt data stored through the TRON provider. The key itself is never in the DNA.</summary>
        public string StorageEncryptionKeyEnvironmentVariable { get; set; } = "OASIS_TRON_STORAGE_ENCRYPTION_KEY";
        /// <summary>Fee limit, in SUN, set on each contract call.</summary>
        public long ContractFeeLimitSun { get; set; } = 100000000;
        /// <summary>Address of the OASIS smart contract the TRON provider reads and writes holons through.</summary>
        public string ContractAddress { get; set; } = "";
        /// <summary>Address of the bridge pool wallet.</summary>
        public string BridgePoolWalletAddress { get; set; } = "";
        /// <summary>Address of the escrow contract on TRON.</summary>
        public string EscrowContractAddress { get; set; } = "";
        public TronIdBoundEscrowSettings IdBoundTokenEscrow { get; set; }
        /// <summary>gRPC endpoint of the TRON full node.</summary>
        public string FullNodeGrpcEndpoint { get; set; } = "";
        /// <summary>gRPC endpoint of the TRON solidity node (confirmed state).</summary>
        public string SolidityNodeGrpcEndpoint { get; set; } = "";
        /// <summary>Genesis block id of the TRON network, used to check the node is on the expected network.</summary>
        public string GenesisBlockId { get; set; } = "";
        /// <summary>Name of the environment variable that holds the key the TRON provider signs with. The key itself is never in the DNA.</summary>
        public string SigningKeyEnvironmentVariable { get; set; } = "OASIS_TRON_PRIVATE_KEY";
        /// <summary>Name of the environment variable that holds the TRON API key. The key itself is never in the DNA.</summary>
        public string ApiKeyEnvironmentVariable { get; set; } = "OASIS_TRON_API_KEY";
        /// <summary>RPC endpoint URL of the TRON node the provider sends requests to.</summary>
        public string RpcEndpoint { get; set; } = "https://api.trongrid.io";
        /// <summary>Which TRON network the provider connects to (for example mainnet or testnet).</summary>
        public string Network { get; set; } = "mainnet";
        /// <summary>Identifier of the TRON chain or network the provider connects to.</summary>
        public string ChainId { get; set; } = "0x2b6653dc";
    }

    public class TronIdBoundEscrowSettings
    {
        /// <summary>Address of the OASIS smart contract the Tron provider reads and writes holons through.</summary>
        public string ContractAddress { get; set; }
        /// <summary>SHA-256 of the escrow contract runtime code that must be deployed at the address.</summary>
        public string RuntimeSha256 { get; set; }
    }

    public class HashgraphOASISProviderSettings : ProviderSettingsBase
    {
        /// <summary>Id of the Hedera account that holds bridge pool funds.</summary>
        public string BridgePoolAccountId { get; set; } = "";
        /// <summary>Name of the environment variable holding the bridge pool signing key. The key itself is never in the DNA.</summary>
        public string BridgePoolSigningKeyEnvironmentVariable { get; set; } = "OASIS_HEDERA_BRIDGE_POOL_PRIVATE_KEY";
        /// <summary>Id of the Hedera account raw transfers are made from.</summary>
        public string RawTransferAccountId { get; set; }
        /// <summary>Name of the environment variable holding the raw transfer signing key. The key itself is never in the DNA.</summary>
        public string RawTransferSigningKeyEnvironmentVariable { get; set; } = "OASIS_HEDERA_RAW_TRANSFER_PRIVATE_KEY";
        /// <summary>Id of the NFT escrow contract on Hedera.</summary>
        public string NftEscrowContractId { get; set; } = "";
        /// <summary>Hash of the NFT escrow contract runtime code that must be deployed.</summary>
        public string NftEscrowRuntimeCodeHash { get; set; } = "";
        /// <summary>Gas limit set on NFT escrow contract calls.</summary>
        public long NftEscrowGasLimit { get; set; }
        /// <summary>Largest fee, in tinybars, allowed for one NFT escrow contract call.</summary>
        public long NftEscrowMaxFeeTinybars { get; set; }
        /// <summary>Id of the token escrow contract on Hedera.</summary>
        public string TokenEscrowContractId { get; set; } = "";
        /// <summary>Token escrow protocol version the contract implements.</summary>
        public string TokenEscrowProtocol { get; set; } = "aggregate-v1";
        /// <summary>Hash of the token escrow contract runtime code that must be deployed.</summary>
        public string TokenEscrowRuntimeCodeHash { get; set; } = "";
        /// <summary>Gas limit set on token escrow contract calls.</summary>
        public long TokenEscrowGasLimit { get; set; }
        /// <summary>Largest fee, in tinybars, allowed for one token escrow contract call.</summary>
        public long TokenEscrowMaxFeeTinybars { get; set; }
        /// <summary>Id of the storage contract on Hedera.</summary>
        public string StorageContractId { get; set; } = "";
        /// <summary>Id of the Hedera account that pays for and signs storage contract calls.</summary>
        public string StorageOperatorAccountId { get; set; } = "";
        /// <summary>Key type of the storage signing key (for example ED25519 or ECDSA).</summary>
        public string StorageSigningKeyType { get; set; } = "der";
        /// <summary>Name of the environment variable that holds the key the Hashgraph storage contract calls are signed with. The key itself is never in the DNA.</summary>
        public string StorageSigningKeyEnvironmentVariable { get; set; } = "OASIS_HEDERA_STORAGE_PRIVATE_KEY";
        /// <summary>Name of the environment variable that holds the key used to encrypt data stored through the Hashgraph provider. The key itself is never in the DNA.</summary>
        public string StorageEncryptionKeyEnvironmentVariable { get; set; } = "OASIS_HEDERA_STORAGE_ENCRYPTION_KEY";
        /// <summary>Gas limit set on storage contract calls.</summary>
        public long StorageGasLimit { get; set; }
        /// <summary>Largest fee, in tinybars, allowed for one storage contract call.</summary>
        public long StorageMaxFeeTinybars { get; set; }
        // Optional admission ceilings; absence must not implicitly enable sponsored paid queries.
        public HashgraphStorageQueryPreparationSettings StorageQueryPreparation { get; set; }
        public System.Collections.Generic.Dictionary<string, string> ConsensusNodes { get; set; } = new();
        /// <summary>RPC endpoint URL of the Hashgraph node the provider sends requests to.</summary>
        public string RpcEndpoint { get; set; } = "https://mainnet-public.mirrornode.hedera.com/api/v1";
        /// <summary>Which Hashgraph network the provider connects to (for example mainnet or testnet).</summary>
        public string Network { get; set; } = "mainnet";
        /// <summary>Identifier of the Hashgraph chain or network the provider connects to.</summary>
        public string ChainId { get; set; } = "295";
    }

    public class HashgraphStorageQueryPreparationSettings
    {
        /// <summary>Hedera node account ids a prepared storage query may be sent to.</summary>
        public string[] AuthorizedNodeAccountIds { get; set; }
        /// <summary>Largest payment, in tinybars, allowed for one prepared query.</summary>
        public long MaxPaymentTinybars { get; set; }
        /// <summary>Largest transaction fee, in tinybars, allowed for one prepared query.</summary>
        public long MaxTransactionFeeTinybars { get; set; }
        /// <summary>How many requests one query preparation may issue.</summary>
        public int MaximumRequestsPerInvocation { get; set; } = 64;
        /// <summary>Longest wait, in milliseconds, for a prepared query to be persisted.</summary>
        public int PersistenceTimeoutMs { get; set; } = 10000;
    }

    public class AvalancheOASISProviderSettings : ProviderSettingsBase
    {
        /// <summary>RPC endpoint URL of the Avalanche node the provider sends requests to.</summary>
        public string RpcEndpoint { get; set; } = "https://api.avax.network/ext/bc/C/rpc";
        /// <summary>Identifier of the Avalanche network the provider connects to.</summary>
        public string NetworkId { get; set; } = "43114";
        /// <summary>Identifier of the Avalanche chain or network the provider connects to.</summary>
        public string ChainId { get; set; } = "0xa86a";
        /// <summary>Private key of the account the Avalanche provider signs transactions with. Secret: set per environment; never commit a real value.</summary>
        public string ChainPrivateKey { get; set; } = "";
        /// <summary>Address of the OASIS smart contract the Avalanche provider reads and writes holons through.</summary>
        public string ContractAddress { get; set; } = "";
    }

    public class CosmosIdBoundTokenEscrowSettings
    {
        /// <summary>Address of the OASIS smart contract the Cosmos provider reads and writes holons through.</summary>
        public string ContractAddress { get; set; } = "";
        /// <summary>SHA-256 of the escrow contract code that must be deployed.</summary>
        public string CodeSha256 { get; set; } = "";
    }

    public class CosmosBlockChainOASISProviderSettings : ProviderSettingsBase
    {
        /// <summary>Optional explicit per-transaction fee+tip ceilings: denomination to positive integer unit text.
        /// Absent means unconfigured; not a USD budget or sponsorship grant.</summary>
        public Dictionary<string,string> MaximumFeeUnitsByDenomination { get; set; }
        public CosmosIdBoundTokenEscrowSettings IdBoundTokenEscrow { get; set; }
        /// <summary>Name of the environment variable that holds the key used to encrypt data stored through the CosmosBlockChain provider. The key itself is never in the DNA.</summary>
        public string StorageEncryptionKeyEnvironmentVariable { get; set; } = "OASIS_COSMOS_STORAGE_ENCRYPTION_KEY";
        /// <summary>RPC endpoint URL of the CosmosBlockChain node the provider sends requests to.</summary>
        public string RpcEndpoint { get; set; } = "https://cosmos-rpc.polkachu.com";
        /// <summary>Which CosmosBlockChain network the provider connects to (for example mainnet or testnet).</summary>
        public string Network { get; set; } = "cosmos";
        /// <summary>Identifier of the CosmosBlockChain chain or network the provider connects to.</summary>
        public string ChainId { get; set; } = "cosmoshub-4";
        /// <summary>Private key of the account the CosmosBlockChain provider signs transactions with. Secret: set per environment; never commit a real value.</summary>
        public string PrivateKey { get; set; } = "";
        /// <summary>Address of the OASIS smart contract the CosmosBlockChain provider reads and writes holons through.</summary>
        public string ContractAddress { get; set; } = "";
        /// <summary>Bech32 address prefix of the Cosmos chain (for example cosmos).</summary>
        public string AddressPrefix { get; set; } = "cosmos";
        /// <summary>Gas price, with denom, used for transactions (for example 0.025uatom).</summary>
        public string GasPrice { get; set; } = "0.025uatom";
        /// <summary>Smallest-unit denomination of the chain native token.</summary>
        public string NativeDenom { get; set; } = "uatom";
        /// <summary>Decimal places between the native denom and one whole token.</summary>
        public int NativeDecimals { get; set; } = 6;
    }

    public class NEAROASISProviderSettings : ProviderSettingsBase
    {
        /// <summary>RPC endpoint URL of the NEAR node the provider sends requests to.</summary>
        public string RpcEndpoint { get; set; } = "https://rpc.mainnet.near.org";
        /// <summary>Which NEAR network the provider connects to (for example mainnet or testnet).</summary>
        public string Network { get; set; } = "mainnet";
        /// <summary>Identifier of the NEAR chain or network the provider connects to.</summary>
        public string ChainId { get; set; } = "mainnet";
        /// <summary>Address of the OASIS smart contract the NEAR provider reads and writes holons through.</summary>
        public string ContractAddress { get; set; } = "oasis.near";
        /// <summary>NEAR account id the provider acts as.</summary>
        public string AccountId { get; set; } = "";
        /// <summary>Private key of the account the NEAR provider signs transactions with. Secret: set per environment; never commit a real value.</summary>
        public string PrivateKey { get; set; } = "";
    }

    public class BaseOASISProviderSettings : ProviderSettingsBase
    {
        /// <summary>RPC endpoint URL of the Base node the provider sends requests to.</summary>
        public string RpcEndpoint { get; set; } = "https://mainnet.base.org";
        /// <summary>Identifier of the Base network the provider connects to.</summary>
        public string NetworkId { get; set; } = "8453";
        /// <summary>Identifier of the Base chain or network the provider connects to.</summary>
        public string ChainId { get; set; } = "0x2105";
        /// <summary>Private key of the account the Base provider signs transactions with. Secret: set per environment; never commit a real value.</summary>
        public string ChainPrivateKey { get; set; } = "";
        /// <summary>Address of the OASIS smart contract the Base provider reads and writes holons through.</summary>
        public string ContractAddress { get; set; } = "";
    }

    /// <summary>zkSync Era (EVM). The provider is not registered by the boot loader yet; the settings are kept so every DNA copy has them.</summary>
    public class ZkSyncOASISProviderSettings : ProviderSettingsBase
    {
        /// <summary>RPC endpoint URL of the ZkSync node the provider sends requests to.</summary>
        public string RpcEndpoint { get; set; } = "https://mainnet.era.zksync.io";
        /// <summary>Identifier of the ZkSync network the provider connects to.</summary>
        public string NetworkId { get; set; } = "mainnet";
        /// <summary>Identifier of the ZkSync chain or network the provider connects to.</summary>
        public string ChainId { get; set; } = "0x144";
        /// <summary>Private key of the account the ZkSync provider signs transactions with. Secret: set per environment; never commit a real value.</summary>
        public string ChainPrivateKey { get; set; } = "";
        /// <summary>Address of the OASIS smart contract the ZkSync provider reads and writes holons through.</summary>
        public string ContractAddress { get; set; } = "";
    }

    /// <summary>Linea (EVM). The provider is not registered by the boot loader yet; the settings are kept so every DNA copy has them.</summary>
    public class LineaOASISProviderSettings : ProviderSettingsBase
    {
        /// <summary>RPC endpoint URL of the Linea node the provider sends requests to.</summary>
        public string RpcEndpoint { get; set; } = "https://rpc.linea.build";
        /// <summary>Identifier of the Linea network the provider connects to.</summary>
        public string NetworkId { get; set; } = "mainnet";
        /// <summary>Identifier of the Linea chain or network the provider connects to.</summary>
        public string ChainId { get; set; } = "0xe708";
        /// <summary>Private key of the account the Linea provider signs transactions with. Secret: set per environment; never commit a real value.</summary>
        public string ChainPrivateKey { get; set; } = "";
        /// <summary>Address of the OASIS smart contract the Linea provider reads and writes holons through.</summary>
        public string ContractAddress { get; set; } = "";
    }

    /// <summary>Scroll (EVM). The provider is not registered by the boot loader yet; the settings are kept so every DNA copy has them.</summary>
    public class ScrollOASISProviderSettings : ProviderSettingsBase
    {
        /// <summary>RPC endpoint URL of the Scroll node the provider sends requests to.</summary>
        public string RpcEndpoint { get; set; } = "https://rpc.scroll.io";
        /// <summary>Identifier of the Scroll network the provider connects to.</summary>
        public string NetworkId { get; set; } = "mainnet";
        /// <summary>Identifier of the Scroll chain or network the provider connects to.</summary>
        public string ChainId { get; set; } = "0x82750";
        /// <summary>Private key of the account the Scroll provider signs transactions with. Secret: set per environment; never commit a real value.</summary>
        public string ChainPrivateKey { get; set; } = "";
        /// <summary>Address of the OASIS smart contract the Scroll provider reads and writes holons through.</summary>
        public string ContractAddress { get; set; } = "";
    }

    /// <summary>XRP Ledger. The provider is not registered by the boot loader yet; the settings are kept so every DNA copy has them.</summary>
    public class XRPLOASISProviderSettings : ProviderSettingsBase
    {
        /// <summary>RPC endpoint URL of the XRPL node the provider sends requests to.</summary>
        public string RpcEndpoint { get; set; } = "https://s1.ripple.com:51234";
        /// <summary>Which XRPL network the provider connects to (for example mainnet or testnet).</summary>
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
        /// <summary>Name of the environment variable that holds the key used to encrypt data stored through the Sui provider. The key itself is never in the DNA.</summary>
        public string StorageEncryptionKeyEnvironmentVariable { get; set; } = "OASIS_SUI_STORAGE_ENCRYPTION_KEY";
        /// <summary>RPC endpoint URL of the Sui node the provider sends requests to.</summary>
        public string RpcEndpoint { get; set; } = "https://fullnode.mainnet.sui.io:443";
        /// <summary>Which Sui network the provider connects to (for example mainnet or testnet).</summary>
        public string Network { get; set; } = "mainnet";
        /// <summary>Identifier of the Sui chain or network the provider connects to.</summary>
        public string ChainId { get; set; } = "";
        /// <summary>Private key of the account the Sui provider signs transactions with. Secret: set per environment; never commit a real value.</summary>
        public string PrivateKey { get; set; } = "";
        /// <summary>Address of the OASIS smart contract the Sui provider reads and writes holons through.</summary>
        public string ContractAddress { get; set; } = "";
        /// <summary>Object id of the storage object on Sui.</summary>
        public string StorageObjectId { get; set; } = "";
        /// <summary>Object id of the currency (coin) object on Sui.</summary>
        public string CurrencyObjectId { get; set; } = "";
    }

    public class SuiIdBoundTokenEscrowSettings
    {
        /// <summary>Object id of the escrow on Sui.</summary>
        public string EscrowObjectId { get; set; } = "";
    }

    public class MoralisOASISProviderSettings : ProviderSettingsBase
    {
        /// <summary>API key the Moralis provider authenticates with. Secret: set per environment; never commit a real value.</summary>
        public string ApiKey { get; set; }
        /// <summary>RPC endpoint URL of the Moralis node the provider sends requests to.</summary>
        public string RpcEndpoint { get; set; } = "https://speedy-nodes-nyc.moralis.io/YOUR_API_KEY/eth/mainnet";
        /// <summary>Which Moralis network the provider connects to (for example mainnet or testnet).</summary>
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
        /// <summary>RPC endpoint URL of the Telos node the provider sends requests to.</summary>
        public string RpcEndpoint { get; set; } = "https://api.telos.net";
        /// <summary>Which Telos network the provider connects to (for example mainnet or testnet).</summary>
        public string Network { get; set; } = "mainnet";
        /// <summary>Identifier of the Telos chain or network the provider connects to.</summary>
        public string ChainId { get; set; } = "4667b205c6838ef70ff7988f6e8257e8be0e1284a2f59699054a018f743b1d11";
        /// <summary>Name of the Telos account the provider acts as.</summary>
        public string AccountName { get; set; }
        /// <summary>Private key of the Telos account the provider signs transactions with. Secret: set per environment; never commit a real value.</summary>
        public string AccountPrivateKey { get; set; }
    }

    public class ActivityPubOASISProviderSettings : ProviderSettingsBase
    {
        /// <summary>Base URL of the ActivityPub server.</summary>
        public string BaseUrl { get; set; } = "https://mastodon.social";
        /// <summary>Explicit instance enrollment for native multi-status CQL reads.</summary>
        public bool EnableCqlStatusKeySets { get; set; }
        /// <summary>Optional server-owned token reference; never a requesting avatar's JWT.</summary>
        public string AccessTokenEnvironmentVariable { get; set; }
        /// <summary>User-Agent header sent on ActivityPub requests.</summary>
        public string UserAgent { get; set; } = "OASIS-ActivityPub-Provider/1.0";
        /// <summary>Accept header sent on ActivityPub requests (an ActivityStreams media type).</summary>
        public string AcceptHeader { get; set; } = "application/json";
        /// <summary>Longest wait, in seconds, for an ActivityPub request.</summary>
        public int TimeoutSeconds { get; set; } = 30;
        /// <summary>When true responses are cached.</summary>
        public bool EnableCaching { get; set; } = true;
        /// <summary>How long, in minutes, a cached response is kept.</summary>
        public int CacheExpirationMinutes { get; set; } = 15;
    }

    public class GoogleCloudOASISProviderSettings : ProviderSettingsBase
    {
        /// <summary>When true the GoogleCloud provider keeps earlier versions of a saved holon instead of overwriting it.</summary>
        public bool IsVersionControlEnabled { get; set; }
        /// <summary>Identifier of the GoogleCloud project the provider uses.</summary>
        public string ProjectId { get; set; } = "oasis-project";
        /// <summary>Name of the GoogleCloud bucket the provider stores objects in.</summary>
        public string BucketName { get; set; } = "oasis-storage";
        /// <summary>Path to the Google Cloud service account credentials file.</summary>
        public string CredentialsPath { get; set; }
        /// <summary>Id of the Firestore database the provider uses.</summary>
        public string FirestoreDatabaseId { get; set; } = "(default)";
        /// <summary>Id of the BigQuery dataset the provider uses.</summary>
        public string BigQueryDatasetId { get; set; } = "oasis_data";
        /// <summary>When true Cloud Storage is used.</summary>
        public bool EnableStorage { get; set; } = true;
        /// <summary>When true Firestore is used.</summary>
        public bool EnableFirestore { get; set; } = true;
        /// <summary>When true BigQuery is used.</summary>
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
        /// Shared secret required in the X-ONET-API-Key header for POST /onet/nodes/register.
        /// If empty, the check is skipped (open registration). Set a strong random value in production.
        /// </summary>
        public string ONETApiKey { get; set; } = "";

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
