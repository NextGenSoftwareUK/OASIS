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
using NextGenSoftware.OASIS.API.Core.Interfaces.Search;
using NextGenSoftware.OASIS.API.Core.Objects.Search;
using NextGenSoftware.OASIS.API.Core.Interfaces.Wallet.Requests;
using NextGenSoftware.OASIS.API.Core.Interfaces.Wallet.Responses;
using NextGenSoftware.OASIS.API.Core.Interfaces.Wallet;
using NextGenSoftware.OASIS.API.Core.Objects.Wallet.Requests;
using NextGenSoftware.OASIS.API.Core.Objects.Wallet.Responses;
using LockWeb3TokenRequest = NextGenSoftware.OASIS.API.Core.Objects.Wallet.Requests.LockWeb3TokenRequest;
using NextGenSoftware.OASIS.API.Core.Objects.Wallets;
using NextGenSoftware.OASIS.API.Core.Objects.Wallets.Response;
using NextGenSoftware.OASIS.API.Core.Interfaces.Wallet;
using NextGenSoftware.Utilities;
using NextGenSoftware.OASIS.API.Core.Managers;
using NextGenSoftware.OASIS.API.Core.Managers.Bridge.DTOs;
using NextGenSoftware.OASIS.API.Core.Managers.Bridge.Enums;
using NextGenSoftware.OASIS.API.Core.Utilities;
using NextGenSoftware.OASIS.API.Providers.MidenOASIS.Infrastructure.Services.Miden;
using NextGenSoftware.OASIS.API.Providers.MidenOASIS.Models;
using NextGenSoftware.OASIS.Common;
using System.Text.Json;

namespace NextGenSoftware.OASIS.API.Providers.MidenOASIS
{
    public partial class MidenOASIS
    {
        /// <summary>
        /// Gets the bridge service for cross-chain operations
        /// </summary>
        public MidenBridgeService GetBridgeService()
        {
            return _bridgeService;
        }

        public async Task<OASISResult<PrivateNote>> CreatePrivateNoteAsync(decimal value, string ownerPublicKey, string assetId = null, string metadata = null)
        {
            var result = new OASISResult<PrivateNote>();
            try
            {
                if (!IsProviderActivated)
                {
                    var activateResult = await ActivateProviderAsync();
                    if (activateResult.IsError)
                    {
                        OASISErrorHandling.HandleError(ref result, $"Failed to activate Miden provider: {activateResult.Message}");
                        return result;
                    }
                }
                if (_midenService == null)
                {
                    OASISErrorHandling.HandleError(ref result, "Miden service is not initialized");
                    return result;
                }

                result.Result = await _midenService.CreatePrivateNoteAsync(value, ownerPublicKey, assetId, metadata);
                result.IsError = false;
            }
            catch (Exception ex)
            {
                OASISErrorHandling.HandleError(ref result, ex.Message, ex);
            }

            return result;
        }

        public async Task<OASISResult<STARKProof>> GenerateSTARKProofAsync(string programHash, object inputs, object outputs)
        {
            var result = new OASISResult<STARKProof>();
            try
            {
                if (!IsProviderActivated)
                {
                    var activateResult = await ActivateProviderAsync();
                    if (activateResult.IsError)
                    {
                        OASISErrorHandling.HandleError(ref result, $"Failed to activate Miden provider: {activateResult.Message}");
                        return result;
                    }
                }
                if (_midenService == null)
                {
                    OASISErrorHandling.HandleError(ref result, "Miden service is not initialized");
                    return result;
                }

                result.Result = await _midenService.GenerateSTARKProofAsync(programHash, inputs, outputs);
                result.IsError = false;
            }
            catch (Exception ex)
            {
                OASISErrorHandling.HandleError(ref result, ex.Message, ex);
            }
            return result;
        }

        public async Task<OASISResult<bool>> VerifySTARKProofAsync(STARKProof proof)
        {
            var result = new OASISResult<bool>();
            try
            {
                if (!IsProviderActivated)
                {
                    var activateResult = await ActivateProviderAsync();
                    if (activateResult.IsError)
                    {
                        OASISErrorHandling.HandleError(ref result, $"Failed to activate Miden provider: {activateResult.Message}");
                        return result;
                    }
                }
                if (_midenService == null)
                {
                    OASISErrorHandling.HandleError(ref result, "Miden service is not initialized");
                    return result;
                }

                result.Result = await _midenService.VerifySTARKProofAsync(proof);
                result.IsError = false;
            }
            catch (Exception ex)
            {
                OASISErrorHandling.HandleError(ref result, ex.Message, ex);
            }
            return result;
        }

        public async Task<OASISResult<PrivateNote>> NullifyNoteAsync(string noteId, STARKProof proof)
        {
            var result = new OASISResult<PrivateNote>();
            try
            {
                if (!IsProviderActivated)
                {
                    var activateResult = await ActivateProviderAsync();
                    if (activateResult.IsError)
                    {
                        OASISErrorHandling.HandleError(ref result, $"Failed to activate Miden provider: {activateResult.Message}");
                        return result;
                    }
                }
                if (_midenService == null)
                {
                    OASISErrorHandling.HandleError(ref result, "Miden service is not initialized");
                    return result;
                }

                result.Result = await _midenService.NullifyNoteAsync(noteId, proof);
                result.IsError = false;
            }
            catch (Exception ex)
            {
                OASISErrorHandling.HandleError(ref result, ex.Message, ex);
            }
            return result;
        }

        // A token transfer on Miden is a transaction proven with the owner's account key. OASIS holds no Miden account key, so every
        // operation that would move tokens refuses. Creating a private note alone moves nothing.
        internal const string UnsupportedReason = "OASIS cannot sign for a Miden account yet.";

        private static OASISResult<T> Unsupported<T>(string operation) => UnsupportedProviderOperation.Refuse<T>(nameof(MidenOASIS), operation, UnsupportedReason);

        public Task<OASISResult<string>> MintOnMidenAsync(string midenAddress, decimal amount, string zcashTxHash, string viewingKey)
            => Task.FromResult(Unsupported<string>("mint against an unverified Zcash transaction"));

        public Task<OASISResult<string>> LockOnMidenAsync(string midenAddress, decimal amount, string zcashAddress)
            => Task.FromResult(Unsupported<string>("lock tokens for Zcash"));

        public Task<OASISResult<string>> ReleaseFromMidenAsync(string midenAddress, decimal amount, string zcashAddress)
            => Task.FromResult(Unsupported<string>("release tokens to Zcash"));

        // For now, implementing minimal set for bridge functionality

        public async Task<OASISResult<decimal>> GetAccountBalanceAsync(string accountAddress, CancellationToken token = default)
        {
            var result = new OASISResult<decimal>();
            try
            {
                if (!IsProviderActivated || _bridgeService == null)
                {
                    OASISErrorHandling.HandleError(ref result, "Miden provider is not activated");
                    return result;
                }

                return await _bridgeService.GetAccountBalanceAsync(accountAddress, token);
            }
            catch (Exception ex)
            {
                OASISErrorHandling.HandleError(ref result, $"Error getting account balance: {ex.Message}", ex);
                return result;
            }
        }

        public async Task<OASISResult<(string PublicKey, string PrivateKey, string SeedPhrase)>> CreateAccountAsync(CancellationToken token = default)
        {
            var result = new OASISResult<(string PublicKey, string PrivateKey, string SeedPhrase)>();
            try
            {
                if (!IsProviderActivated || _bridgeService == null)
                {
                    OASISErrorHandling.HandleError(ref result, "Miden provider is not activated");
                    return result;
                }

                return await _bridgeService.CreateAccountAsync(token);
            }
            catch (Exception ex)
            {
                OASISErrorHandling.HandleError(ref result, $"Error creating account: {ex.Message}", ex);
                return result;
            }
        }

        public async Task<OASISResult<(string PublicKey, string PrivateKey)>> RestoreAccountAsync(string seedPhrase, CancellationToken token = default)
        {
            var result = new OASISResult<(string PublicKey, string PrivateKey)>();
            try
            {
                if (!IsProviderActivated || _bridgeService == null)
                {
                    OASISErrorHandling.HandleError(ref result, "Miden provider is not activated");
                    return result;
                }

                return await _bridgeService.RestoreAccountAsync(seedPhrase, token);
            }
            catch (Exception ex)
            {
                OASISErrorHandling.HandleError(ref result, $"Error restoring account: {ex.Message}", ex);
                return result;
            }
        }

        public Task<OASISResult<BridgeTransactionResponse>> WithdrawAsync(decimal amount, string senderAccountAddress, string senderPrivateKey)
            => _bridgeService.WithdrawAsync(amount, senderAccountAddress, senderPrivateKey);

        public Task<OASISResult<BridgeTransactionResponse>> DepositAsync(decimal amount, string receiverAccountAddress)
            => _bridgeService.DepositAsync(amount, receiverAccountAddress);

        public Task<OASISResult<BridgeTransactionStatus>> GetTransactionStatusAsync(string transactionHash, CancellationToken token = default)
            => _bridgeService.GetTransactionStatusAsync(transactionHash, token);

        public OASISResult<ITransactionResponse> SendToken(ISendWeb3TokenRequest request) => Unsupported<ITransactionResponse>("send a token");

        public Task<OASISResult<ITransactionResponse>> SendTokenAsync(ISendWeb3TokenRequest request) => Task.FromResult(SendToken(request));
    }
}
