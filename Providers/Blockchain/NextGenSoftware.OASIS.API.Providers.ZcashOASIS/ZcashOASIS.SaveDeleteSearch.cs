using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using NextGenSoftware.OASIS.API.Core;
using NextGenSoftware.OASIS.API.Core.Enums;
using NextGenSoftware.OASIS.API.Core.Helpers;
using NextGenSoftware.OASIS.API.Core.Holons;
using NextGenSoftware.OASIS.API.Core.Interfaces;
using NextGenSoftware.OASIS.API.Core.Interfaces.Avatar;
using NextGenSoftware.OASIS.API.Core.Interfaces.NFT;
using NextGenSoftware.OASIS.API.Core.Interfaces.Wallet.Requests;
using NextGenSoftware.OASIS.API.Core.Interfaces.Wallet.Responses;
using NextGenSoftware.OASIS.API.Core.Objects.Wallet.Responses;
using NextGenSoftware.OASIS.API.Core.Managers.Bridge.DTOs;
using NextGenSoftware.OASIS.API.Core.Managers.Bridge.Enums;
using NextGenSoftware.OASIS.Common;
using NextGenSoftware.Utilities;
using NextGenSoftware.OASIS.API.Core.Interfaces.Search;
using NextGenSoftware.OASIS.API.Core.Objects;
using NextGenSoftware.OASIS.API.Core.Objects.Avatar;
using NextGenSoftware.OASIS.API.Core.Objects.Search;
using Newtonsoft.Json;
using NextGenSoftware.OASIS.API.Providers.ZcashOASIS.Infrastructure.Services.Zcash;
using NextGenSoftware.OASIS.API.Providers.ZcashOASIS.Models;
using NextGenSoftware.OASIS.API.Core.Managers;

namespace NextGenSoftware.OASIS.API.Providers.ZcashOASIS
{
    public partial class ZcashOASIS
    {

        // zcashd signs with its own wallet, which belongs to the operator and not to an avatar. A transfer made for a caller would spend
        // the operator's funds, so every operation that would move tokens refuses.
        internal const string UnsupportedReason = "The node's wallet belongs to the operator, and OASIS cannot sign with an avatar's own Zcash key yet.";

        private static OASISResult<T> Unsupported<T>(string operation) => UnsupportedProviderOperation.Refuse<T>(nameof(ZcashOASIS), operation, UnsupportedReason);

        private static OASISResult<BridgeTransactionResponse> UnsupportedBridge(string operation) => UnsupportedProviderOperation.RefuseBridge(nameof(ZcashOASIS), operation, UnsupportedReason);

        public OASISResult<ITransactionResponse> SendToken(ISendWeb3TokenRequest request) => Unsupported<ITransactionResponse>("send a token");

        public Task<OASISResult<ITransactionResponse>> SendTokenAsync(ISendWeb3TokenRequest request) => Task.FromResult(SendToken(request));

        public OASISResult<ITransactionResponse> MintToken(IMintWeb3TokenRequest request) => Unsupported<ITransactionResponse>("mint a token");

        public Task<OASISResult<ITransactionResponse>> MintTokenAsync(IMintWeb3TokenRequest request) => Task.FromResult(MintToken(request));

        public OASISResult<ITransactionResponse> BurnToken(IBurnWeb3TokenRequest request) => Unsupported<ITransactionResponse>("burn a token");

        public Task<OASISResult<ITransactionResponse>> BurnTokenAsync(IBurnWeb3TokenRequest request) => Task.FromResult(BurnToken(request));

        public OASISResult<ITransactionResponse> LockToken(ILockWeb3TokenRequest request) => Unsupported<ITransactionResponse>("lock a token");

        public Task<OASISResult<ITransactionResponse>> LockTokenAsync(ILockWeb3TokenRequest request) => Task.FromResult(LockToken(request));

        public OASISResult<ITransactionResponse> UnlockToken(IUnlockWeb3TokenRequest request) => Unsupported<ITransactionResponse>("unlock a token");

        public Task<OASISResult<ITransactionResponse>> UnlockTokenAsync(IUnlockWeb3TokenRequest request) => Task.FromResult(UnlockToken(request));

        public OASISResult<double> GetBalance(IGetWeb3WalletBalanceRequest request)
        {
            return GetBalanceAsync(request).Result;
        }

        public async Task<OASISResult<double>> GetBalanceAsync(IGetWeb3WalletBalanceRequest request)
        {
            var result = new OASISResult<double>();
            if (!IsProviderActivated)
            {
                var activateResult = await ActivateProviderAsync();
                if (activateResult.IsError)
                {
                    OASISErrorHandling.HandleError(ref result, $"Failed to activate Zcash provider: {activateResult.Message}");
                    return result;
                }
            }
            if (string.IsNullOrEmpty(request.WalletAddress))
            {
                OASISErrorHandling.HandleError(ref result, "Wallet address is required");
                return result;
            }

            // Get Zcash balance using RPC client
            var balanceResult = await _rpcClient.GetBalanceAsync(request.WalletAddress);
            
            if (balanceResult.IsError)
            {
                OASISErrorHandling.HandleError(ref result, $"Error getting balance: {balanceResult.Message}");
                return result;
            }

            result.Result = (double)balanceResult.Result;
            result.IsError = false;
            result.Message = "Balance retrieved successfully";
            return result;
        }

        public OASISResult<IList<IWalletTransaction>> GetTransactions(IGetWeb3TransactionsRequest request)
        {
            return GetTransactionsAsync(request).Result;
        }

        public async Task<OASISResult<IList<IWalletTransaction>>> GetTransactionsAsync(IGetWeb3TransactionsRequest request)
        {
            var result = new OASISResult<IList<IWalletTransaction>>();
            if (!IsProviderActivated)
            {
                var activateResult = await ActivateProviderAsync();
                if (activateResult.IsError)
                {
                    OASISErrorHandling.HandleError(ref result, $"Failed to activate Zcash provider: {activateResult.Message}");
                    return result;
                }
            }
            if (string.IsNullOrEmpty(request.WalletAddress))
            {
                OASISErrorHandling.HandleError(ref result, "Wallet address is required");
                return result;
            }

            // Query Zcash transaction history using RPC
            // Note: Zcash privacy features may limit transaction visibility
            var transactions = new List<IWalletTransaction>();
            
            // Zcash RPC doesn't have a direct "listtransactions" for shielded addresses
            // Would need to use z_listreceivedbyaddress or similar methods
            // For now, return empty list with note about privacy limitations
            result.Result = transactions;
            result.IsError = false;
            result.Message = "Zcash transaction history retrieval is limited due to privacy features. Use viewing keys for shielded transactions.";
            return result;
        }

        public OASISResult<IKeyPairAndWallet> GenerateKeyPair()
        {
            return GenerateKeyPairAsync().Result;
        }

        public async Task<OASISResult<IKeyPairAndWallet>> GenerateKeyPairAsync()
        {
            // Call the overloaded version with null request
            return await GenerateKeyPairAsync(null);
        }

        public OASISResult<IKeyPairAndWallet> GenerateKeyPair(IGetWeb3WalletBalanceRequest request)
        {
            return GenerateKeyPairAsync(request).Result;
        }

        public async Task<OASISResult<IKeyPairAndWallet>> GenerateKeyPairAsync(IGetWeb3WalletBalanceRequest request)
        {
            var result = new OASISResult<IKeyPairAndWallet>();
            if (!IsProviderActivated)
            {
                var activateResult = await ActivateProviderAsync();
                if (activateResult.IsError)
                {
                    OASISErrorHandling.HandleError(ref result, $"Failed to activate Zcash provider: {activateResult.Message}");
                    return result;
                }
            }
            // A new Sapling address from the node wallet, returned with the spending key that actually controls it
            // (z_exportkey) and its viewing key. The previous code paired the address with an unrelated random
            // Bitcoin key, so the "private key" could never spend funds sent to the address.
            var address = await _rpcClient.GetNewShieldedAddressAsync();
            if (address.IsError)
            {
                OASISErrorHandling.HandleError(ref result, $"Error creating a Zcash Sapling address: {address.Message}", address.Exception);
                return result;
            }
            var spendingKey = await _rpcClient.ExportSpendingKeyAsync(address.Result);
            if (spendingKey.IsError)
            {
                OASISErrorHandling.HandleError(ref result, $"The node created {address.Result} but would not export its spending key: {spendingKey.Message}", spendingKey.Exception);
                return result;
            }
            var viewingKey = await _rpcClient.ExportShieldedViewingKeyAsync(address.Result);
            if (viewingKey.IsError)
            {
                OASISErrorHandling.HandleError(ref result, $"The node would not export the viewing key for {address.Result}: {viewingKey.Message}", viewingKey.Exception);
                return result;
            }
            result.Result = new KeyHelper.KeyPairAndWallet
            {
                PrivateKey = spendingKey.Result,
                PublicKey = viewingKey.Result,
                WalletAddressLegacy = address.Result
            };
            result.Message = "Zcash Sapling address created with its spending and viewing keys.";
            return result;
        }



        public OASISResult<IEnumerable<IAvatar>> GetAvatarsNearMe(long geoLat, long geoLong, int radiusInMeters)
        {
            var result = new OASISResult<IEnumerable<IAvatar>>();
            if (!IsProviderActivated)
            {
                var activateResult = ActivateProviderAsync().GetAwaiter().GetResult();
                if (activateResult.IsError)
                {
                    OASISErrorHandling.HandleError(ref result, $"Failed to activate Zcash provider: {activateResult.Message}");
                    return result;
                }
            }

            try
            {
                var avatarsResult = LoadAllAvatars();
                if (avatarsResult.IsError || avatarsResult.Result == null)
                {
                    OASISErrorHandling.HandleError(ref result, $"Error loading avatars: {avatarsResult.Message}");
                    return result;
                }

                var centerLat = geoLat / 1e6d;
                var centerLng = geoLong / 1e6d;
                var nearby = new List<IAvatar>();

                foreach (var avatar in avatarsResult.Result)
                {
                    if (avatar.MetaData != null &&
                        avatar.MetaData.TryGetValue("Latitude", out var latObj) &&
                        avatar.MetaData.TryGetValue("Longitude", out var lngObj) &&
                        double.TryParse(latObj?.ToString(), out var lat) &&
                        double.TryParse(lngObj?.ToString(), out var lng))
                    {
                        var distance = GeoHelper.CalculateDistance(centerLat, centerLng, lat, lng);
                        if (distance <= radiusInMeters)
                            nearby.Add(avatar);
                    }
                }

                result.Result = nearby;
                result.IsError = false;
                result.Message = $"Found {nearby.Count} avatars within {radiusInMeters}m";
            }
            catch (Exception ex)
            {
                OASISErrorHandling.HandleError(ref result, $"Error getting avatars near me from Zcash: {ex.Message}", ex);
            }
            return result;
        }

        public OASISResult<IEnumerable<IHolon>> GetHolonsNearMe(long geoLat, long geoLong, int radiusInMeters, HolonType Type)
        {
            var result = new OASISResult<IEnumerable<IHolon>>();
            if (!IsProviderActivated)
            {
                var activateResult = ActivateProviderAsync().GetAwaiter().GetResult();
                if (activateResult.IsError)
                {
                    OASISErrorHandling.HandleError(ref result, $"Failed to activate Zcash provider: {activateResult.Message}");
                    return result;
                }
            }

            try
            {
                var holonsResult = LoadAllHolons(Type);
                if (holonsResult.IsError || holonsResult.Result == null)
                {
                    OASISErrorHandling.HandleError(ref result, $"Error loading holons: {holonsResult.Message}");
                    return result;
                }

                var centerLat = geoLat / 1e6d;
                var centerLng = geoLong / 1e6d;
                var nearby = new List<IHolon>();

                foreach (var holon in holonsResult.Result)
                {
                    if (holon.MetaData != null &&
                        holon.MetaData.TryGetValue("Latitude", out var latObj) &&
                        holon.MetaData.TryGetValue("Longitude", out var lngObj) &&
                        double.TryParse(latObj?.ToString(), out var lat) &&
                        double.TryParse(lngObj?.ToString(), out var lng))
                    {
                        var distance = GeoHelper.CalculateDistance(centerLat, centerLng, lat, lng);
                        if (distance <= radiusInMeters)
                            nearby.Add(holon);
                    }
                }

                result.Result = nearby;
                result.IsError = false;
                result.Message = $"Found {nearby.Count} holons within {radiusInMeters}m";
            }
            catch (Exception ex)
            {
                OASISErrorHandling.HandleError(ref result, $"Error getting holons near me from Zcash: {ex.Message}", ex);
            }
            return result;
        }



    }
}
