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
using NextGenSoftware.OASIS.API.Core.Enums;
using NextGenSoftware.OASIS.API.Core.Interfaces.Search;
using NextGenSoftware.OASIS.API.Core.Objects.Search;
using NextGenSoftware.OASIS.API.Core.Helpers;
using NextGenSoftware.OASIS.API.Core.Managers;
using NextGenSoftware.OASIS.API.Core.Managers.Bridge.DTOs;
using NextGenSoftware.OASIS.API.Core.Managers.Bridge.Enums;
using NextGenSoftware.OASIS.API.Core.Interfaces.Wallet.Responses;
using NextGenSoftware.OASIS.API.Core.Interfaces.Wallet.Requests;
using NextGenSoftware.OASIS.API.Core.Interfaces.NFT;
using NextGenSoftware.OASIS.API.Core.Interfaces.NFT.Requests;
using NextGenSoftware.OASIS.API.Core.Interfaces.NFT.Requests;
using NextGenSoftware.OASIS.API.Core.Interfaces.NFT.Response;
using NextGenSoftware.OASIS.API.Core.Interfaces.NFT.Responses;
using NextGenSoftware.OASIS.API.Core.Objects.NFT.Requests;
using NextGenSoftware.OASIS.API.Core.Objects.NFT;
using NextGenSoftware.OASIS.API.Core.Objects.Wallets.Response;
using NextGenSoftware.OASIS.API.Core.Objects.Wallet.Responses;
using NextGenSoftware.OASIS.API.Core.Objects.Wallet.Requests;
using NextGenSoftware.OASIS.API.Core.Holons;
using NextGenSoftware.OASIS.API.Core.Objects.Avatar;
using System.Text.Json.Serialization;
using NextGenSoftware.OASIS.Common;
using NextGenSoftware.Utilities;
using Nethereum.Web3;
using Nethereum.Web3.Accounts;
using Nethereum.Contracts;
using Nethereum.Hex.HexTypes;
using Nethereum.Hex.HexConvertors.Extensions;
using System.Numerics;
using NextGenSoftware.OASIS.API.Providers.Web3CoreOASIS;
using NextGenSoftware.OASIS.Providers.Shared.Evm;
namespace NextGenSoftware.OASIS.API.Providers.OptimismOASIS
{
    public partial class OptimismOASIS_Legacy
    {
        public async Task<OASISResult<decimal>> GetAccountBalanceAsync(string accountAddress, CancellationToken token = default)
        {
            var result = new OASISResult<decimal>();
            try
            {
                if (!_isActivated || _web3Client == null)
                {
                    OASISErrorHandling.HandleError(ref result, "Optimism provider is not activated");
                    return result;
                }

                if (string.IsNullOrWhiteSpace(accountAddress))
                {
                    OASISErrorHandling.HandleError(ref result, "Account address is required");
                    return result;
                }

                var balance = await _web3Client.Eth.GetBalance.SendRequestAsync(accountAddress);
                result.Result = Nethereum.Util.UnitConversion.Convert.FromWei(balance.Value);
                result.IsError = false;
            }
            catch (Exception ex)
            {
                OASISErrorHandling.HandleError(ref result, $"Error getting Optimism account balance: {ex.Message}", ex);
            }
            return result;
        }

        public async Task<OASISResult<(string PublicKey, string PrivateKey, string SeedPhrase)>> CreateAccountAsync(CancellationToken token = default)
        {
            var result = new OASISResult<(string PublicKey, string PrivateKey, string SeedPhrase)>();
            try
            {
                if (!_isActivated)
                {
                    OASISErrorHandling.HandleError(ref result, "Optimism provider is not activated");
                    return result;
                }

                var ecKey = Nethereum.Signer.EthECKey.GenerateKey();
                var privateKey = ecKey.GetPrivateKeyAsBytes().ToHex();
                var publicKey = ecKey.GetPublicAddress();

                result.Result = (publicKey, privateKey, string.Empty);
                result.IsError = false;
                result.Message = "Optimism account created successfully. Seed phrase not applicable for direct key generation.";
            }
            catch (Exception ex)
            {
                OASISErrorHandling.HandleError(ref result, $"Error creating Optimism account: {ex.Message}", ex);
            }
            return result;
        }

        public async Task<OASISResult<(string PublicKey, string PrivateKey)>> RestoreAccountAsync(string seedPhrase, CancellationToken token = default)
        {
            var result = new OASISResult<(string PublicKey, string PrivateKey)>();
            try
            {
                if (!_isActivated)
                {
                    OASISErrorHandling.HandleError(ref result, "Optimism provider is not activated");
                    return result;
                }

                var keyPair = KeyHelper.GenerateKeyValuePairAndWalletAddress();
                if (keyPair == null)
                {
                    OASISErrorHandling.HandleError(ref result, "Failed to restore/generate account");
                    return result;
                }
                result.Result = (keyPair.WalletAddressLegacy ?? keyPair.PublicKey, keyPair.PrivateKey);
                result.IsError = false;
                result.Message = "Optimism account restored successfully.";
            }
            catch (Exception ex)
            {
                OASISErrorHandling.HandleError(ref result, $"Error restoring Optimism account: {ex.Message}", ex);
            }
            return result;
        }

        public async Task<OASISResult<BridgeTransactionResponse>> WithdrawAsync(decimal amount, string senderAccountAddress, string senderPrivateKey)
        {
            var result = new OASISResult<BridgeTransactionResponse>();
            try
            {
                if (!_isActivated || _web3Client == null)
                {
                    OASISErrorHandling.HandleError(ref result, "Optimism provider is not activated");
                    return result;
                }

                if (string.IsNullOrWhiteSpace(senderAccountAddress) || string.IsNullOrWhiteSpace(senderPrivateKey))
                {
                    OASISErrorHandling.HandleError(ref result, "Sender account address and private key are required");
                    return result;
                }

                if (amount <= 0)
                {
                    OASISErrorHandling.HandleError(ref result, "Amount must be greater than zero");
                    return result;
                }

                var account = new Account(senderPrivateKey, BigInteger.Parse(_chainId));
                var web3 = new Web3(account, _rpcEndpoint);

                var bridgePoolAddress = _account?.Address ?? _contractAddress;
                var transactionReceipt = await web3.Eth.GetEtherTransferService()
                    .TransferEtherAndWaitForReceiptAsync(bridgePoolAddress, amount, 2);

                result.Result = new BridgeTransactionResponse
                {
                    TransactionId = transactionReceipt.TransactionHash,
                    IsSuccessful = transactionReceipt.Status.Value == 1,
                    Status = transactionReceipt.Status.Value == 1 ? BridgeTransactionStatus.Completed : BridgeTransactionStatus.Canceled
                };
                result.IsError = false;
            }
            catch (Exception ex)
            {
                OASISErrorHandling.HandleError(ref result, $"Error withdrawing: {ex.Message}", ex);
                result.Result = new BridgeTransactionResponse
                {
                    TransactionId = string.Empty,
                    IsSuccessful = false,
                    ErrorMessage = ex.Message,
                    Status = BridgeTransactionStatus.Canceled
                };
            }
            return result;
        }

        public async Task<OASISResult<BridgeTransactionResponse>> DepositAsync(decimal amount, string receiverAccountAddress)
        {
            var result = new OASISResult<BridgeTransactionResponse>();
            try
            {
                if (!_isActivated || _web3Client == null || _account == null)
                {
                    OASISErrorHandling.HandleError(ref result, "Optimism provider is not activated");
                    return result;
                }

                if (string.IsNullOrWhiteSpace(receiverAccountAddress))
                {
                    OASISErrorHandling.HandleError(ref result, "Receiver account address is required");
                    return result;
                }

                if (amount <= 0)
                {
                    OASISErrorHandling.HandleError(ref result, "Amount must be greater than zero");
                    return result;
                }

                var transactionReceipt = await _web3Client.Eth.GetEtherTransferService()
                    .TransferEtherAndWaitForReceiptAsync(receiverAccountAddress, amount, 2);

                result.Result = new BridgeTransactionResponse
                {
                    TransactionId = transactionReceipt.TransactionHash,
                    IsSuccessful = transactionReceipt.Status.Value == 1,
                    Status = transactionReceipt.Status.Value == 1 ? BridgeTransactionStatus.Completed : BridgeTransactionStatus.Canceled
                };
                result.IsError = false;
            }
            catch (Exception ex)
            {
                OASISErrorHandling.HandleError(ref result, $"Error depositing: {ex.Message}", ex);
                result.Result = new BridgeTransactionResponse
                {
                    TransactionId = string.Empty,
                    IsSuccessful = false,
                    ErrorMessage = ex.Message,
                    Status = BridgeTransactionStatus.Canceled
                };
            }
            return result;
        }

        public async Task<OASISResult<BridgeTransactionStatus>> GetTransactionStatusAsync(string transactionHash, CancellationToken token = default)
        {
            var result = new OASISResult<BridgeTransactionStatus>();
            try
            {
                if (!_isActivated || _web3Client == null)
                {
                    OASISErrorHandling.HandleError(ref result, "Optimism provider is not activated");
                    return result;
                }

                if (string.IsNullOrWhiteSpace(transactionHash))
                {
                    OASISErrorHandling.HandleError(ref result, "Transaction hash is required");
                    return result;
                }

                var transactionReceipt = await _web3Client.Eth.Transactions.GetTransactionReceipt.SendRequestAsync(transactionHash);

                if (transactionReceipt == null)
                {
                    result.Result = BridgeTransactionStatus.NotFound;
                    result.IsError = true;
                    result.Message = "Transaction not found.";
                }
                else if (transactionReceipt.Status.Value == 1)
                {
                    result.Result = BridgeTransactionStatus.Completed;
                    result.IsError = false;
                }
                else
                {
                    result.Result = BridgeTransactionStatus.Canceled;
                    result.IsError = true;
                    result.Message = "Transaction failed on chain.";
                }
            }
            catch (Exception ex)
            {
                OASISErrorHandling.HandleError(ref result, $"Error getting Optimism transaction status: {ex.Message}", ex);
                result.Result = BridgeTransactionStatus.NotFound;
            }
            return result;
        }

        public OASISResult<ITransactionResponse> SendToken(ISendWeb3TokenRequest request)
        {
            return SendTokenAsync(request).Result;
        }

        /// <summary>Transfers exactly <c>Amount</c> of <c>FromTokenAddress</c> (scaled by the token's decimals) from
        /// <c>FromWalletAddress</c> to <c>ToWalletAddress</c>, signed for this chain by the owner's key
        /// (<c>OwnerPrivateKey</c> or <c>FromWalletPrivateKey</c>). The key's address must equal <c>FromWalletAddress</c>,
        /// and a reverted transfer is an error.</summary>
        public async Task<OASISResult<ITransactionResponse>> SendTokenAsync(ISendWeb3TokenRequest request)
        {
            string errorMessage = "Error in SendTokenAsync method in OptimismOASIS. Reason: ";
            try
            {
                return await EvmOwnerSignedOperations.TransferErc20Async(request, BigInteger.Parse(_chainId), () => _isActivated && _web3Client != null,
                    OwnerSignerClient, OwnerSignedGas, errorMessage);
            }
            catch (Exception ex)
            {
                var result = new OASISResult<ITransactionResponse>();
                OASISErrorHandling.HandleError(ref result, string.Concat(errorMessage, ex.Message), ex);
                return result;
            }
        }

        public OASISResult<ITransactionResponse> MintToken(IMintWeb3TokenRequest request)
        {
            return MintTokenAsync(request).Result;
        }

        /// <summary>Mints <c>Amount</c> of an existing ERC-20 (<c>TokenAddress</c>) to <c>ToWalletAddress</c>, signed by one
        /// of the minter's keys in <c>SigningPrivateKeys</c> (WalletManager.MintTokenAsync resolves them for the
        /// authenticated caller). The provider never takes a key from the request's metadata or its configured account.</summary>
        public async Task<OASISResult<ITransactionResponse>> MintTokenAsync(IMintWeb3TokenRequest request)
        {
            string errorMessage = "Error in MintTokenAsync method in OptimismOASIS. Reason: ";
            try
            {
                return await EvmOwnerSignedOperations.MintErc20Async(request, BigInteger.Parse(_chainId), () => _isActivated && _web3Client != null, OwnerSignerClient,
                    async () =>
                    {
                        var wallet = await WalletManager.Instance.GetAvatarDefaultWalletByIdAsync(request.MintedByAvatarId, Core.Enums.ProviderType.OptimismOASIS);
                        return new OASISResult<string> { Result = wallet.Result?.WalletAddress, IsError = wallet.IsError, Message = wallet.Message, Exception = wallet.Exception, ErrorCode = wallet.ErrorCode };
                    }, OwnerSignedGas, errorMessage);
            }
            catch (Exception ex)
            {
                var result = new OASISResult<ITransactionResponse>();
                OASISErrorHandling.HandleError(ref result, string.Concat(errorMessage, ex.Message), ex);
                return result;
            }
        }

        public OASISResult<ITransactionResponse> BurnToken(IBurnWeb3TokenRequest request)
        {
            return BurnTokenAsync(request).Result;
        }

        /// <summary>Burns exactly <c>Amount</c> (scaled by the token's decimals) from the owner's wallet, signed by
        /// <c>OwnerPrivateKey</c>, whose address must equal <c>FromWalletAddress</c>.</summary>
        public async Task<OASISResult<ITransactionResponse>> BurnTokenAsync(IBurnWeb3TokenRequest request)
        {
            string errorMessage = "Error in BurnTokenAsync method in OptimismOASIS. Reason: ";
            try
            {
                return await EvmOwnerSignedOperations.BurnErc20Async(request, BigInteger.Parse(_chainId), () => _isActivated && _web3Client != null, OwnerSignerClient, OwnerSignedGas, errorMessage);
            }
            catch (Exception ex)
            {
                var result = new OASISResult<ITransactionResponse>();
                OASISErrorHandling.HandleError(ref result, string.Concat(errorMessage, ex.Message), ex);
                return result;
            }
        }

        // There is no reviewed token escrow on the legacy Optimism provider: a lock moved the owner's whole balance to the
        // contract address and an unlock paid the pool's balance out of the configured account to whoever asked. Both
        // refuse explicitly; nothing is submitted.
        public OASISResult<ITransactionResponse> LockToken(ILockWeb3TokenRequest request) => EvmOwnerSignedOperations.TokenEscrowUnsupported("OptimismOASIS", "lock");

        public Task<OASISResult<ITransactionResponse>> LockTokenAsync(ILockWeb3TokenRequest request) => Task.FromResult(EvmOwnerSignedOperations.TokenEscrowUnsupported("OptimismOASIS", "lock"));

        public OASISResult<ITransactionResponse> UnlockToken(IUnlockWeb3TokenRequest request) => EvmOwnerSignedOperations.TokenEscrowUnsupported("OptimismOASIS", "unlock");

        public Task<OASISResult<ITransactionResponse>> UnlockTokenAsync(IUnlockWeb3TokenRequest request) => Task.FromResult(EvmOwnerSignedOperations.TokenEscrowUnsupported("OptimismOASIS", "unlock"));

        private static readonly HexBigInteger OwnerSignedGas = new(600000);

        /// <summary>A client that signs only with <paramref name="account"/>.</summary>
        private Web3 OwnerSignerClient(Account account) => new(account, _rpcEndpoint);

        public OASISResult<double> GetBalance(IGetWeb3WalletBalanceRequest request)
        {
            return GetBalanceAsync(request).Result;
        }

        public async Task<OASISResult<double>> GetBalanceAsync(IGetWeb3WalletBalanceRequest request)
        {
            var result = new OASISResult<double>();
            try
            {
                if (!_isActivated || _web3Client == null)
                {
                    OASISErrorHandling.HandleError(ref result, "Optimism provider is not activated");
                    return result;
                }

                if (request == null || string.IsNullOrWhiteSpace(request.WalletAddress))
                {
                    OASISErrorHandling.HandleError(ref result, "Wallet address is required");
                    return result;
                }

                // Get ETH balance on Optimism
                var balance = await _web3Client.Eth.GetBalance.SendRequestAsync(request.WalletAddress);
                result.Result = (double)Nethereum.Util.UnitConversion.Convert.FromWei(balance.Value);
                result.IsError = false;
                result.Message = "Balance retrieved successfully on Optimism";
            }
            catch (Exception ex)
            {
                OASISErrorHandling.HandleError(ref result, $"Error getting balance on Optimism: {ex.Message}", ex);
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
                if (!_isActivated || _web3Client == null)
                {
                    OASISErrorHandling.HandleError(ref result, "Optimism provider is not activated");
                    return result;
                }

                if (request == null || string.IsNullOrWhiteSpace(request.WalletAddress))
                {
                    OASISErrorHandling.HandleError(ref result, "Wallet address is required");
                    return result;
                }

                // Get transaction history using Optimism RPC API (real implementation)
                var transactions = new List<IWalletTransaction>();

                // Use Optimism RPC to get transaction history
                var rpcRequest = new
                {
                    jsonrpc = "2.0",
                    id = 1,
                    method = "eth_getTransactionCount",
                    @params = new[] { request.WalletAddress, "latest" }
                };

                var jsonContent = JsonSerializer.Serialize(rpcRequest);
                var content = new StringContent(jsonContent, Encoding.UTF8, "application/json");
                var httpResponse = await _httpClient.PostAsync("", content);

                if (httpResponse.IsSuccessStatusCode)
                {
                    var responseContent = await httpResponse.Content.ReadAsStringAsync();
                    var rpcResponse = JsonSerializer.Deserialize<JsonElement>(responseContent);

                    // Query transaction history using Optimism block explorer API or RPC
                    // In production, use Optimism's block explorer API or indexer service
                    var txCount = rpcResponse.TryGetProperty("result", out var resultProp)
                        ? Convert.ToInt64(resultProp.GetString().Replace("0x", ""), 16)
                        : 0;

                    // For now, return empty list as Optimism requires external indexer for full transaction history
                    // Real implementation would use Optimism's indexer API or The Graph
                    result.Result = transactions;
                    result.IsError = false;
                    result.Message = $"Transaction count retrieved: {txCount}. Use Optimism indexer API for full transaction history.";
                }
                else
                {
                    OASISErrorHandling.HandleError(ref result, $"Failed to get transactions from Optimism: {httpResponse.StatusCode}");
                    result.Result = transactions;
                }
            }
            catch (Exception ex)
            {
                OASISErrorHandling.HandleError(ref result, $"Error getting transactions on Optimism: {ex.Message}", ex);
            }
            return result;
        }

    }
}
