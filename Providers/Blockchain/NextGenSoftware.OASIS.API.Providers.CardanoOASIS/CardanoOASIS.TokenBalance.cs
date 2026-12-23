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
using NextGenSoftware.OASIS.API.Core.Interfaces.Wallet.Requests;
using NextGenSoftware.OASIS.API.Core.Interfaces.Wallet.Responses;
using NextGenSoftware.OASIS.API.Core.Objects.Wallet.Responses;
using NextGenSoftware.OASIS.API.Core.Interfaces.Wallet.Response;
using NextGenSoftware.OASIS.API.Core.Objects.Wallets;
using NextGenSoftware.OASIS.API.Core.Interfaces.NFT.Requests;
using NextGenSoftware.OASIS.API.Core.Interfaces.NFT.Response;
using NextGenSoftware.OASIS.API.Core.Interfaces.NFT.Responses;
using NextGenSoftware.OASIS.API.Core.Interfaces.NFT;
using NextGenSoftware.OASIS.API.Core.Objects.NFT.Requests;
using NextGenSoftware.OASIS.API.Core.Objects.NFT;
using NextGenSoftware.OASIS.API.Core.Objects.Wallets.Response;
using NextGenSoftware.OASIS.API.Core.Managers.Bridge.DTOs;
using NextGenSoftware.OASIS.API.Core.Managers.Bridge.Enums;
using NextGenSoftware.OASIS.API.Core.Objects.NFT;
using NextGenSoftware.OASIS.API.Core.Holons;
using NextGenSoftware.OASIS.API.Core.Objects.Wallet.Responses;
using NextGenSoftware.OASIS.API.Core.Enums;
using NextGenSoftware.OASIS.API.Core.Interfaces.Search;
using NextGenSoftware.OASIS.API.Core.Objects.Search;
using NextGenSoftware.OASIS.API.Core.Helpers;
using NextGenSoftware.OASIS.API.Core.Managers;
using NextGenSoftware.OASIS.Common;
using NextGenSoftware.Utilities;

namespace NextGenSoftware.OASIS.API.Providers.CardanoOASIS
{
    public partial class CardanoOASIS
    {
        // A Cardano transfer is a CBOR transaction witnessed by the spending key. The storage backend builds and signs its own, but no
        // transfer is built or signed here, so every operation that would move tokens or NFTs refuses.
        private const string UnsupportedReason = "OASIS builds and signs only its own storage transactions on Cardano, not transfers.";

        private static OASISResult<T> Unsupported<T>(string operation) => UnsupportedProviderOperation.Refuse<T>(nameof(CardanoOASIS), operation, UnsupportedReason);

        private static OASISResult<BridgeTransactionResponse> UnsupportedBridge(string operation) => UnsupportedProviderOperation.RefuseBridge(nameof(CardanoOASIS), operation, UnsupportedReason);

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
                if (!_isActivated || _httpClient == null)
                {
                    OASISErrorHandling.HandleError(ref result, "Cardano provider is not activated");
                    return result;
                }

                if (request == null || string.IsNullOrWhiteSpace(request.WalletAddress))
                {
                    OASISErrorHandling.HandleError(ref result, "WalletAddress is required");
                    return result;
                }

                // Get Cardano balance via RPC
                var rpcRequest = new
                {
                    jsonrpc = "2.0",
                    id = 1,
                    method = "getBalance",
                    @params = new object[] { request.WalletAddress }
                };

                var jsonContent = JsonSerializer.Serialize(rpcRequest);
                var content = new StringContent(jsonContent, Encoding.UTF8, "application/json");
                var response = await _httpClient.PostAsync("", content);

                if (response.IsSuccessStatusCode)
                {
                    var responseContent = await response.Content.ReadAsStringAsync();
                    var responseData = JsonSerializer.Deserialize<JsonElement>(responseContent);
                    if (responseData.TryGetProperty("result", out var resultProp))
                    {
                        var balanceInLovelace = resultProp.TryGetProperty("lovelace", out var lovelaceProp) ? lovelaceProp.GetUInt64() : 0UL;
                        var balanceInADA = balanceInLovelace / 1_000_000.0;
                        result.Result = balanceInADA;
                        result.IsError = false;
                        result.Message = "Balance retrieved successfully";
                    }
                    else
                    {
                        result.Result = 0.0;
                        result.IsError = false;
                    }
                }
                else
                {
                    result.Result = 0.0;
                    result.IsError = false;
                    result.Message = "Account not found or has zero balance";
                }
            }
            catch (Exception ex)
            {
                OASISErrorHandling.HandleError(ref result, $"Error getting balance: {ex.Message}", ex);
            }
            return result;
        }

        public OASISResult<IList<IWalletTransaction>> GetTransactions(IGetWeb3TransactionsRequest request)
        {
            return GetTransactionsAsync(request).Result;
        }

        public async Task<OASISResult<IList<IWalletTransaction>>> GetTransactionsAsync(IGetWeb3TransactionsRequest request)
        {
            var result = new OASISResult<IList<IWalletTransaction>>();
            try
            {
                if (!_isActivated || _httpClient == null)
                {
                    OASISErrorHandling.HandleError(ref result, "Cardano provider is not activated");
                    return result;
                }

                if (request == null || string.IsNullOrWhiteSpace(request.WalletAddress))
                {
                    OASISErrorHandling.HandleError(ref result, "WalletAddress is required");
                    return result;
                }

                // Get Cardano transactions via RPC
                var rpcRequest = new
                {
                    jsonrpc = "2.0",
                    id = 1,
                    method = "getTransactions",
                    @params = new object[] { request.WalletAddress, 10 } // Default to 10 transactions
                };

                var jsonContent = JsonSerializer.Serialize(rpcRequest);
                var content = new StringContent(jsonContent, Encoding.UTF8, "application/json");
                var response = await _httpClient.PostAsync("", content);

                var transactions = new List<IWalletTransaction>();
                if (response.IsSuccessStatusCode)
                {
                    var responseContent = await response.Content.ReadAsStringAsync();
                    var responseData = JsonSerializer.Deserialize<JsonElement>(responseContent);
                    if (responseData.TryGetProperty("result", out var resultProp) && resultProp.ValueKind == JsonValueKind.Array)
                    {
                        foreach (var tx in resultProp.EnumerateArray())
                        {
                            // Extract transaction hash from Cardano transaction
                            var txHash = tx.TryGetProperty("hash", out var hashProp) ? hashProp.GetString() : 
                                        tx.TryGetProperty("tx_hash", out var txHashProp) ? txHashProp.GetString() : 
                                        null;
                            
                            // Create deterministic GUID from transaction hash
                            Guid txGuid;
                            if (!string.IsNullOrWhiteSpace(txHash))
                            {
                                using var sha256 = System.Security.Cryptography.SHA256.Create();
                                var hashBytes = sha256.ComputeHash(Encoding.UTF8.GetBytes(txHash));
                                txGuid = new Guid(hashBytes.Take(16).ToArray());
                            }
                            else
                            {
                                // Fallback: use deterministic GUID from transaction data
                                var txData = $"{request.WalletAddress}:{tx.GetRawText()}";
                                txGuid = CreateDeterministicGuid($"{ProviderType.Value}:tx:{txData}");
                            }
                            
                            var walletTx = new WalletTransaction
                            {
                                TransactionId = txGuid,
                                FromWalletAddress = tx.TryGetProperty("from", out var from) ? from.GetString() : string.Empty,
                                ToWalletAddress = tx.TryGetProperty("to", out var to) ? to.GetString() : string.Empty,
                                Amount = tx.TryGetProperty("amount", out var amt) ? amt.GetString() != null ? double.Parse(amt.GetString()) / 1_000_000.0 : 0.0 : 0.0,
                                Description = txHash != null ? $"Cardano transaction: {txHash}" : "Cardano transaction"
                            };
                            transactions.Add(walletTx);
                        }
                    }
                }

                result.Result = transactions;
                result.IsError = false;
                result.Message = $"Retrieved {transactions.Count} Cardano transactions";
            }
            catch (Exception ex)
            {
                OASISErrorHandling.HandleError(ref result, $"Error getting transactions: {ex.Message}", ex);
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
                if (!_isActivated)
                {
                    OASISErrorHandling.HandleError(ref result, "Cardano provider is not activated");
                    return result;
                }

                // Generate Cardano Ed25519 key pair (Cardano uses Ed25519)
                var privateKeyBytes = new byte[32];
                using (var rng = System.Security.Cryptography.RandomNumberGenerator.Create())
                {
                    rng.GetBytes(privateKeyBytes);
                }

                // Generate Ed25519 key pair for Cardano using BouncyCastle Ed25519
                byte[] publicKeyBytes = new byte[32];
                byte[] expandedPrivateKeyBytes = new byte[64];
                CardanoEd25519Signer.KeyPairFromSeed(publicKeyBytes, expandedPrivateKeyBytes, privateKeyBytes);
                
                var privateKey = Convert.ToBase64String(expandedPrivateKeyBytes);
                var publicKey = Convert.ToBase64String(publicKeyBytes);
                
                // Generate Cardano address from public key (Cardano uses bech32 encoding)
                var address = DeriveCardanoAddress(publicKeyBytes);

                // Create KeyPairAndWallet using KeyHelper but override with Cardano-specific values from Ed25519
                var keyPair = KeyHelper.GenerateKeyValuePairAndWalletAddress();
                if (keyPair != null)
                {
                    keyPair.PrivateKey = privateKey;
                    keyPair.PublicKey = publicKey;
                    keyPair.WalletAddressLegacy = address; // Cardano bech32 address
                }

                result.Result = keyPair;
                result.IsError = false;
                result.Message = "Cardano Ed25519 key pair generated successfully";
            }
            catch (Exception ex)
            {
                OASISErrorHandling.HandleError(ref result, $"Error generating key pair: {ex.Message}", ex);
            }
            return result;
        }

        public OASISResult<IKeyPairAndWallet> GenerateKeyPair(IGetWeb3WalletBalanceRequest request)
        {
            return GenerateKeyPairAsync(request).Result;
        }

        public async Task<OASISResult<IKeyPairAndWallet>> GenerateKeyPairAsync(IGetWeb3WalletBalanceRequest request)
        {
            var result = new OASISResult<IKeyPairAndWallet>();
            try
            {
                if (!_isActivated)
                {
                    OASISErrorHandling.HandleError(ref result, "Cardano provider is not activated");
                    return result;
                }

                // Generate Cardano Ed25519 key pair (Cardano uses Ed25519)
                // Cardano uses Ed25519 curve for key generation
                var privateKeyBytes = new byte[32];
                using (var rng = System.Security.Cryptography.RandomNumberGenerator.Create())
                {
                    rng.GetBytes(privateKeyBytes);
                }

                // Generate Ed25519 key pair for Cardano using BouncyCastle Ed25519
                byte[] publicKeyBytes = new byte[32];
                byte[] expandedPrivateKeyBytes = new byte[64];
                CardanoEd25519Signer.KeyPairFromSeed(publicKeyBytes, expandedPrivateKeyBytes, privateKeyBytes);
                
                var privateKey = Convert.ToBase64String(expandedPrivateKeyBytes);
                var publicKey = Convert.ToBase64String(publicKeyBytes);
                
                // Generate Cardano address from public key (Cardano uses bech32 encoding)
                // Cardano addresses are derived from the public key hash
                var address = DeriveCardanoAddress(publicKeyBytes);

                // Create KeyPairAndWallet using KeyHelper but override with Cardano-specific values from Ed25519
                var keyPair = KeyHelper.GenerateKeyValuePairAndWalletAddress();
                if (keyPair != null)
                {
                    keyPair.PrivateKey = privateKey;
                    keyPair.PublicKey = publicKey;
                    keyPair.WalletAddressLegacy = address; // Cardano bech32 address
                }

                result.Result = keyPair;
                result.IsError = false;
                result.Message = "Cardano Ed25519 key pair generated successfully";
            }
            catch (Exception ex)
            {
                OASISErrorHandling.HandleError(ref result, $"Error generating key pair: {ex.Message}", ex);
            }
            return result;
        }

        /// <summary>
        /// Creates a deterministic GUID from input string using SHA-256 hash
        /// </summary>
        private static Guid CreateDeterministicGuid(string input)
        {
            if (string.IsNullOrWhiteSpace(input))
                return Guid.Empty;

            using var sha256 = System.Security.Cryptography.SHA256.Create();
            var bytes = sha256.ComputeHash(Encoding.UTF8.GetBytes(input));
            return new Guid(bytes.Take(16).ToArray());
        }

        private string DeriveCardanoAddress(byte[] publicKeyBytes) => CardanoAddress.Enterprise(publicKeyBytes, _networkId == "mainnet");

    }
}
