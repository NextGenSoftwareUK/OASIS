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
        public OASISResult<IList<IWalletTransaction>> GetTransactions(IGetWeb3TransactionsRequest request)
        {
            return GetTransactionsAsync(request).Result;
        }

        public async Task<OASISResult<IList<IWalletTransaction>>> GetTransactionsAsync(IGetWeb3TransactionsRequest request)
        {
            var result = new OASISResult<IList<IWalletTransaction>>();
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

                // Query Stacks API for wallet transactions
                var stacksApiUrl = "https://api.stacks.co/extended/v1";
                using (var httpClient = new HttpClient())
                {
                    var limit = 50;
                    var offset = 0;
                    var response = await httpClient.GetAsync($"{stacksApiUrl}/address/{request.WalletAddress}/transactions?limit={limit}&offset={offset}");
                    
                    if (response.IsSuccessStatusCode)
                    {
                        var responseContent = await response.Content.ReadAsStringAsync();
                        var txData = System.Text.Json.JsonSerializer.Deserialize<JsonElement>(responseContent);
                        
                        var transactions = new List<IWalletTransaction>();
                        if (txData.TryGetProperty("results", out var results) && results.ValueKind == JsonValueKind.Array)
                        {
                            foreach (var tx in results.EnumerateArray())
                            {
                                // Create wallet transaction from Stacks API response
                                var walletTx = new NextGenSoftware.OASIS.API.Core.Interfaces.Wallet.Response.WalletTransaction
                                {
                                    TransactionId = tx.TryGetProperty("tx_id", out var txId) && Guid.TryParse(txId.GetString(), out var guid) ? guid : Guid.NewGuid(),
                                    FromWalletAddress = tx.TryGetProperty("sender_address", out var sender) ? sender.GetString() : "",
                                    ToWalletAddress = tx.TryGetProperty("token_transfer", out var tokenTransfer) && 
                                                     tokenTransfer.TryGetProperty("recipient_address", out var recipient) ? 
                                                     recipient.GetString() : "",
                                    Amount = tx.TryGetProperty("token_transfer", out var transfer) && 
                                             transfer.TryGetProperty("amount", out var amount) ? 
                                             double.Parse(amount.GetString()) : 0,
                                    Description = tx.TryGetProperty("tx_status", out var status) ? status.GetString() : "Stacks transaction",
                                    TransactionType = TransactionType.Debit,
                                    TransactionCategory = TransactionCategory.Other
                                };
                                transactions.Add(walletTx);
                            }
                        }
                        
                        result.Result = transactions;
                        result.IsError = false;
                        result.Message = $"Retrieved {transactions.Count} transactions from BlockStack Stacks blockchain";
                    }
                    else
                    {
                        OASISErrorHandling.HandleError(ref result, $"Failed to get transactions: {response.StatusCode}");
                    }
                }
            }
            catch (Exception ex)
            {
                OASISErrorHandling.HandleError(ref result, $"Error getting transactions from BlockStack: {ex.Message}", ex);
            }
            return result;
        }

        public OASISResult<IKeyPairAndWallet> GenerateKeyPair()
        {
            return GenerateKeyPairAsync().Result;
        }

        public async Task<OASISResult<IKeyPairAndWallet>> GenerateKeyPairAsync()
        {
            var result = new OASISResult<IKeyPairAndWallet>();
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

                // Stacks uses secp256k1 keys. The private key is hex with the 01 compression suffix; the address is c32check of hash160(compressed public key).
                var key = new Key();
                result.Result = new KeyHelper.KeyPairAndWallet
                {
                    PrivateKey = Convert.ToHexString(key.ToBytes()).ToLowerInvariant() + "01",
                    PublicKey = key.PubKey.ToHex(),
                    WalletAddressLegacy = StacksC32.Address(StacksC32.MainnetSingleSig, key.PubKey.Hash.ToBytes())
                };
                result.IsError = false;
                result.Message = "Stacks key pair generated (secp256k1, c32check mainnet address).";
            }
            catch (Exception ex)
            {
                OASISErrorHandling.HandleError(ref result, $"Error generating key pair for BlockStack: {ex.Message}", ex);
            }
            return result;
        }

        public OASISResult<ITransactionResponse> SendTransactionById(Guid fromAvatarId, Guid toAvatarId, decimal amount, string token)
        {
            return SendTransaction(new WalletTransactionRequest());
        }

        public async Task<OASISResult<ITransactionResponse>> SendTransactionByIdAsync(Guid fromAvatarId, Guid toAvatarId, decimal amount, string token)
        {
            return await SendTransactionAsync(new WalletTransactionRequest());
        }

        public async Task<OASISResult<ITransactionResponse>> SendTransactionByUsernameAsync(string fromAvatarUsername, string toAvatarUsername, decimal amount)
        {
            return await SendTransactionAsync(new WalletTransactionRequest());
        }

        public OASISResult<ITransactionResponse> SendTransactionByUsername(string fromAvatarUsername, string toAvatarUsername, decimal amount)
        {
            return SendTransaction(new WalletTransactionRequest());
        }

        public async Task<OASISResult<ITransactionResponse>> SendTransactionByUsernameAsync(string fromAvatarUsername, string toAvatarUsername, decimal amount, string token)
        {
            return await SendTransactionAsync(new WalletTransactionRequest());
        }

        public OASISResult<ITransactionResponse> SendTransactionByUsername(string fromAvatarUsername, string toAvatarUsername, decimal amount, string token)
        {
            return SendTransaction(new WalletTransactionRequest());
        }

        public async Task<OASISResult<ITransactionResponse>> SendTransactionByEmailAsync(string fromAvatarEmail, string toAvatarEmail, decimal amount)
        {
            return await SendTransactionAsync(new WalletTransactionRequest());
        }

        public OASISResult<ITransactionResponse> SendTransactionByEmail(string fromAvatarEmail, string toAvatarEmail, decimal amount)
        {
            return SendTransaction(new WalletTransactionRequest());
        }

        public async Task<OASISResult<ITransactionResponse>> SendTransactionByEmailAsync(string fromAvatarEmail, string toAvatarEmail, decimal amount, string token)
        {
            return await SendTransactionAsync(new WalletTransactionRequest());
        }

        public OASISResult<ITransactionResponse> SendTransactionByEmail(string fromAvatarEmail, string toAvatarEmail, decimal amount, string token)
        {
            return SendTransaction(new WalletTransactionRequest());
        }

        public OASISResult<ITransactionResponse> SendTransactionByDefaultWallet(Guid fromAvatarId, Guid toAvatarId, decimal amount)
        {
            return SendTransaction(new WalletTransactionRequest());
        }

        public async Task<OASISResult<ITransactionResponse>> SendTransactionByDefaultWalletAsync(Guid fromAvatarId, Guid toAvatarId, decimal amount)
        {
            return await SendTransactionAsync(new WalletTransactionRequest());
        }



        public OASISResult<IWeb3NFTTransactionResponse> SendNFT(ISendWeb3NFTRequest request) => Unsupported<IWeb3NFTTransactionResponse>("send an NFT");

        public Task<OASISResult<IWeb3NFTTransactionResponse>> SendNFTAsync(ISendWeb3NFTRequest request) => Task.FromResult(SendNFT(request));

        public OASISResult<IWeb3NFTTransactionResponse> MintNFT(IMintWeb3NFTRequest request) => Unsupported<IWeb3NFTTransactionResponse>("mint an NFT");

        public Task<OASISResult<IWeb3NFTTransactionResponse>> MintNFTAsync(IMintWeb3NFTRequest request) => Task.FromResult(MintNFT(request));

        public OASISResult<IWeb3NFTTransactionResponse> BurnNFT(IBurnWeb3NFTRequest request) => Unsupported<IWeb3NFTTransactionResponse>("burn an NFT");

        public Task<OASISResult<IWeb3NFTTransactionResponse>> BurnNFTAsync(IBurnWeb3NFTRequest request) => Task.FromResult(BurnNFT(request));

        public OASISResult<IWeb3NFTTransactionResponse> LockNFT(ILockWeb3NFTRequest request) => Unsupported<IWeb3NFTTransactionResponse>("lock an NFT");

        public Task<OASISResult<IWeb3NFTTransactionResponse>> LockNFTAsync(ILockWeb3NFTRequest request) => Task.FromResult(LockNFT(request));

        public OASISResult<IWeb3NFTTransactionResponse> UnlockNFT(IUnlockWeb3NFTRequest request) => Unsupported<IWeb3NFTTransactionResponse>("unlock an NFT");

        public Task<OASISResult<IWeb3NFTTransactionResponse>> UnlockNFTAsync(IUnlockWeb3NFTRequest request) => Task.FromResult(UnlockNFT(request));

        public Task<OASISResult<BridgeTransactionResponse>> WithdrawNFTAsync(string nftTokenAddress, string tokenId, string senderAccountAddress, string senderPrivateKey)
            => Task.FromResult(UnsupportedBridge("withdraw an NFT to a bridge"));

        public Task<OASISResult<BridgeTransactionResponse>> DepositNFTAsync(string nftTokenAddress, string tokenId, string receiverAccountAddress, string sourceTransactionHash = null)
            => Task.FromResult(UnsupportedBridge("deposit an NFT from a bridge"));
    }
}
