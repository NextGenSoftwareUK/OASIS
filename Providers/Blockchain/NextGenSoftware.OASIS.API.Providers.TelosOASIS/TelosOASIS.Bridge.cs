using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using System.Net.Http;
using System.Text;
using System.Text.Json;
using System.Globalization;
using EOSNewYork.EOSCore.Response.API;
using NextGenSoftware.OASIS.API.Core;
using NextGenSoftware.OASIS.API.Core.Interfaces;
using NextGenSoftware.OASIS.API.Core.Enums;
using NextGenSoftware.OASIS.API.Core.Managers;
using NextGenSoftware.OASIS.API.Core.Helpers;
using NextGenSoftware.OASIS.API.Providers.EOSIOOASIS.Entities.DTOs.GetAccount;
using NextGenSoftware.OASIS.API.Core.Interfaces.NFT;
using NextGenSoftware.OASIS.API.Core.Interfaces.NFT.GeoSpatialNFT;
using NextGenSoftware.OASIS.API.Core.Interfaces.Search;
using NextGenSoftware.OASIS.API.Core.Objects.Search;
using NextGenSoftware.OASIS.API.Core.Interfaces.NFT.GeoSpatialNFT.Request;
using NextGenSoftware.OASIS.API.Core.Interfaces.NFT.Requests;
using NextGenSoftware.OASIS.API.Core.Interfaces.NFT.Requests;
using NextGenSoftware.OASIS.API.Core.Interfaces.NFT.Response;
using NextGenSoftware.OASIS.API.Core.Interfaces.NFT.Responses;
using NextGenSoftware.OASIS.API.Core.Objects.NFT.Requests;
using NextGenSoftware.OASIS.API.Core.Objects.Wallets.Response;
using NextGenSoftware.OASIS.API.Core.Managers.Bridge.DTOs;
using NextGenSoftware.OASIS.API.Core.Managers.Bridge.Enums;
using NextGenSoftware.OASIS.Common;
using NextGenSoftware.Utilities;
using NextGenSoftware.OASIS.API.Core.Holons;
using NextGenSoftware.OASIS.API.Core.Interfaces.Wallet.Responses;
using NextGenSoftware.OASIS.API.Core.Interfaces.Wallet.Requests;
using NextGenSoftware.OASIS.API.Core.Interfaces.Wallet.Response;
using NextGenSoftware.OASIS.API.Core.Objects.Wallet.Requests;
using NextGenSoftware.OASIS.API.Core.Objects.Wallet.Responses;
using System.Threading;

namespace NextGenSoftware.OASIS.API.Providers.TelosOASIS
{
    public partial class TelosOASIS
    {
        // Telos is an EOSIO chain with the same keys, so the EOSIO client makes and restores them, and its errors are the result.

        public async Task<OASISResult<IKeyPairAndWallet>> GenerateKeyPairAsync()
        {
            OASISResult<bool> activated = IsProviderActivated ? new OASISResult<bool>(true) : await ActivateProviderAsync();

            if (activated.IsError)
            {
                var result = new OASISResult<IKeyPairAndWallet>();
                OASISErrorHandling.HandleError(ref result, $"Failed to activate Telos provider: {activated.Message}");
                return result;
            }

            return await EOSIOOASIS.GenerateKeyPairAsync();
        }

        public OASISResult<IKeyPairAndWallet> GenerateKeyPair()
        {
            return GenerateKeyPairAsync().Result;
        }

        /// <summary>
        /// Creates a key pair. EOSIO chains have no seed-phrase standard: the private key is the recovery secret, so it is returned as the
        /// "seed phrase" and is what <see cref="RestoreAccountAsync"/> accepts. An on-chain account name must still be created and linked to
        /// the public key separately.
        /// </summary>
        public Task<OASISResult<(string PublicKey, string PrivateKey, string SeedPhrase)>> CreateAccountAsync(CancellationToken token = default)
            => EOSIOOASIS.CreateAccountAsync(token);

        /// <summary>Restores a key from its private key (WIF, or PVT_K1_ form). Any other input is refused.</summary>
        public Task<OASISResult<(string PublicKey, string PrivateKey)>> RestoreAccountAsync(string seedPhrase, CancellationToken token = default)
            => EOSIOOASIS.RestoreAccountAsync(seedPhrase, token);

        public Task<OASISResult<BridgeTransactionResponse>> WithdrawAsync(decimal amount, string senderAccountAddress, string senderPrivateKey) => EOSIOOASIS.WithdrawAsync(amount, senderAccountAddress, senderPrivateKey);

        public Task<OASISResult<BridgeTransactionResponse>> DepositAsync(decimal amount, string receiverAccountAddress) => EOSIOOASIS.DepositAsync(amount, receiverAccountAddress);

        public Task<OASISResult<BridgeTransactionStatus>> GetTransactionStatusAsync(string transactionHash, CancellationToken token = default) => EOSIOOASIS.GetTransactionStatusAsync(transactionHash, token);

        OASISResult<IWeb3NFT> IOASISNFTProvider.LoadOnChainNFTData(string nftTokenAddress)
        {
            return LoadOnChainNFTDataAsync(nftTokenAddress).Result;
        }

        async Task<OASISResult<IWeb3NFT>> IOASISNFTProvider.LoadOnChainNFTDataAsync(string nftTokenAddress)
        {
            var result = new OASISResult<IWeb3NFT>();
            try
            {
                if (!IsProviderActivated)
                {
                    var activateResult = await ActivateProviderAsync();
                    if (activateResult.IsError)
                    {
                        OASISErrorHandling.HandleError(ref result, $"Failed to activate Telos provider: {activateResult.Message}");
                        return result;
                    }
                }

                // Delegate to EOSIOOASIS for loading NFT data
                var eosResult = await _eosioOASIS?.LoadOnChainNFTDataAsync(nftTokenAddress);
                if (eosResult != null && !eosResult.IsError)
                {
                    result.Result = eosResult.Result as IWeb3NFT;
                    result.IsError = false;
                    result.Message = "NFT data loaded successfully from Telos";
                }
                else
                {
                    OASISErrorHandling.HandleError(ref result, $"Failed to load NFT data: {eosResult?.Message ?? "Unknown error"}");
                }
            }
            catch (Exception ex)
            {
                OASISErrorHandling.HandleError(ref result, $"Error loading NFT data from Telos: {ex.Message}", ex);
            }
            return result;
        }


        public override OASISResult<ISearchResults> Search(ISearchParams searchParams, bool loadChildren = true, bool recursive = true, int maxChildDepth = 0, bool continueOnError = true, int version = 0)
            => _eosioOASIS.Search(searchParams, loadChildren, recursive, maxChildDepth, continueOnError, version);

        public override Task<OASISResult<bool>> ImportAsync(IEnumerable<IHolon> holons)
            => _eosioOASIS.ImportAsync(holons);

        public override OASISResult<bool> Import(IEnumerable<IHolon> holons)
            => _eosioOASIS.Import(holons);

        public override Task<OASISResult<IEnumerable<IHolon>>> ExportAllAsync(int version = 0)
            => _eosioOASIS.ExportAllAsync(version);

        public override OASISResult<IEnumerable<IHolon>> ExportAll(int version = 0)
            => _eosioOASIS.ExportAll(version);

        public override Task<OASISResult<IEnumerable<IHolon>>> ExportAllDataForAvatarByIdAsync(Guid avatarId, int version = 0)
            => _eosioOASIS.ExportAllDataForAvatarByIdAsync(avatarId, version);

        public override OASISResult<IEnumerable<IHolon>> ExportAllDataForAvatarById(Guid avatarId, int version = 0)
            => _eosioOASIS.ExportAllDataForAvatarById(avatarId, version);

        public override Task<OASISResult<IEnumerable<IHolon>>> ExportAllDataForAvatarByUsernameAsync(string avatarUsername, int version = 0)
            => _eosioOASIS.ExportAllDataForAvatarByUsernameAsync(avatarUsername, version);

        public override OASISResult<IEnumerable<IHolon>> ExportAllDataForAvatarByUsername(string avatarUsername, int version = 0)
            => _eosioOASIS.ExportAllDataForAvatarByUsername(avatarUsername, version);

        public override Task<OASISResult<IEnumerable<IHolon>>> ExportAllDataForAvatarByEmailAsync(string avatarEmailAddress, int version = 0)
            => _eosioOASIS.ExportAllDataForAvatarByEmailAsync(avatarEmailAddress, version);

        public override OASISResult<IEnumerable<IHolon>> ExportAllDataForAvatarByEmail(string avatarEmailAddress, int version = 0)
            => _eosioOASIS.ExportAllDataForAvatarByEmail(avatarEmailAddress, version);


        /// <summary>
        /// Parse Telos blockchain response to Avatar object
        /// </summary>
    }
}
