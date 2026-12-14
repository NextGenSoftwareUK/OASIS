using System;
using System.Collections.Generic;
using System.Linq;
using System.Net.Http;
using System.Numerics;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using Nethereum.ABI.FunctionEncoding.Attributes;
using Nethereum.Contracts;
using Nethereum.Contracts.ContractHandlers;
using Nethereum.Hex.HexTypes;
using Nethereum.Hex.HexConvertors.Extensions;
using Nethereum.JsonRpc.Client;
using Nethereum.RPC.Eth.DTOs;
using Nethereum.Web3;
using Nethereum.Web3.Accounts;
using NextGenSoftware.OASIS.API.Core;
using NextGenSoftware.OASIS.API.Core.Enums;
using NextGenSoftware.OASIS.API.Core.Helpers;
using NextGenSoftware.OASIS.API.Core.Holons;
using NextGenSoftware.OASIS.API.Core.Interfaces;
using NextGenSoftware.OASIS.API.Core.Interfaces.NFT;
using NextGenSoftware.OASIS.API.Core.Interfaces.NFT.Requests;
using NextGenSoftware.OASIS.API.Core.Interfaces.NFT.Responses;
using NextGenSoftware.OASIS.API.Core.Interfaces.Search;
using NextGenSoftware.OASIS.API.Core.Interfaces.STAR;
using NextGenSoftware.OASIS.API.Core.Interfaces.Wallet.Requests;
using NextGenSoftware.OASIS.API.Core.Interfaces.Wallet.Responses;
using NextGenSoftware.OASIS.API.Core.Objects.Wallet.Requests;
using NextGenSoftware.OASIS.API.Core.Objects.Wallet.Responses;
using NextGenSoftware.OASIS.API.Core.Managers;
using NextGenSoftware.OASIS.API.Core.Managers.Bridge.DTOs;
using NextGenSoftware.OASIS.API.Core.Managers.Bridge.Enums;
using NextGenSoftware.OASIS.API.Core.Objects.NFT;
using NextGenSoftware.OASIS.API.Core.Objects.NFT.Requests;
using NextGenSoftware.OASIS.API.Core.Objects.Search;
using NextGenSoftware.OASIS.API.Core.Objects.Wallets.Response;
using NextGenSoftware.OASIS.API.Core.Utilities;
using NextGenSoftware.OASIS.Common;
using NextGenSoftware.Utilities;
using NextGenSoftware.Utilities.ExtentionMethods;
using NextGenSoftware.OASIS.API.Core.Objects;
using System.IO;
using System.Text;


using NextGenSoftware.OASIS.API.Providers.Web3CoreOASIS;

using NextGenSoftware.OASIS.Providers.Shared.Evm;

namespace NextGenSoftware.OASIS.API.Providers.AvalancheOASIS;

public sealed partial class AvalancheOASIS_Legacy
{
    public OASISResult<ITransactionResponse> SendTransactionByUsername(string fromAvatarUsername, string toAvatarUsername, decimal amount)
        => SendTransactionByUsernameAsync(fromAvatarUsername, toAvatarUsername, amount, "AVAX").Result;

    public OASISResult<ITransactionResponse> SendTransactionByUsername(string fromAvatarUsername, string toAvatarUsername, decimal amount, string token)
        => SendTransactionByUsernameAsync(fromAvatarUsername, toAvatarUsername, amount, token).Result;

    public Task<OASISResult<ITransactionResponse>> SendTransactionByUsernameAsync(string fromAvatarUsername, string toAvatarUsername, decimal amount)
        => SendTransactionByUsernameAsync(fromAvatarUsername, toAvatarUsername, amount, "AVAX");

    public async Task<OASISResult<ITransactionResponse>> SendTransactionByUsernameAsync(string fromAvatarUsername, string toAvatarUsername, decimal amount, string token)
        => await SendFromCallerDefaultWalletAsync("SendTransactionByUsernameAsync", token, amount,
            await WalletManager.Instance.GetAvatarDefaultWalletByUsernameAsync(fromAvatarUsername, false, true, false, Core.Enums.ProviderType.AvalancheOASIS),
            WalletManager.RequireDefaultWallet(await WalletManager.Instance.GetAvatarDefaultWalletByUsernameAsync(toAvatarUsername, false, false, false, Core.Enums.ProviderType.AvalancheOASIS), toAvatarUsername, Core.Enums.ProviderType.AvalancheOASIS),
            fromAvatarUsername);

    private async Task<OASISResult<ITransactionResponse>> SendAvalancheTransaction(string senderAccountPrivateKey, string receiverAccountAddress, decimal amount)
    {
        OASISResult<ITransactionResponse> result = new(new TransactionResponse());
        string errorMessage = "Error in SendAvalancheTransaction method in AvalancheOASIS sending transaction. Reason: ";

        try
        {
            if (!IsProviderActivated || _web3Client == null)
            {
                var activateResult = await ActivateProviderAsync();
                if (activateResult.IsError)
                {
                    OASISErrorHandling.HandleError(ref result, string.Concat(errorMessage, $"Failed to activate Avalanche provider: {activateResult.Message}"));
                    return result;
                }
            }

            // The sender's own account signs; the provider's configured client is never used for a user's send.
            Account senderAccount = new(senderAccountPrivateKey, _chainId);
            TransactionReceipt receipt = await new Web3(senderAccount, _hostURI).Eth.GetEtherTransferService()
                .TransferEtherAndWaitForReceiptAsync(receiverAccountAddress, amount);

            result.Result.TransactionResult = receipt?.TransactionHash;
            if (receipt?.Status?.Value != 1)
            {
                OASISErrorHandling.HandleError(ref result, string.Concat(errorMessage, receipt == null
                    ? "The transaction returned no receipt, so its outcome is unknown."
                    : $"The transaction {receipt.TransactionHash} was mined but reverted."));
                result.ErrorCode = "NATIVE_TRANSACTION_REVERTED";
                return result;
            }
            result.Message = "Transaction sent successfully.";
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
        string errorMessage = "Error in SendNFTAsync method in AvalancheOASIS while sending nft. Reason: ";

        try
        {
            var owner = await EvmOwnerSignedOperations.NftOwnerAsync(transaction?.OwnerPrivateKey, transaction?.TokenId, transaction?.FromWalletAddress, true,
                _chainId, () => IsProviderActivated && _web3Client != null, () => _web3Client, _contractAddress, errorMessage);
            if (owner.IsError)
                return EvmOwnerSignedOperations.Refused<IWeb3NFTTransactionResponse>(owner.ErrorCode, owner.Message);
            if (!Nethereum.Util.AddressUtil.Current.IsValidEthereumAddressHexFormat(transaction.ToWalletAddress))
                return EvmOwnerSignedOperations.Refused<IWeb3NFTTransactionResponse>(EvmOwnerSignedOperations.InvalidRequestErrorCode, string.Concat(errorMessage, "A valid recipient address is required. Nothing was submitted."));

            var (account, tokenId) = owner.Result;
            Function sendNftFunction = new Web3(account, _hostURI).Eth.GetContract(AvalancheContractHelper.Abi, _contractAddress).GetFunction(AvalancheContractHelper.SendNftFuncName);
            object[] args = { account.Address, transaction.ToWalletAddress, tokenId, this.ProviderType.Value.ToString(), this.ProviderType.Value.ToString(), BigInteger.One, transaction.MemoText ?? string.Empty };
            HexBigInteger gasEstimate = await sendNftFunction.EstimateGasAsync(account.Address, null, new HexBigInteger(0), args);
            TransactionReceipt txReceipt = await sendNftFunction.SendTransactionAndWaitForReceiptAsync(account.Address, gasEstimate, new HexBigInteger(0), null, args);

            var outcome = EvmOwnerSignedOperations.ReceiptOutcome(txReceipt, "NFT sent successfully.", errorMessage);
            if (outcome.IsError)
                return EvmOwnerSignedOperations.Refused<IWeb3NFTTransactionResponse>(outcome.ErrorCode, outcome.Message);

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
        catch (Exception ex)
        {
            OASISErrorHandling.HandleError(ref result, string.Concat(errorMessage, ex.Message), ex);
        }

        return result;
    }

    public OASISResult<IWeb3NFTTransactionResponse> MintNFT(IMintWeb3NFTRequest transation)
        => MintNFTAsync(transation).Result;

    public async Task<OASISResult<IWeb3NFTTransactionResponse>> MintNFTAsync(IMintWeb3NFTRequest transaction)
    {
        OASISResult<IWeb3NFTTransactionResponse> result = new();
        string errorMessage = "Error in MintNFTAsync method in AvalancheOASIS while minting nft. Reason: ";

        try
        {
            Function mintFunction = _contract.GetFunction(AvalancheContractHelper.MintFuncName);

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

    public OASISResult<IWeb3NFT> LoadOnChainNFTData(string nftTokenAddress)
    {
        return LoadOnChainNFTDataAsync(nftTokenAddress).Result;
    }

    public async Task<OASISResult<IWeb3NFT>> LoadOnChainNFTDataAsync(string nftTokenAddress)
    {
        var result = new OASISResult<IWeb3NFT>();

        if (!IsProviderActivated)
        {
            OASISErrorHandling.HandleError(ref result, "Avalanche provider is not activated");
            return result;
        }

        // Load NFT data from Avalanche blockchain using smart contract
        try
        {
            // Query Avalanche smart contract for NFT data
            var getNFTFunction = _contract.GetFunction(GetNFTDataFuncName);
            var nftData = await getNFTFunction.CallDeserializingToObjectAsync<NFTStruct>(nftTokenAddress);
            
                var nft = new Web3NFT();
                nft.Id = Guid.NewGuid();
                nft.NFTTokenAddress = nftTokenAddress;
                nft.MetaData.Add("AvalancheEntityId", nftData.EntityId.ToString());
                nft.MetaData.Add("AvalancheInfo", nftData.Info);
            
            result.Result = nft;
            result.IsError = false;
            result.Message = "NFT data loaded successfully from Avalanche";
        }
        catch (Exception ex)
        {
            OASISErrorHandling.HandleError(ref result, $"Error loading NFT data from Avalanche: {ex.Message}");
        }

        return result;
    }

    // NFT-specific lock/unlock methods
    // There is no reviewed NFT escrow on the legacy Avalanche provider: a lock or unlock moved a token from or to an
    // empty address with no owner key. Both refuse explicitly; nothing is read or submitted.
    public OASISResult<IWeb3NFTTransactionResponse> LockNFT(ILockWeb3NFTRequest request)
        => EvmOwnerSignedOperations.NftEscrowUnsupported<IWeb3NFTTransactionResponse>("AvalancheOASIS", "lock");

    public Task<OASISResult<IWeb3NFTTransactionResponse>> LockNFTAsync(ILockWeb3NFTRequest request)
        => Task.FromResult(EvmOwnerSignedOperations.NftEscrowUnsupported<IWeb3NFTTransactionResponse>("AvalancheOASIS", "lock"));

    public OASISResult<IWeb3NFTTransactionResponse> UnlockNFT(IUnlockWeb3NFTRequest request)
        => EvmOwnerSignedOperations.NftEscrowUnsupported<IWeb3NFTTransactionResponse>("AvalancheOASIS", "unlock");

    public Task<OASISResult<IWeb3NFTTransactionResponse>> UnlockNFTAsync(IUnlockWeb3NFTRequest request)
        => Task.FromResult(EvmOwnerSignedOperations.NftEscrowUnsupported<IWeb3NFTTransactionResponse>("AvalancheOASIS", "unlock"));
}
