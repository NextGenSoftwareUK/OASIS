using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Numerics;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using Nethereum.ABI.FunctionEncoding.Attributes;
using Nethereum.Contracts;
using Nethereum.Contracts.ContractHandlers;
using Nethereum.Hex.HexConvertors.Extensions;
using Nethereum.Hex.HexTypes;
using Nethereum.JsonRpc.Client;
using Nethereum.RPC.Eth.DTOs;
using Nethereum.Signer;
using Nethereum.Util;
using Nethereum.Web3;
using Nethereum.Web3.Accounts;
using Newtonsoft.Json;
using NextGenSoftware.OASIS.API.Core;
using NextGenSoftware.OASIS.API.Core.Enums;
using NextGenSoftware.OASIS.API.Core.Helpers;
using NextGenSoftware.OASIS.API.Core.Holons;
using NextGenSoftware.OASIS.API.Core.Interfaces;
using NextGenSoftware.OASIS.API.Core.Interfaces.Avatar;
using NextGenSoftware.OASIS.API.Core.Interfaces.NFT;
using NextGenSoftware.OASIS.API.Core.Interfaces.NFT.Requests;
using NextGenSoftware.OASIS.API.Core.Interfaces.NFT.Responses;
using NextGenSoftware.OASIS.API.Core.Interfaces.Search;
using NextGenSoftware.OASIS.API.Core.Interfaces.STAR;
using NextGenSoftware.OASIS.API.Core.Interfaces.Wallet.Requests;
using NextGenSoftware.OASIS.API.Core.Interfaces.Wallet.Response;
using NextGenSoftware.OASIS.API.Core.Interfaces.Wallet.Responses;
using NextGenSoftware.OASIS.API.Core.Managers;
using NextGenSoftware.OASIS.API.Core.Managers.Bridge.DTOs;
using NextGenSoftware.OASIS.API.Core.Managers.Bridge.Enums;
using NextGenSoftware.OASIS.API.Core.Objects;
using NextGenSoftware.OASIS.API.Core.Objects.NFT;
using NextGenSoftware.OASIS.API.Core.Objects.NFT.Requests;
using NextGenSoftware.OASIS.API.Core.Objects.Search;
using NextGenSoftware.OASIS.API.Core.Objects.Wallet.Requests;
using NextGenSoftware.OASIS.API.Core.Objects.Wallet.Responses;
using NextGenSoftware.OASIS.API.Core.Objects.Wallets.Response;
using NextGenSoftware.OASIS.API.Core.Utilities;
using NextGenSoftware.OASIS.Common;
using NextGenSoftware.Utilities;
using NextGenSoftware.Utilities.ExtentionMethods;
using static NextGenSoftware.Utilities.KeyHelper;
using NextGenSoftware.OASIS.API.Providers.Web3CoreOASIS;


using NextGenSoftware.OASIS.Providers.Shared.Evm;

namespace NextGenSoftware.OASIS.API.Providers.ArbitrumOASIS;

public sealed partial class ArbitrumOASIS
{

    private async Task<OASISResult<ITransactionResponse>> SendArbitrumTransaction(string senderAccountPrivateKey, string receiverAccountAddress, decimal amount)
    {
        OASISResult<ITransactionResponse> result = new();
        string errorMessage = "Error in SendArbitrumTransaction method in ArbitrumOASIS sending transaction. Reason: ";

        try
        {
            if (!IsProviderActivated || _web3Client == null)
            {
                OASISErrorHandling.HandleError(ref result, string.Concat(errorMessage, "Arbitrum provider is not activated"));
                return result;
            }

            // The sender's own account signs; the provider's configured client is never used for a user's send.
            Account senderEthAccount = new(senderAccountPrivateKey, _chainId);
            TransactionReceipt receipt = await SignerClient(senderEthAccount).Eth.GetEtherTransferService()
                .TransferEtherAndWaitForReceiptAsync(receiverAccountAddress, amount);
            return EvmOwnerSignedOperations.ReceiptOutcome(receipt, "Transaction sent successfully.", errorMessage);
        }
        catch (Exception ex)
        {
            OASISErrorHandling.HandleError(ref result, string.Concat(errorMessage, ex.Message), ex);
        }

        return result;
    }

    public OASISResult<IWeb3NFTTransactionResponse> SendNFT(ISendWeb3NFTRequest transaction)
        => SendNFTAsync(transaction).Result;


    /// <summary>Transfers an NFT of the storage contract, signed by the owner's key. The key's address must equal
    /// <c>FromWalletAddress</c> and the token's on-chain owner; no native value is attached.</summary>
    public async Task<OASISResult<IWeb3NFTTransactionResponse>> SendNFTAsync(ISendWeb3NFTRequest transaction)
    {
        OASISResult<IWeb3NFTTransactionResponse> result = new();
        string errorMessage = "Error in SendNFTAsync method in ArbitrumOASIS while sending nft. Reason: ";

        try
        {
            var owner = await EvmOwnerSignedOperations.NftOwnerAsync(transaction?.OwnerPrivateKey, transaction?.TokenId, transaction?.FromWalletAddress, true,
                _chainId, () => IsProviderActivated && _web3Client != null, () => _web3Client, _contractAddress, errorMessage);
            if (owner.IsError)
                return NftRefused(owner);
            if (!AddressUtil.Current.IsValidEthereumAddressHexFormat(transaction.ToWalletAddress))
                return EvmOwnerSignedOperations.Refused<IWeb3NFTTransactionResponse>(EvmOwnerSignedOperations.InvalidRequestErrorCode, string.Concat(errorMessage, "A valid recipient address is required. Nothing was submitted."));

            var (account, tokenId) = owner.Result;
            Function sendNftFunction = SignerClient(account).Eth.GetContract(ArbitrumContractHelper.Abi, _contractAddress).GetFunction(ArbitrumContractHelper.SendNftFuncName);
            HexBigInteger gasEstimate = await sendNftFunction.EstimateGasAsync(account.Address, null, new HexBigInteger(0),
                account.Address, transaction.ToWalletAddress, tokenId, "None", "None", BigInteger.One, transaction.MemoText ?? string.Empty);
            TransactionReceipt txReceipt = await sendNftFunction.SendTransactionAndWaitForReceiptAsync(account.Address, gasEstimate, new HexBigInteger(0), null,
                account.Address, transaction.ToWalletAddress, tokenId, "None", "None", BigInteger.One, transaction.MemoText ?? string.Empty);

            var outcome = EvmOwnerSignedOperations.ReceiptOutcome(txReceipt, "NFT sent successfully.", errorMessage);
            if (outcome.IsError)
                return new OASISResult<IWeb3NFTTransactionResponse> { IsError = true, ErrorCode = outcome.ErrorCode, Message = outcome.Message };

            result.Result = new Web3NFTTransactionResponse
            {
                Web3NFT = new Web3NFT() { MemoText = transaction.MemoText, NFTTokenAddress = _contractAddress, TokenId = tokenId.ToString(), SendNFTTransactionHash = txReceipt.TransactionHash },
                TransactionResult = txReceipt.TransactionHash
            };
            result.IsError = false;
            result.IsSaved = true;
        }
        catch (RpcResponseException ex)
        {
            OASISErrorHandling.HandleError(ref result, string.Concat(errorMessage, ex.RpcError.Data), ex);
        }
        catch (SmartContractCustomErrorRevertException ex)
        {
            OASISErrorHandling.HandleError(ref result, string.Concat(errorMessage, ex.ExceptionEncodedData), ex);
        }
        catch (Exception ex)
        {
            OASISErrorHandling.HandleError(ref result, string.Concat(errorMessage, ex.Message), ex);
        }

        return result;
    }

    private static OASISResult<IWeb3NFTTransactionResponse> NftRefused<T>(OASISResult<T> refusal)
        => new() { IsError = true, ErrorCode = refusal.ErrorCode, Message = refusal.Message };

    public OASISResult<IWeb3NFTTransactionResponse> MintNFT(IMintWeb3NFTRequest transation)
        => MintNFTAsync(transation).Result;

    public async Task<OASISResult<IWeb3NFTTransactionResponse>> MintNFTAsync(IMintWeb3NFTRequest transaction)
    {
        OASISResult<IWeb3NFTTransactionResponse> result = new();
        string errorMessage = "Error in MintNFTAsync method in ArbitrumOASIS while minting nft. Reason: ";

        try
        {
            if (_contract == null || _oasisAccount == null)
                throw new InvalidOperationException("ArbitrumOASIS is not activated; ActivateProvider must succeed before minting.");

            Function mintFunction = _contract.GetFunction(ArbitrumContractHelper.MintFuncName);

            HexBigInteger gasEstimate = await mintFunction.EstimateGasAsync(
                from: _oasisAccount.Address,
                //from: transaction.MintWalletAddress,
                gas: null,
                value: null,
                //transaction.MintWalletAddress,
                _oasisAccount.Address,
                transaction.JSONMetaDataURL
            );
            HexBigInteger gasPrice = await _web3Client.Eth.GasPrice.SendRequestAsync();

            TransactionReceipt txReceipt = await mintFunction.SendTransactionAndWaitForReceiptAsync(
                _oasisAccount.Address,
                //transaction.MintWalletAddress,
                gas: gasEstimate,
                value: gasPrice,
                receiptRequestCancellationToken: null,
                //transaction.MintWalletAddress,
                _oasisAccount.Address,
                transaction.JSONMetaDataURL
            );

            if (txReceipt.HasErrors() is true && txReceipt.Logs.Any())
            {
                OASISErrorHandling.HandleError(ref result, string.Concat(errorMessage, txReceipt.Logs));
                return result;
            }

            IWeb3NFTTransactionResponse response = new Web3NFTTransactionResponse
            {
                Web3NFT = new Web3NFT()
                {
                    MemoText = transaction.MemoText,
                    MintTransactionHash = txReceipt.TransactionHash
                },
                TransactionResult = txReceipt.TransactionHash
            };

            result.Result = response;
            result.IsError = false;
            result.IsSaved = true;
        }
        catch (RpcResponseException ex)
        {
            OASISErrorHandling.HandleError(ref result, string.Concat(errorMessage, ex.RpcError.Message), ex);
        }
        catch (SmartContractCustomErrorRevertException ex)
        {
            OASISErrorHandling.HandleError(ref result, string.Concat(errorMessage, ex.ExceptionEncodedData), ex);
        }
        catch (Exception ex)
        {
            OASISErrorHandling.HandleError(ref result, string.Concat(errorMessage, ex.Message), ex);
        }

        return result;
    }

    public OASISResult<IWeb3NFTTransactionResponse> BurnNFT(IBurnWeb3NFTRequest request)
    {
        return BurnNFTAsync(request).Result;
    }

    /// <summary>Burns an NFT, signed by the owner's key; the key's wallet must be the token's on-chain owner.</summary>
    public async Task<OASISResult<IWeb3NFTTransactionResponse>> BurnNFTAsync(IBurnWeb3NFTRequest request)
    {
        string errorMessage = "Error in BurnNFTAsync method in ArbitrumOASIS while burning the nft. Reason: ";
        try
        {
            var contract = string.IsNullOrWhiteSpace(request?.NFTTokenAddress) ? _contractAddress : request.NFTTokenAddress;
            var burned = await EvmOwnerSignedOperations.BurnNftAsync(request, contract, _chainId, () => IsProviderActivated && _web3Client != null,
                () => _web3Client, SignerClient, _gasLimit, errorMessage);
            return new OASISResult<IWeb3NFTTransactionResponse>
            {
                IsError = burned.IsError, ErrorCode = burned.ErrorCode, Message = burned.Message, IsSaved = !burned.IsError,
                Result = burned.IsError ? null : new Web3NFTTransactionResponse { TransactionResult = burned.Result.TransactionResult }
            };
        }
        catch (Exception ex)
        {
            OASISResult<IWeb3NFTTransactionResponse> result = new();
            OASISErrorHandling.HandleError(ref result, string.Concat(errorMessage, ex.Message), ex);
            return result;
        }
    }
}
