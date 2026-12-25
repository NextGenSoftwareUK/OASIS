using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using System.Text;
using System.Text.Json;
using System.Linq;
using System.Numerics;
using NextGenSoftware.OASIS.API.Core;
using NextGenSoftware.OASIS.API.Core.Holons;
using NextGenSoftware.OASIS.API.Core.Interfaces;
using NextGenSoftware.OASIS.API.Core.Enums;
using NextGenSoftware.OASIS.API.Core.Helpers;
using NextGenSoftware.OASIS.API.Core.Interfaces.STAR;
using NextGenSoftware.OASIS.API.Core.Objects.Wallets;
using NextGenSoftware.OASIS.API.Core.Interfaces.NFT.GeoSpatialNFT;
using NextGenSoftware.OASIS.API.Core.Interfaces.Search;
using NextGenSoftware.OASIS.API.Core.Objects.Search;
using NextGenSoftware.OASIS.API.Core.Interfaces.NFT.Requests;
using NextGenSoftware.OASIS.API.Core.Interfaces.NFT.Requests;
using NextGenSoftware.OASIS.API.Core.Interfaces.NFT.Response;
using NextGenSoftware.OASIS.API.Core.Interfaces.NFT.Responses;
using NextGenSoftware.OASIS.API.Core.Objects.NFT.Requests;
using NextGenSoftware.OASIS.API.Core.Interfaces.Wallet.Requests;
using NextGenSoftware.OASIS.API.Core.Interfaces.Wallet.Response;
using NextGenSoftware.OASIS.API.Core.Interfaces.Wallet.Responses;
using NextGenSoftware.OASIS.API.Core.Objects.Wallet.Responses;
using NextGenSoftware.OASIS.API.Core.Managers.Bridge.DTOs;
using NextGenSoftware.OASIS.API.Core.Managers.Bridge.Enums;
using NextGenSoftware.OASIS.Common;
using NextGenSoftware.Utilities;
using static NextGenSoftware.Utilities.KeyHelper;
using NextGenSoftware.OASIS.API.Core.Objects.Wallets.Response;
using NextGenSoftware.OASIS.API.Core.Interfaces.NFT;
using NextGenSoftware.OASIS.API.Core.Objects.NFT;
using System.Net.Http;
using NextGenSoftware.OASIS.API.Core.Managers;
using NextGenSoftware.OASIS.API.Core.Objects.Wallet.Responses;
using NextGenSoftware.OASIS.API.Core.Interfaces.Wallet.Response;
using Nethereum.Web3;
using Nethereum.Web3.Accounts;

namespace NextGenSoftware.OASIS.API.Providers.ChainLinkOASIS
{
    public class ChainLinkTransactionResponse : TransactionResponse
    {
        public string TransactionResult { get; set; }
        public string MemoText { get; set; }
        public string TransactionHash { get; set; }
        public bool Success { get; set; }
    }
    public partial class ChainLinkOASIS : OASISStorageProviderBase, IOASISStorageProvider, IOASISNETProvider, IOASISBlockchainStorageProvider, IOASISSmartContractProvider, IOASISNFTProvider, IOASISSuperStar
    {
        public bool CanBeNFTBridgeSource => true;
        public bool CanBeNFTBridgeDestination => true;

        /// <summary>Chainlink is an oracle network: it serves price feeds, VRF and Functions, and has no OASIS record store.
        /// Avatar and holon storage members fail explicitly instead of submitting oracle requests to a job that does not exist.</summary>
        private static OASISResult<T> NoRecordStore<T>()
        {
            var result = new OASISResult<T>();
            OASISErrorHandling.HandleError(ref result, "ChainLinkOASIS has no OASIS record store; Chainlink is an oracle network (price feeds, VRF, Functions).");
            return result;
        }

        private readonly HttpClient _httpClient;
        private string _rpcEndpoint;
        private readonly string _networkId;
        private string _chainId;
        private WalletManager _walletManager;
        private Web3 _web3Client;
        private Account _account;
        private bool _isActivated { get => IsProviderActivated; set => IsProviderActivated = value; }
        private string _contractAddress;

        public WalletManager WalletManager
        {
            get
            {
                if (_walletManager == null)
                    _walletManager = WalletManager.Instance;
                return _walletManager;
            }
            set => _walletManager = value;
        }

        public ChainLinkOASIS(string rpcEndpoint = "https://mainnet.infura.io/v3/YOUR_PROJECT_ID", string networkId = "1", string chainId = "0x1", WalletManager walletManager = null)
        {
            _rpcEndpoint = rpcEndpoint;
            _networkId = networkId;
            _chainId = chainId;
            _walletManager = walletManager;
            _httpClient = new HttpClient();
            _httpClient.BaseAddress = new Uri(_rpcEndpoint);

            this.ProviderName = "ChainLinkOASIS";
            this.ProviderDescription = "ChainLink Provider";
            this.ProviderType = new EnumValue<ProviderType>(Core.Enums.ProviderType.ChainLinkOASIS);
            this.ProviderCategory = new EnumValue<ProviderCategory>(Core.Enums.ProviderCategory.StorageAndNetwork);

            this.ProviderCapabilities.Add(new EnumValue<ProviderCategory>(Core.Enums.ProviderCategory.StorageAndNetwork));
            this.ProviderCapabilities.Add(new EnumValue<ProviderCategory>(Core.Enums.ProviderCategory.Blockchain));
        }

    }
}
