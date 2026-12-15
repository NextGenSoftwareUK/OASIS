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
using NextGenSoftware.OASIS.API.Providers.Web3CoreOASIS;
namespace NextGenSoftware.OASIS.API.Providers.ChainLinkOASIS
{
    /// <summary>
    /// Token, NFT and bridge operations. Chainlink is an oracle network that runs on ordinary EVM chains, so these operations
    /// are the shared Web3Core implementation (signed transactions over this provider's own RPC), exactly as Base, Ronin and
    /// the other EVM providers do. They need a signing key and the deployed OASIS storage contract; without them each call
    /// returns a clear error and sends nothing.
    /// </summary>
    public partial class ChainLinkOASIS
    {
        private string _evmPrivateKey;
        private string _evmStorageContract;
        private Web3CoreOASISBaseProvider _evm;
        private readonly SemaphoreSlim _evmGate = new(1, 1);

        /// <summary>Signing key for the EVM token, NFT and bridge operations (set with the storage contract before the first call).</summary>
        public void ConfigureEvm(string chainPrivateKey, string storageContractAddress)
        {
            _evmPrivateKey = chainPrivateKey;
            _evmStorageContract = storageContractAddress;
            _evm = null;
            // Avatar and holon records live in the OASIS storage contract; Chainlink itself holds none.
            _store = new Web3CoreOASISBaseProvider(_rpcEndpoint, chainPrivateKey, storageContractAddress, ParseChainId(_chainId)) { ProviderName = ProviderName, ProviderType = ProviderType };
        }

        private Web3CoreOASISBaseProvider _store;

        /// <summary>As <see cref="ConfigureEvm(string, string)"/>, for a chain other than the one the provider was created with.</summary>
        public ChainLinkOASIS ConfigureEvm(string rpcUrl, string chainPrivateKey, string storageContractAddress, BigInteger chainId)
        {
            if (string.IsNullOrWhiteSpace(rpcUrl) || string.IsNullOrWhiteSpace(chainPrivateKey) || string.IsNullOrWhiteSpace(storageContractAddress) || chainId <= 0)
                throw new ArgumentException("An RPC URL, signing key, storage contract address and chain id are required.");
            _rpcEndpoint = rpcUrl;
            _chainId = chainId.ToString();
            ConfigureEvm(chainPrivateKey, storageContractAddress);
            return this;
        }

        private static BigInteger ParseChainId(string chainId)
        {
            if (string.IsNullOrWhiteSpace(chainId)) return BigInteger.One;
            var text = chainId.Trim();
            return text.StartsWith("0x", StringComparison.OrdinalIgnoreCase)
                ? BigInteger.Parse("0" + text[2..], System.Globalization.NumberStyles.HexNumber)
                : BigInteger.Parse(text);
        }

        private async Task<OASISResult<Web3CoreOASISBaseProvider>> EvmAsync()
        {
            var result = new OASISResult<Web3CoreOASISBaseProvider>();
            if (string.IsNullOrWhiteSpace(_evmPrivateKey) || string.IsNullOrWhiteSpace(_evmStorageContract))
            {
                OASISErrorHandling.HandleError(ref result, "ChainLinkOASIS needs a signing key and the OASIS storage contract address for token, NFT and bridge operations: call ConfigureEvm(chainPrivateKey, storageContractAddress).");
                return result;
            }
            await _evmGate.WaitAsync();
            try
            {
                if (_evm == null)
                {
                    var core = new Web3CoreOASISBaseProvider(_rpcEndpoint, _evmPrivateKey, _evmStorageContract, ParseChainId(_chainId)) { ProviderName = ProviderName, ProviderType = ProviderType };
                    var activation = await core.ActivateProviderAsync();
                    if (activation.IsError)
                    {
                        OASISErrorHandling.HandleError(ref result, activation.Message, activation.Exception);
                        return result;
                    }
                    _evm = core;
                }
                result.Result = _evm;
            }
            finally { _evmGate.Release(); }
            return result;
        }

        private async Task<OASISResult<T>> ViaEvm<T>(Func<Web3CoreOASISBaseProvider, Task<OASISResult<T>>> operation)
        {
            var evm = await EvmAsync();
            if (evm.IsError)
            {
                var failed = new OASISResult<T>();
                OASISErrorHandling.HandleError(ref failed, evm.Message, evm.Exception);
                return failed;
            }
            return await operation(evm.Result);
        }

        public OASISResult<ITransactionResponse> MintToken(IMintWeb3TokenRequest request) => MintTokenAsync(request).GetAwaiter().GetResult();
        public Task<OASISResult<ITransactionResponse>> MintTokenAsync(IMintWeb3TokenRequest request) => ViaEvm(e => e.MintTokenAsync(request));
        public OASISResult<ITransactionResponse> BurnToken(IBurnWeb3TokenRequest request) => BurnTokenAsync(request).GetAwaiter().GetResult();
        public Task<OASISResult<ITransactionResponse>> BurnTokenAsync(IBurnWeb3TokenRequest request) => ViaEvm(e => e.BurnTokenAsync(request));
        public OASISResult<ITransactionResponse> LockToken(ILockWeb3TokenRequest request) => LockTokenAsync(request).GetAwaiter().GetResult();
        public Task<OASISResult<ITransactionResponse>> LockTokenAsync(ILockWeb3TokenRequest request) => ViaEvm(e => e.LockTokenAsync(request));
        public OASISResult<ITransactionResponse> UnlockToken(IUnlockWeb3TokenRequest request) => UnlockTokenAsync(request).GetAwaiter().GetResult();
        public Task<OASISResult<ITransactionResponse>> UnlockTokenAsync(IUnlockWeb3TokenRequest request) => ViaEvm(e => e.UnlockTokenAsync(request));
        public Task<OASISResult<BridgeTransactionResponse>> WithdrawAsync(decimal amount, string senderAccountAddress, string senderPrivateKey) => ViaEvm(e => e.WithdrawAsync(amount, senderAccountAddress, senderPrivateKey));
        public Task<OASISResult<BridgeTransactionResponse>> DepositAsync(decimal amount, string receiverAccountAddress) => ViaEvm(e => e.DepositAsync(amount, receiverAccountAddress));
        public OASISResult<IWeb3NFTTransactionResponse> MintNFT(IMintWeb3NFTRequest request) => MintNFTAsync(request).GetAwaiter().GetResult();
        public Task<OASISResult<IWeb3NFTTransactionResponse>> MintNFTAsync(IMintWeb3NFTRequest request) => ViaEvm(e => e.MintNFTAsync(request));
        public OASISResult<IWeb3NFTTransactionResponse> BurnNFT(IBurnWeb3NFTRequest request) => BurnNFTAsync(request).GetAwaiter().GetResult();
        public Task<OASISResult<IWeb3NFTTransactionResponse>> BurnNFTAsync(IBurnWeb3NFTRequest request) => ViaEvm(e => e.BurnNFTAsync(request));
        public OASISResult<IWeb3NFT> LoadOnChainNFTData(string nftTokenAddress) => LoadOnChainNFTDataAsync(nftTokenAddress).GetAwaiter().GetResult();
        public Task<OASISResult<IWeb3NFT>> LoadOnChainNFTDataAsync(string nftTokenAddress) => ViaEvm(e => e.LoadOnChainNFTDataAsync(nftTokenAddress));
        public Task<OASISResult<BridgeTransactionResponse>> DepositNFTAsync(string nftTokenAddress, string tokenId, string receiverAccountAddress, string sourceTransactionHash = null) => ViaEvm(e => e.DepositNFTAsync(nftTokenAddress, tokenId, receiverAccountAddress, sourceTransactionHash));
    }
}
