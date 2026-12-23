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
















        public void Dispose()
        {
            _httpClient?.Dispose();
        }


        public OASISResult<IWeb3NFTTransactionResponse> LockNFT(ILockWeb3NFTRequest request) => Unsupported<IWeb3NFTTransactionResponse>("lock an NFT");

        public Task<OASISResult<IWeb3NFTTransactionResponse>> LockNFTAsync(ILockWeb3NFTRequest request) => Task.FromResult(LockNFT(request));

        public OASISResult<IWeb3NFTTransactionResponse> UnlockNFT(IUnlockWeb3NFTRequest request) => Unsupported<IWeb3NFTTransactionResponse>("unlock an NFT");

        public Task<OASISResult<IWeb3NFTTransactionResponse>> UnlockNFTAsync(IUnlockWeb3NFTRequest request) => Task.FromResult(UnlockNFT(request));

    public async Task<OASISResult<decimal>> GetAccountBalanceAsync(string accountAddress, CancellationToken token = default)
    {
        var result = new OASISResult<decimal>();
        try
        {
            if (!_isActivated || _httpClient == null)
            {
                OASISErrorHandling.HandleError(ref result, "Cardano provider is not activated");
                return result;
            }

            if (string.IsNullOrWhiteSpace(accountAddress))
            {
                OASISErrorHandling.HandleError(ref result, "Account address is required");
                return result;
            }

            // Call Blockfrost API to get account balance
            var response = await _httpClient.GetAsync($"/addresses/{accountAddress}", token);
            var content = await response.Content.ReadAsStringAsync(token);
            var jsonDoc = JsonDocument.Parse(content);

            if (jsonDoc.RootElement.TryGetProperty("amount", out var amountArray) && amountArray.ValueKind == JsonValueKind.Array)
            {
                decimal totalBalance = 0m;
                foreach (var amountElement in amountArray.EnumerateArray())
                {
                    if (amountElement.TryGetProperty("unit", out var unitElement) && unitElement.GetString() == "lovelace")
                    {
                        if (amountElement.TryGetProperty("quantity", out var quantityElement))
                        {
                            var lovelace = quantityElement.GetString();
                            if (ulong.TryParse(lovelace, out var amount))
                            {
                                // Cardano amounts are in Lovelace (1 ADA = 1,000,000 Lovelace)
                                totalBalance += amount / 1_000_000m;
                            }
                        }
                    }
                }
                result.Result = totalBalance;
                result.IsError = false;
            }
            else
            {
                result.Result = 0m;
                result.IsError = false;
            }
        }
        catch (Exception ex)
        {
            OASISErrorHandling.HandleError(ref result, $"Error getting Cardano account balance: {ex.Message}", ex);
        }
        return result;
    }

    public async Task<OASISResult<(string PublicKey, string PrivateKey, string SeedPhrase)>> CreateAccountAsync(CancellationToken token = default)
    {
        var result = new OASISResult<(string PublicKey, string PrivateKey, string SeedPhrase)>();
        try
        {

            // Generate Cardano Ed25519 key pair using BouncyCastle Ed25519
            var seedBytes = new byte[32];
            using (var rng = System.Security.Cryptography.RandomNumberGenerator.Create())
            {
                rng.GetBytes(seedBytes);
            }

            // Derive Ed25519 keypair from seed using BouncyCastle Ed25519
            byte[] publicKeyBytes = new byte[32];
            byte[] privateKeyBytes = new byte[64];
            CardanoEd25519Signer.KeyPairFromSeed(publicKeyBytes, privateKeyBytes, seedBytes);

            var privateKey = Convert.ToBase64String(privateKeyBytes);
            var publicKey = Convert.ToBase64String(publicKeyBytes);

            // The 32-byte Ed25519 seed is the recovery secret; RestoreAccountAsync accepts exactly this value.
            result.Result = (publicKey, privateKey, Convert.ToBase64String(seedBytes));
            result.IsError = false;
            result.Message = "Cardano Ed25519 key pair created; the base64 seed is the recovery secret.";
        }
        catch (Exception ex)
        {
            OASISErrorHandling.HandleError(ref result, $"Error creating Cardano account: {ex.Message}", ex);
        }
        return result;
    }

    public async Task<OASISResult<(string PublicKey, string PrivateKey)>> RestoreAccountAsync(string seedPhrase, CancellationToken token = default)
    {
        var result = new OASISResult<(string PublicKey, string PrivateKey)>();
        try
        {

            // Only the 32-byte Ed25519 seed returned by CreateAccountAsync (base64) is accepted. Any other text used to be
            // SHA-256-hashed into a key (a brain wallet); it is now rejected.
            byte[] seedBytes;
            try { seedBytes = Convert.FromBase64String(seedPhrase?.Trim() ?? string.Empty); }
            catch (FormatException) { seedBytes = Array.Empty<byte>(); }
            if (seedBytes.Length != 32)
            {
                OASISErrorHandling.HandleError(ref result, "A base64 32-byte Cardano Ed25519 seed is required.");
                return result;
            }
            // Derive Ed25519 keypair from seed
            byte[] publicKeyBytes = new byte[32];
            byte[] privateKeyBytes = new byte[64];
            CardanoEd25519Signer.KeyPairFromSeed(publicKeyBytes, privateKeyBytes, seedBytes);

            var publicKey = Convert.ToBase64String(publicKeyBytes);
            var privateKey = Convert.ToBase64String(privateKeyBytes);

            result.Result = (publicKey, privateKey);
            result.IsError = false;
            result.Message = "Cardano Ed25519 account restored successfully from seed phrase.";
        }
        catch (Exception ex)
        {
            OASISErrorHandling.HandleError(ref result, $"Error restoring Cardano account: {ex.Message}", ex);
        }
        return result;
    }

        public Task<OASISResult<BridgeTransactionResponse>> WithdrawAsync(decimal amount, string senderAccountAddress, string senderPrivateKey)
            => Task.FromResult(UnsupportedBridge("withdraw tokens to a bridge"));

        public Task<OASISResult<BridgeTransactionResponse>> DepositAsync(decimal amount, string receiverAccountAddress)
            => Task.FromResult(UnsupportedBridge("deposit tokens from a bridge"));

    public async Task<OASISResult<BridgeTransactionStatus>> GetTransactionStatusAsync(string transactionHash, CancellationToken token = default)
    {
        var result = new OASISResult<BridgeTransactionStatus>();
        try
        {
            if (!_isActivated || _httpClient == null)
            {
                OASISErrorHandling.HandleError(ref result, "Cardano provider is not activated");
                return result;
            }

            if (string.IsNullOrWhiteSpace(transactionHash))
            {
                OASISErrorHandling.HandleError(ref result, "Transaction hash is required");
                return result;
            }

            // Query Blockfrost API for transaction status
            var response = await _httpClient.GetAsync($"/txs/{transactionHash}", token);
            var content = await response.Content.ReadAsStringAsync(token);
            var jsonDoc = JsonDocument.Parse(content);

            if (jsonDoc.RootElement.TryGetProperty("block", out var blockElement))
            {
                result.Result = BridgeTransactionStatus.Completed;
                result.IsError = false;
            }
            else
            {
                result.Result = BridgeTransactionStatus.NotFound;
                result.IsError = true;
                result.Message = "Transaction not found";
            }
        }
        catch (Exception ex)
        {
            OASISErrorHandling.HandleError(ref result, $"Error getting Cardano transaction status: {ex.Message}", ex);
            result.Result = BridgeTransactionStatus.NotFound;
        }
        return result;
    }



        public OASISResult<ITransactionResponse> SendToken(ISendWeb3TokenRequest request) => Unsupported<ITransactionResponse>("send a token");

        public Task<OASISResult<ITransactionResponse>> SendTokenAsync(ISendWeb3TokenRequest request) => Task.FromResult(SendToken(request));

    }
}
