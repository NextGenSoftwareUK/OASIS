using System;
using System.Collections.Generic;
using System.Linq;
using System.Net.Http;
using System.Net.Http.Json;
using System.Text;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using NextGenSoftware.OASIS.API.Core;
using NextGenSoftware.OASIS.API.Core.Interfaces;
using NextGenSoftware.OASIS.API.Core.Enums;
using NextGenSoftware.OASIS.API.Core.Interfaces.Search;
using NextGenSoftware.OASIS.API.Core.Objects.Search;
using NextGenSoftware.OASIS.API.Core.Helpers;
using NextGenSoftware.OASIS.API.Core.Managers;
using NextGenSoftware.OASIS.API.Core.Managers.Bridge.DTOs;
using NextGenSoftware.OASIS.API.Core.Managers.Bridge.Enums;
using NextGenSoftware.OASIS.API.Core.Holons;
using NextGenSoftware.OASIS.API.Core.Interfaces.Wallet.Requests;
using NextGenSoftware.OASIS.API.Core.Interfaces.Wallet.Responses;
using NextGenSoftware.OASIS.API.Core.Objects.Wallet.Responses;
using NextGenSoftware.OASIS.API.Core.Interfaces.Wallet.Response;
using NextGenSoftware.OASIS.API.Core.Objects.Wallets;
using NextGenSoftware.OASIS.API.Core.Interfaces.NFT;
using NextGenSoftware.OASIS.API.Core.Interfaces.NFT.Requests;
using NextGenSoftware.OASIS.API.Core.Interfaces.NFT.Response;
using NextGenSoftware.OASIS.API.Core.Interfaces.NFT.Responses;
using NextGenSoftware.OASIS.API.Core.Objects.NFT.Requests;
using NextGenSoftware.OASIS.API.Core.Objects.NFT;
using NextGenSoftware.OASIS.API.Core.Objects.Wallets.Response;
using NextGenSoftware.OASIS.Common;
using NextGenSoftware.Utilities;
using System.Text.Json.Serialization;

namespace NextGenSoftware.OASIS.API.Providers.PolkadotOASIS
{
    public partial class PolkadotOASIS : NextGenSoftware.OASIS.Providers.Shared.KeyValueStorage.KeyValueStorageProviderBase, IOASISStorageProvider, IOASISNETProvider, IOASISBlockchainStorageProvider, IOASISSmartContractProvider, IOASISNFTProvider, IDisposable
    {
        public bool CanBeNFTBridgeSource => true;
        public bool CanBeNFTBridgeDestination => true;

        private readonly HttpClient _httpClient;
        private readonly string _rpcEndpoint;
        private readonly string _chainId;
        private readonly string _privateKey;
        private readonly string _bridgePoolAddress;
        private readonly PolkadotConfiguredRecordBackend _recordStorage;
        private readonly PolkadotNftConfiguration _nftConfiguration;
        private readonly PolkadotTokenEscrowConfiguration _tokenEscrowConfiguration;
        private bool _isActivated { get => IsProviderActivated; set => IsProviderActivated = value; }
        private bool _isDisposed;
        private int _rpcRequestId;
        private readonly SemaphoreSlim _lifecycleGate = new(1,1);
        public string ReportedChainName { get; private set; }
        public string ReportedGenesisHash { get; private set; }
        private WalletManager _walletManager;

        public WalletManager WalletManager
        {
            get
            {
                if (_walletManager == null)
                    _walletManager = new WalletManager(this, OASISDNA);
                return _walletManager;
            }
            set => _walletManager = value;
        }

        /// <summary>
        /// Initializes a new instance of the PolkadotOASIS provider
        /// </summary>
        /// <param name="rpcEndpoint">Polkadot RPC endpoint URL</param>
        /// <param name="chainId">Polkadot chain ID</param>
        /// <param name="privateKey">Private key for signing transactions</param>
        public PolkadotOASIS(string rpcEndpoint = "https://rpc.polkadot.io", string chainId = "polkadot", string privateKey = "")
            : this(rpcEndpoint, chainId, privateKey, null) { }

        /// <summary>Explicit pool destination; never inferred from the chain name or a fabricated address.</summary>
        public PolkadotOASIS(string rpcEndpoint, string chainId, string privateKey, string bridgePoolAddress)
            : this(rpcEndpoint, chainId, privateKey, bridgePoolAddress, PolkadotStorageConfiguration.FromEnvironment()) { }

        public PolkadotOASIS(string rpcEndpoint, string chainId, string privateKey, string bridgePoolAddress, PolkadotStorageConfiguration storage)
            : this(rpcEndpoint,chainId,privateKey,bridgePoolAddress,storage,PolkadotNftConfiguration.FromEnvironment()) { }

        public PolkadotOASIS(string rpcEndpoint,string chainId,string privateKey,string bridgePoolAddress,
            PolkadotStorageConfiguration storage,PolkadotNftConfiguration nft)
            : this(rpcEndpoint,chainId,privateKey,bridgePoolAddress,storage,nft,PolkadotTokenEscrowConfiguration.FromEnvironment()) { }

        public PolkadotOASIS(string rpcEndpoint,string chainId,string privateKey,string bridgePoolAddress,
            PolkadotStorageConfiguration storage,PolkadotNftConfiguration nft,PolkadotTokenEscrowConfiguration tokenEscrow)
            : this(new PolkadotConfiguredRecordBackend(storage),rpcEndpoint,chainId,privateKey,bridgePoolAddress,nft,tokenEscrow) { }

        private PolkadotOASIS(PolkadotConfiguredRecordBackend backend, string rpcEndpoint, string chainId, string privateKey, string bridgePoolAddress,PolkadotNftConfiguration nft,PolkadotTokenEscrowConfiguration tokenEscrow)
            : base(backend)
        {
            _recordStorage = backend;
            _nftConfiguration=nft;
            _tokenEscrowConfiguration=tokenEscrow;
            backend.Bind(configuration => CreateRecordBackend(configuration.ContractAccountId, configuration.CodeHash, configuration.OwnerAccountId), EnsureRecordActivation);
            this.ProviderName = "PolkadotOASIS";
            this.ProviderDescription = "Polkadot Provider - Multi-chain interoperability protocol";
            this.ProviderType = new EnumValue<ProviderType>(Core.Enums.ProviderType.PolkadotOASIS);
            this.ProviderCategory = new(Core.Enums.ProviderCategory.StorageAndNetwork);
            this.ProviderCapabilities.Add(new EnumValue<ProviderCategory>(Core.Enums.ProviderCategory.Blockchain));
            this.ProviderCapabilities.Add(new EnumValue<ProviderCategory>(Core.Enums.ProviderCategory.NFT));
            this.ProviderCapabilities.Add(new EnumValue<ProviderCategory>(Core.Enums.ProviderCategory.SmartContract));
            this.ProviderCapabilities.Add(new EnumValue<ProviderCategory>(Core.Enums.ProviderCategory.Storage));

            _rpcEndpoint = rpcEndpoint ?? throw new ArgumentNullException(nameof(rpcEndpoint));
            _chainId = chainId ?? throw new ArgumentNullException(nameof(chainId));
            if(string.IsNullOrWhiteSpace(chainId))throw new ArgumentException("A configured chain name or genesis hash is required.",nameof(chainId));
            _privateKey = privateKey;
            _bridgePoolAddress = bridgePoolAddress;
            _httpClient = new HttpClient
            {
                BaseAddress = new Uri(_rpcEndpoint)
            };
        }



    }

    }

    public class PolkadotTransactionResponse : ITransactionResponse
    {
        public string TransactionResult { get; set; }
        public string MemoText { get; set; }
}
