using System;
using System.Collections.Generic;
using System.Globalization;
using System.Net.Http;
using System.Linq;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using EOSNewYork.EOSCore;
using Newtonsoft.Json;
using NextGenSoftware.Logging;
using NextGenSoftware.OASIS.API.Core;
using NextGenSoftware.OASIS.API.Core.Enums;
using NextGenSoftware.OASIS.API.Core.Helpers;
using NextGenSoftware.OASIS.API.Core.Holons;
using NextGenSoftware.OASIS.API.Core.Interfaces;
using NextGenSoftware.OASIS.API.Core.Interfaces.Avatar;
using NextGenSoftware.OASIS.API.Core.Interfaces.NFT;
using NextGenSoftware.OASIS.API.Core.Interfaces.NFT.Requests;
using NextGenSoftware.OASIS.API.Core.Interfaces.NFT.Responses;
using NextGenSoftware.OASIS.API.Core.Objects.NFT.Requests;
using NextGenSoftware.OASIS.API.Core.Objects.NFT;
using NextGenSoftware.OASIS.API.Core.Objects.Wallets.Response;
using NextGenSoftware.OASIS.API.Core.Objects.Wallet.Requests;
using NextGenSoftware.OASIS.API.Core.Interfaces.Search;
using NextGenSoftware.OASIS.API.Core.Interfaces.STAR;
using NextGenSoftware.OASIS.API.Core.Interfaces.Wallet.Requests;
using NextGenSoftware.OASIS.API.Core.Interfaces.Wallet.Responses;
using NextGenSoftware.OASIS.API.Core.Managers;
using NextGenSoftware.OASIS.API.Core.Managers.Bridge.DTOs;
using NextGenSoftware.OASIS.API.Core.Managers.Bridge.Enums;
using NextGenSoftware.OASIS.API.Core.Objects.Search;
using NextGenSoftware.OASIS.API.Core.Utilities;
using NextGenSoftware.OASIS.API.Providers.EOSIOOASIS.Entities.DTOs.CurrencyBalance;
using NextGenSoftware.OASIS.API.Providers.EOSIOOASIS.Entities.DTOs.GetAccount;
using NextGenSoftware.OASIS.API.Providers.EOSIOOASIS.Entities.Models;
using NextGenSoftware.OASIS.API.Providers.EOSIOOASIS.Infrastructure.EOSClient;
using NextGenSoftware.OASIS.API.Providers.EOSIOOASIS.Infrastructure.Persistence;
using NextGenSoftware.OASIS.API.Providers.EOSIOOASIS.Infrastructure.Repository;
using NextGenSoftware.OASIS.Common;
using NextGenSoftware.Utilities;
using NextGenSoftware.Utilities.ExtentionMethods;
using NextGenSoftware.OASIS.API.Core.Objects;
using Nethereum.Signer;
using Nethereum.Hex.HexConvertors.Extensions;
using System.IO;
using System.Text.Json;

namespace NextGenSoftware.OASIS.API.Providers.EOSIOOASIS
{
    public partial class EOSIOOASIS
    {
        public OASISResult<ITransactionResponse> MintToken(IMintWeb3TokenRequest request) => NoServerSignature<ITransactionResponse>("mint a token");

        public Task<OASISResult<ITransactionResponse>> MintTokenAsync(IMintWeb3TokenRequest request) => Task.FromResult(MintToken(request));

        public OASISResult<ITransactionResponse> BurnToken(IBurnWeb3TokenRequest request)
        {
            return BurnTokenAsync(request).Result;
        }

        public async Task<OASISResult<ITransactionResponse>> BurnTokenAsync(IBurnWeb3TokenRequest request)
        {
            var result = new OASISResult<ITransactionResponse>();
            string errorMessage = "Error in BurnTokenAsync method in EOSIOOASIS. Reason: ";

            try
            {
                if (!IsProviderActivated)
                {
                    var activateResult = ActivateProvider();
                    if (activateResult.IsError)
                    {
                        OASISErrorHandling.HandleError(ref result, $"Failed to activate EOSIO provider: {activateResult.Message}");
                        return result;
                    }
                }
                if (_transferRepository == null)
                {
                    OASISErrorHandling.HandleError(ref result, "EOSIO transfer repository is not initialized");
                    return result;
                }

                if (request == null || string.IsNullOrWhiteSpace(request.TokenAddress))
                {
                    OASISErrorHandling.HandleError(ref result, "Token address is required");
                    return result;
                }

                // WalletManager resolves the burner's proven wallet (OASIS holds its key; a watch-only wallet is never a
                // burn identity) and passes its account and key. The burn signs with that key and sends the requested
                // amount to eosio.null. The server account never signs.
                if (string.IsNullOrWhiteSpace(request.FromWalletAddress) || string.IsNullOrWhiteSpace(request.OwnerPrivateKey))
                {
                    OASISErrorHandling.HandleError(ref result, "A burn needs the burner's proven wallet account and its private key. Burn through WalletManager, which takes them from the avatar's wallet store.");
                    return result;
                }
                if (!string.Equals(request.TokenAddress, "eosio.token", StringComparison.Ordinal))
                {
                    OASISErrorHandling.HandleError(ref result, "Only the eosio.token contract can be burnt through this provider.");
                    return result;
                }
                if (request.Amount <= 0)
                {
                    OASISErrorHandling.HandleError(ref result, "An explicit positive burn amount is required.");
                    return result;
                }

                var burnResult = await _transferRepository.TransferEosToken(request.FromWalletAddress, request.OwnerPrivateKey, "eosio.null", request.Amount);
                if (burnResult.IsError)
                {
                    OASISErrorHandling.HandleError(ref result, $"Token burning failed: {burnResult.Message}", burnResult.Exception);
                    return result;
                }

                result.Result = burnResult.Result;
                result.IsError = false;
                result.Message = $"Burnt {request.Amount} from {request.FromWalletAddress} (sent to eosio.null).";
            }
            catch (Exception ex)
            {
                OASISErrorHandling.HandleError(ref result, string.Concat(errorMessage, ex.Message), ex);
            }
            return result;
        }

        public OASISResult<ITransactionResponse> LockToken(ILockWeb3TokenRequest request) => NoServerSignature<ITransactionResponse>("lock a token");

        public Task<OASISResult<ITransactionResponse>> LockTokenAsync(ILockWeb3TokenRequest request) => Task.FromResult(LockToken(request));

        public OASISResult<ITransactionResponse> UnlockToken(IUnlockWeb3TokenRequest request) => NoServerSignature<ITransactionResponse>("unlock a token");

        public Task<OASISResult<ITransactionResponse>> UnlockTokenAsync(IUnlockWeb3TokenRequest request) => Task.FromResult(UnlockToken(request));

        private static readonly SocketsHttpHandler BalanceTransport = new()
        {
            PooledConnectionLifetime = TimeSpan.FromMinutes(5)
        };

        public OASISResult<double> GetBalance(IGetWeb3WalletBalanceRequest request) =>
            GetBalanceAsync(request).GetAwaiter().GetResult();

        public async Task<OASISResult<double>> GetBalanceAsync(IGetWeb3WalletBalanceRequest request)
        {
            var result = new OASISResult<double>();
            try
            {
                if (string.IsNullOrWhiteSpace(request?.WalletAddress))
                    throw new ArgumentException("Wallet address is required.", nameof(request));

                using var client = new EosClient(new Uri(HostURI), BalanceTransport);
                var node = await client.GetNodeInfo().ConfigureAwait(false);
                if (node == null || !node.IsNodeInfoCorrect())
                    throw new InvalidOperationException("The endpoint returned invalid EOSIO node information.");
                if (!string.IsNullOrWhiteSpace(EOSChainId)
                    && !string.Equals(node.ChainId, EOSChainId, StringComparison.OrdinalIgnoreCase))
                    throw new InvalidOperationException("The endpoint chain ID does not match the configured EOSIO chain ID.");

                var balances = await client.GetCurrencyBalance(new GetCurrencyBalanceRequestDto
                {
                    Code = "eosio.token",
                    Account = request.WalletAddress,
                    Symbol = "EOS"
                }).ConfigureAwait(false);

                if (balances == null || balances.Length > 1)
                    throw new InvalidOperationException("The endpoint returned an invalid EOS currency balance response.");
                if (balances.Length == 1)
                {
                    var parts = balances[0]?.Split(' ', StringSplitOptions.RemoveEmptyEntries);
                    if (parts?.Length != 2 || parts[1] != "EOS"
                        || !decimal.TryParse(parts[0], NumberStyles.AllowDecimalPoint, CultureInfo.InvariantCulture, out var amount))
                        throw new InvalidOperationException("The endpoint returned an invalid EOS currency balance.");
                    result.Result = (double)amount;
                }
                result.Message = "EOS balance retrieved successfully.";
            }
            catch (Exception ex)
            {
                OASISErrorHandling.HandleError(ref result, "Error retrieving the EOSIO wallet balance.", ex);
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
            string errorMessage = "Error in GetTransactionsAsync method in EOSIOOASIS. Reason: ";

            try
            {
                if (!IsProviderActivated)
                {
                    var activateResult = ActivateProvider();
                    if (activateResult.IsError)
                    {
                        OASISErrorHandling.HandleError(ref result, $"Failed to activate EOSIO provider: {activateResult.Message}");
                        return result;
                    }
                }
                if (_eosClient == null)
                {
                    OASISErrorHandling.HandleError(ref result, "EOSIO client is not initialized");
                    return result;
                }

                if (request == null || string.IsNullOrWhiteSpace(request.WalletAddress))
                {
                    OASISErrorHandling.HandleError(ref result, "Wallet address is required");
                    return result;
                }

                // nodeos (Leap/Spring) has no per-account history API since history_plugin was removed;
                // account history needs a Hyperion indexer. Report that instead of an empty "success".
                OASISErrorHandling.HandleError(ref result, "EOSIO account history needs a Hyperion indexer (/v2/history/get_actions); nodeos does not serve per-account history.");
                return result;
            }
            catch (Exception ex)
            {
                OASISErrorHandling.HandleError(ref result, string.Concat(errorMessage, ex.Message), ex);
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
            string errorMessage = "Error in GenerateKeyPairAsync method in EOSIOOASIS. Reason: ";

            try
            {
                if (!IsProviderActivated)
                {
                    var activateResult = ActivateProvider();
                    if (activateResult.IsError)
                    {
                        OASISErrorHandling.HandleError(ref result, $"Failed to activate EOSIO provider: {activateResult.Message}");
                        return result;
                    }
                }

                // Real EOSIO K1 key pair in EOSIO formats (eos-sharp): WIF private key, EOS... public key.
                // EOSIO account names are created on chain separately; the public key identifies the wallet.
                var eosKeyPair = EosSharp.Core.Helpers.CryptoHelper.GenerateKeyPair("sha256x2");
                result.Result = new KeyHelper.KeyPairAndWallet
                {
                    PrivateKey = eosKeyPair.PrivateKey,
                    PublicKey = eosKeyPair.PublicKey,
                    WalletAddressLegacy = eosKeyPair.PublicKey
                };
                result.IsError = false;
                result.Message = "EOSIO key pair generated (eos-sharp, secp256k1 K1).";
            }
            catch (Exception ex)
            {
                OASISErrorHandling.HandleError(ref result, string.Concat(errorMessage, ex.Message), ex);
            }
            return result;
        }

    }
}
