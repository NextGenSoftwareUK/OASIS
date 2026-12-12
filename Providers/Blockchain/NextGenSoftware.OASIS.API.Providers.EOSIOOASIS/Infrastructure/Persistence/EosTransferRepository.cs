using System;
using System.Collections.Generic;
using System.Globalization;
using System.Threading.Tasks;
using EosSharp;
using EosSharp.Core;
using EosSharp.Core.Api.v1;
using EosSharp.Core.Exceptions;
using EosSharp.Core.Providers;
using NextGenSoftware.Logging;
using NextGenSoftware.OASIS.API.Core.Helpers;
using NextGenSoftware.OASIS.API.Core.Interfaces.Wallet.Responses;
using NextGenSoftware.OASIS.API.Core.Objects.Wallet.Responses;
using NextGenSoftware.OASIS.API.Providers.EOSIOOASIS.Infrastructure.Repository;
using NextGenSoftware.OASIS.API.Providers.EOSIOOASIS.Infrastructure.EOSClient;
using NextGenSoftware.OASIS.Common;
//using Action = EosSharp.Core.Api.v1.Action;

namespace NextGenSoftware.OASIS.API.Providers.EOSIOOASIS.Infrastructure.Persistence
{
    public class EosTransferRepository : IEosTransferRepository
    {
        private readonly string _chainUrl;
        private readonly string _chainId;
        private readonly string _tokenSymbol;

        /// <summary>
        /// Every transfer is signed by the sender's own key, passed per call, with the sender as the actor. The
        /// repository holds no key, so the server account in the EOSIO DNA block can never sign a transfer.
        /// </summary>
        public EosTransferRepository(string eosChainUrl, string eosChainId, string tokenSymbol)
        {
            _chainUrl = eosChainUrl.TrimEnd('/');
            _chainId = eosChainId;
            _tokenSymbol = tokenSymbol;
        }

        private EosBase SignedBy(string privateKey) => new CompatibleEosClient(new EosConfigurator
        {
            HttpEndpoint = _chainUrl,
            ChainId = _chainId,
            ExpireSeconds = 60,
            SignProvider = new DefaultSignProvider(privateKey)
        });

        private static bool RefuseUnsigned(ref OASISResult<ITransactionResponse> result, string fromAccountName, string fromPrivateKey, string toAccountName)
        {
            if (!string.IsNullOrWhiteSpace(fromAccountName) && !string.IsNullOrWhiteSpace(fromPrivateKey) && !string.IsNullOrWhiteSpace(toAccountName))
                return false;
            OASISErrorHandling.HandleError(ref result, $"EOSIO transfers are signed only by the sender's own key with the sender as the actor. The sender account, its private key and the recipient are required (sender: '{fromAccountName}'). Nothing was sent; OASIS never signs a transfer with the server account.");
            return true;
        }

        public async Task<OASISResult<ITransactionResponse>> TransferEosToken(string fromAccountName, string fromPrivateKey, string toAccountName, decimal amount)
        {
            var result = new OASISResult<ITransactionResponse>(new TransactionResponse());
            string errorMessageTemplate = "Error occured while executing a transfer request! Reason: {0}";
            if (RefuseUnsigned(ref result, fromAccountName, fromPrivateKey, toAccountName))
                return result;

            try
            {
                var pushTransactionResult = await SignedBy(fromPrivateKey).CreateTransaction(new EosSharp.Core.Api.v1.Transaction
                {
                    actions = new List<EosSharp.Core.Api.v1.Action>
                    {
                        new()
                        {
                            account = "eosio.token",
                            name = "transfer",
                            authorization = new List<PermissionLevel>
                            {
                                new()
                                {
                                    actor = fromAccountName,
                                    permission = "active"
                                }
                            },
                            data = new
                            {
                                from = fromAccountName,
                                to = toAccountName,
                                quantity = $"{amount.ToString("F4", CultureInfo.InvariantCulture)} {_tokenSymbol}",
                                memo = "OASIS transferring"
                            }
                        }
                    }
                });
                
                result.Result.TransactionResult = pushTransactionResult;
                TransactionHelper.CheckForTransactionErrors(ref result);

                if (!result.IsError)
                {
                    result.Message = "Transferring token request was successful. " +
                        $"Received transaction hash response: {pushTransactionResult}. " +
                        $"Transfer token from: from: {fromAccountName}, to: {toAccountName}, amount: {amount}";

                    LoggingManager.Log(result.Message, LogType.Info);
                }
            }
            catch (ApiException e)
            {
                var apiErrorMessage = $"{e.Message} Status: {e.StatusCode}, Content: {e.Content}.";
                OASISErrorHandling.HandleError(ref result, string.Format(errorMessageTemplate, apiErrorMessage), e);
            }
            catch (ApiErrorException e)
            {
                var apiErrorMessage = $"{e.Message} Code: {e.code}, Message: {e.message}, Details: {string.Join(',', e.error.details)}.";
                OASISErrorHandling.HandleError(ref result, string.Format(errorMessageTemplate, apiErrorMessage), e);
            }
            catch (Exception e)
            {
                OASISErrorHandling.HandleError(ref result, string.Format(errorMessageTemplate, e.Message), e);
            }
            
            return result;
        }

        public async Task<OASISResult<ITransactionResponse>> TransferEosNft(string fromAccountName, string fromPrivateKey, string toAccountName, decimal amount, string nftSymbol)
        {
            var result = new OASISResult<ITransactionResponse>(new TransactionResponse());
            string errorMessageTemplate = "Error occured whilst executing a transfer nft request! Reason: {0}";
            if (RefuseUnsigned(ref result, fromAccountName, fromPrivateKey, toAccountName))
                return result;

            try
            {
                var pushNftTransactionResult = await SignedBy(fromPrivateKey).CreateTransaction(new EosSharp.Core.Api.v1.Transaction
                {
                    actions = new List<EosSharp.Core.Api.v1.Action>
                    {
                        new()
                        {
                            account = "eosio.nft",
                            name = "transfer",
                            authorization = new List<PermissionLevel>
                            {
                                new()
                                {
                                    actor = fromAccountName,
                                    permission = "active"
                                }
                            },
                            data = new
                            {
                                from = fromAccountName,
                                to = toAccountName,
                                quantity = $"{amount} {nftSymbol}",
                                memo = "OASIS nft transferring"
                            }
                        }
                    }
                });

                result.Result.TransactionResult = pushNftTransactionResult;
                TransactionHelper.CheckForTransactionErrors(ref result, true, errorMessageTemplate.Substring(0, errorMessageTemplate.Length - 4));

                if (!result.IsError)
                {
                    result.Message = "Transferring nft request was successful. " +
                    $"Received transaction hash response: {pushNftTransactionResult}. " +
                    $"Transfer nft {nftSymbol} from: from: {fromAccountName}, to: {toAccountName}, amount: {amount}";

                    LoggingManager.Log(result.Message, LogType.Info);
                }
            }
            catch (ApiException e)
            {
                var apiErrorMessage = $"{e.Message} Status: {e.StatusCode}, Content: {e.Content}.";
                OASISErrorHandling.HandleError(ref result, string.Format(errorMessageTemplate, apiErrorMessage), e);
            }
            catch (ApiErrorException e)
            {
                var apiErrorMessage = $"{e.Message} Code: {e.code}, Message: {e.message}, Details: {string.Join(',', e.error.details)}.";
                OASISErrorHandling.HandleError(ref result, string.Format(errorMessageTemplate, apiErrorMessage), e);
            }
            catch (Exception e)
            {
                OASISErrorHandling.HandleError(ref result, string.Format(errorMessageTemplate, e.Message), e);
            }
            
            return result;
        }
    }
}
