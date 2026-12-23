using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using System.Linq;
using System.Net.Http;
using System.Text.Json;
using NextGenSoftware.OASIS.API.Core;
using NextGenSoftware.OASIS.API.Core.Interfaces;
using NextGenSoftware.OASIS.API.Core.Enums;
using NextGenSoftware.OASIS.API.Core.Helpers;
using NextGenSoftware.OASIS.API.Core.Managers.Bridge.DTOs;
using NextGenSoftware.OASIS.API.Core.Managers.Bridge.Enums;
using NextGenSoftware.OASIS.API.Core.Objects;
using NextGenSoftware.OASIS.API.Core.Objects.Avatar;
using NextGenSoftware.OASIS.API.Core.Holons;
using NextGenSoftware.OASIS.API.Core.Interfaces.STAR;
using NextGenSoftware.OASIS.API.Core.Interfaces.NFT;
using NextGenSoftware.OASIS.API.Core.Interfaces.NFT.GeoSpatialNFT;
using NextGenSoftware.OASIS.API.Core.Interfaces.Search;
using NextGenSoftware.OASIS.API.Core.Objects.Search;
using NextGenSoftware.OASIS.API.Core.Interfaces.NFT.GeoSpatialNFT.Request;
using NextGenSoftware.OASIS.API.Core.Interfaces.NFT.Requests;
using NextGenSoftware.OASIS.API.Core.Interfaces.NFT.Responses;
using NextGenSoftware.OASIS.API.Core.Interfaces.NFT.Responses;
using NextGenSoftware.OASIS.API.Core.Objects.NFT.Requests;
using NextGenSoftware.OASIS.API.Core.Objects.NFT;
using NextGenSoftware.OASIS.API.Core.Objects.NFT.Request;
using NextGenSoftware.OASIS.API.Core.Objects.Wallets.Response;
using NextGenSoftware.OASIS.API.Core.Interfaces.Wallet.Requests;
using NextGenSoftware.OASIS.API.Core.Interfaces.Wallet.Responses;
using NextGenSoftware.OASIS.API.Core.Interfaces.Wallet;
using NextGenSoftware.OASIS.API.Core.Objects.Wallet.Requests;
using NextGenSoftware.OASIS.API.Core.Objects.Wallet.Responses;
using NextGenSoftware.OASIS.Common;
using NextGenSoftware.Utilities;
using NBitcoin;

namespace NextGenSoftware.OASIS.API.Providers.BlockStackOASIS
{
    public partial class BlockStackOASIS
    {
        // A Stacks transfer must be serialised and signed with the sender's key. OASIS does neither correctly today, so every operation that
        // would move tokens or NFTs refuses.
        private const string UnsupportedReason = "OASIS does not sign Stacks transfers.";

        private static OASISResult<T> Unsupported<T>(string operation) => UnsupportedProviderOperation.Refuse<T>(nameof(BlockStackOASIS), operation, UnsupportedReason);

        private static OASISResult<BridgeTransactionResponse> UnsupportedBridge(string operation) => UnsupportedProviderOperation.RefuseBridge(nameof(BlockStackOASIS), operation, UnsupportedReason);

        public OASISResult<ITransactionResponse> SendTransaction(string fromWalletAddress, string toWalletAddress, decimal amount, string memoText)
            => Unsupported<ITransactionResponse>("send a transaction");

        public Task<OASISResult<ITransactionResponse>> SendTransactionAsync(string fromWalletAddress, string toWalletAddress, decimal amount, string memoText)
            => Task.FromResult(SendTransaction(fromWalletAddress, toWalletAddress, amount, memoText));

       
        public bool NativeCodeGenesis(ICelestialBody celestialBody, string outputFolder, string nativeSource)
        {
            // BlockStack currently does not generate native code from STAR metadata.
            return false;
        }



        public OASISResult<ITransactionResponse> SendTransaction(IWalletTransactionRequest transation)
            => Unsupported<ITransactionResponse>("send a transaction");

        public Task<OASISResult<ITransactionResponse>> SendTransactionAsync(IWalletTransactionRequest transation)
        {
            return Task.FromResult(SendTransaction(transation));
        }

        public OASISResult<ITransactionResponse> SendTransactionById(Guid fromAvatarId, Guid toAvatarId, decimal amount)
        {
            return SendTransaction(new WalletTransactionRequest());
        }

        public async Task<OASISResult<ITransactionResponse>> SendTransactionByIdAsync(Guid fromAvatarId, Guid toAvatarId, decimal amount)
        {
            return await SendTransactionAsync(new WalletTransactionRequest());
        }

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
            try
            {
                if (!IsProviderActivated)
                {
                    var activateResult = await ActivateProviderAsync();
                    if (activateResult.IsError)
                    {
                        OASISErrorHandling.HandleError(ref result, $"Failed to activate BlockStack provider: {activateResult.Message}");
                        return result;
                    }
                }

                if (request == null || string.IsNullOrWhiteSpace(request.WalletAddress))
                {
                    OASISErrorHandling.HandleError(ref result, "Wallet address is required");
                    return result;
                }

                // Query Stacks API for wallet balance
                var stacksApiUrl = "https://api.stacks.co/v2/accounts";
                using (var httpClient = new HttpClient())
                {
                    var response = await httpClient.GetAsync($"{stacksApiUrl}/{request.WalletAddress}");
                    if (response.IsSuccessStatusCode)
                    {
                        var responseContent = await response.Content.ReadAsStringAsync();
                        var accountData = System.Text.Json.JsonSerializer.Deserialize<JsonElement>(responseContent);
                        
                        // Get STX balance (in micro-STX, so divide by 1,000,000)
                        if (accountData.TryGetProperty("stx", out var stxData) && 
                            stxData.TryGetProperty("balance", out var balance))
                        {
                            var balanceMicroStx = balance.GetString();
                            if (decimal.TryParse(balanceMicroStx, out var balanceDecimal))
                            {
                                result.Result = (double)(balanceDecimal / 1000000m); // Convert micro-STX to STX
                                result.IsError = false;
                                result.Message = "Balance retrieved successfully from BlockStack Stacks blockchain";
                            }
                            else
                            {
                                OASISErrorHandling.HandleError(ref result, "Failed to parse balance from Stacks API");
                            }
                        }
                        else
                        {
                            result.Result = 0.0;
                            result.IsError = false;
                            result.Message = "Balance retrieved (0 STX)";
                        }
                    }
                    else
                    {
                        OASISErrorHandling.HandleError(ref result, $"Failed to get balance: {response.StatusCode}");
                    }
                }
            }
            catch (Exception ex)
            {
                OASISErrorHandling.HandleError(ref result, $"Error getting balance from BlockStack: {ex.Message}", ex);
            }
            return result;
        }

    }
}
