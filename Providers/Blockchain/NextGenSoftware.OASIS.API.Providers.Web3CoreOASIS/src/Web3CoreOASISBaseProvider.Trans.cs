using NextGenSoftware.OASIS.API.Core;
using NextGenSoftware.OASIS.API.Core.Enums;
using NextGenSoftware.OASIS.API.Core.Interfaces;
using NextGenSoftware.OASIS.API.Core.Interfaces.Search;
using NextGenSoftware.OASIS.API.Core.Interfaces.STAR;
using NextGenSoftware.OASIS.API.Core.Managers;
using NextGenSoftware.OASIS.API.Core.Objects.Search;
using NextGenSoftware.OASIS.Common;
using Nethereum.JsonRpc.Client;
using NextGenSoftware.OASIS.API.Core.Utilities;
using Nethereum.RPC.Eth.DTOs;
using NextGenSoftware.OASIS.API.Core.Holons;
using NextGenSoftware.OASIS.API.Core.Helpers;
using System.Text;
using System.Threading.Tasks;
using System;
using System.Collections.Generic;
using System.Linq;
using Nethereum.Contracts;
using NextGenSoftware.OASIS.API.Core.Objects.NFT;
using NextGenSoftware.OASIS.API.Core.Objects.Wallets.Response;
using System.Net.Http;
using Newtonsoft.Json;
using System.Numerics;
using NextGenSoftware.OASIS.API.Core.Interfaces.NFT;
using NextGenSoftware.OASIS.API.Core.Interfaces.NFT.Requests;
using NextGenSoftware.OASIS.API.Core.Interfaces.NFT.Responses;
using NextGenSoftware.OASIS.API.Core.Objects.NFT.Requests;
using NextGenSoftware.OASIS.API.Core.Interfaces.Wallet.Responses;
using NextGenSoftware.OASIS.API.Core.Interfaces.Wallet.Requests;
using NextGenSoftware.OASIS.API.Core.Managers.Bridge.DTOs;
using NextGenSoftware.OASIS.API.Core.Managers.Bridge.Enums;
using NextGenSoftware.Utilities;
using NextGenSoftware.Utilities.ExtentionMethods;
using NextGenSoftware.OASIS.API.Core.Objects;
using System.IO;
using System.Threading;
using Nethereum.Web3.Accounts;
using Nethereum.Hex.HexConvertors.Extensions;
using Nethereum.Web3;
using Nethereum.Util;
using Nethereum.Hex.HexTypes;
using NextGenSoftware.OASIS.API.Core.Objects.Wallets;
using NextGenSoftware.OASIS.API.Core.Interfaces.Wallet;
using NextGenSoftware.OASIS.API.Core.Objects.Wallet.Responses;
using NextGenSoftware.OASIS.API.Core.Objects.Wallet.Requests;
using NextGenSoftware.OASIS.API.Core.Interfaces.Wallet.Response;
using static NextGenSoftware.Utilities.KeyHelper;

namespace NextGenSoftware.OASIS.API.Providers.Web3CoreOASIS;

public partial class Web3CoreOASISBaseProvider
{
    private readonly SemaphoreSlim _nftSigningGate = new(1, 1);
    public OASISResult<IWeb3NFTTransactionResponse> SendNFT(ISendWeb3NFTRequest transaction)
        => SendNFTAsync(transaction).Result;


    public async Task<OASISResult<IWeb3NFTTransactionResponse>> SendNFTAsync(ISendWeb3NFTRequest transaction)
    {
        OASISResult<IWeb3NFTTransactionResponse> result = new();
        string errorMessage = "Error in SendNFTAsync method in Web3CoreOASIS while sending nft. Reason: ";

        if (transaction == null)
        {
            OASISErrorHandling.HandleError(ref result, "NFT transfer request is required.");
            return result;
        }

        // Own the admitted intent before the signing gate or native ownership reads yield.
        // Copy only the scalar fields consumed here; never serialize signing material.
        transaction = new SendWeb3NFTRequest
        {
            Amount = transaction.Amount,
            TokenId = transaction.TokenId,
            TokenAddress = transaction.TokenAddress,
            FromNFTTokenAddress = transaction.FromNFTTokenAddress,
            OwnerPrivateKey = transaction.OwnerPrivateKey,
            FromWalletAddress = transaction.FromWalletAddress,
            ToWalletAddress = transaction.ToWalletAddress,
            MemoText = transaction.MemoText
        };

        if (transaction.Amount != 1)
        {
            OASISErrorHandling.HandleError(
                ref result, "ERC-721 transfer amount must equal one.");
            return result;
        }

        if (!Web3NftTokenId.TryParse(transaction.TokenId, out var tokenId))
        {
            OASISErrorHandling.HandleError(ref result, "NFT token ID must be a decimal uint256 value.");
            return result;
        }

        // The owner's key signs the transfer; the configured key never signs on another wallet's behalf.
        if (string.IsNullOrWhiteSpace(transaction.OwnerPrivateKey))
        {
            OASISErrorHandling.HandleError(ref result, "The NFT owner's private key is required to sign the transfer. Nothing was submitted.");
            result.ErrorCode = Web3CoreOASISBaseProviderHelper.OwnerKeyRequiredErrorCode;
            return result;
        }

        if (_web3CoreOASIS is null)
        {
            OASISErrorHandling.HandleError(
                ref result, Web3CoreOASISBaseProviderHelper.ProviderNotActivatedError);
            return result;
        }

        await _nftSigningGate.WaitAsync();
        try
        {
            var signer = _web3CoreOASIS;
            var target = string.IsNullOrWhiteSpace(transaction.TokenAddress)
                ? transaction.FromNFTTokenAddress : transaction.TokenAddress;
            if (!string.IsNullOrWhiteSpace(transaction.TokenAddress) && !string.IsNullOrWhiteSpace(transaction.FromNFTTokenAddress)
                && !string.Equals(transaction.TokenAddress, transaction.FromNFTTokenAddress, StringComparison.OrdinalIgnoreCase))
                throw new ArgumentException("NFT token-contract addresses conflict.");
            if (string.IsNullOrWhiteSpace(target)) target = _contractAddress;
            if (!AddressUtil.Current.IsValidEthereumAddressHexFormat(target))
                throw new ArgumentException("NFT token-contract address is invalid.");
            var externalContract = !string.Equals(target, _contractAddress, StringComparison.OrdinalIgnoreCase);
            var signingKey = transaction.OwnerPrivateKey;
            var ownerAccount = new Account(signingKey, _expectedChainId);
            if (!string.Equals(ownerAccount.Address, signer.SigningAddress, StringComparison.OrdinalIgnoreCase))
            {
                if (signer.HasNativePreparation)
                    throw new InvalidOperationException("NFT signer differs from the admitted native preparation owner.");
                signer = signer.ForNftTransaction(signingKey, _contractAddress,
                    Web3CoreOASISBaseProviderHelper.Abi);
            }
            if (!string.Equals(signer.SigningAddress, transaction.FromWalletAddress, StringComparison.OrdinalIgnoreCase))
            {
                OASISErrorHandling.HandleError(ref result, "NFT transfer sender does not match the signing account.");
                return result;
            }
            Function externalOwnerOf = null;
            if (externalContract)
            {
                // Explicit standard ERC-721 target, not an ABI-guessing fallback.
                if (_web3CoreOASIS.HasNativePreparation)
                    throw new InvalidOperationException("NFT transaction target differs from the admitted native preparation owner.");
                const string transferAbi = "[{\"type\":\"function\",\"name\":\"transferFrom\",\"inputs\":[{\"name\":\"from\",\"type\":\"address\"},{\"name\":\"to\",\"type\":\"address\"},{\"name\":\"tokenId\",\"type\":\"uint256\"}],\"outputs\":[],\"stateMutability\":\"nonpayable\"}]";
                var ownerOf = _web3Client.Eth.GetContract("[{\"type\":\"function\",\"name\":\"ownerOf\",\"inputs\":[{\"name\":\"tokenId\",\"type\":\"uint256\"}],\"outputs\":[{\"name\":\"owner\",\"type\":\"address\"}],\"stateMutability\":\"view\"}]", target).GetFunction("ownerOf");
                externalOwnerOf = ownerOf;
                var owner = await ownerOf.CallAsync<string>(tokenId);
                if (!string.Equals(owner, transaction.FromWalletAddress, StringComparison.OrdinalIgnoreCase))
                    throw new InvalidOperationException("NFT token is not owned by the supplied sender.");
                signer = _web3CoreOASIS.ForNftTransaction(signingKey, target, transferAbi);
            }
            TransactionReceipt transactionReceipt = externalContract
                ? await signer.TransferErc721Async(transaction.FromWalletAddress, transaction.ToWalletAddress, tokenId)
                : await signer.SendNFTAsync(
                transaction.FromWalletAddress,
                transaction.ToWalletAddress,
                tokenId,
                //transaction.FromProvider.Value.ToString(),
                //transaction.ToProvider.Value.ToString(),
                "None", //Obsolete.
                "None",
                new BigInteger(transaction.Amount),
                transaction.MemoText ?? string.Empty
            );
            try { NextGenSoftware.OASIS.Providers.Shared.Evm.EvmErc721TransferReceipt.Verify(transactionReceipt, target,
                transaction.FromWalletAddress, transaction.ToWalletAddress, tokenId); }
            catch (Exception cause) { throw new Web3MutationReconciliationException(transactionReceipt?.TransactionHash, transactionReceipt, cause); }
            if (externalOwnerOf != null)
            {
                try
                {
                    if (transactionReceipt.BlockNumber == null)
                        throw new InvalidDataException("NFT receipt has no block for ownership verification.");
                    var owner = await externalOwnerOf.CallAsync<string>(new BlockParameter(transactionReceipt.BlockNumber), tokenId);
                    if (!string.Equals(owner, transaction.ToWalletAddress, StringComparison.OrdinalIgnoreCase))
                        throw new InvalidDataException("NFT transfer receipt did not establish recipient ownership.");
                }
                catch (Exception cause)
                {
                    throw new Web3MutationReconciliationException(transactionReceipt.TransactionHash, transactionReceipt, cause);
                }
            }
            string transactionHash = transactionReceipt.TransactionHash;

            IWeb3NFTTransactionResponse response = new Web3NFTTransactionResponse
            {
                Web3NFT = new Web3NFT()
                {
                    MemoText = transaction.MemoText,
                    NFTTokenAddress = target,
                    TokenId = tokenId.ToString(System.Globalization.CultureInfo.InvariantCulture),
                    SendNFTTransactionHash = transactionHash
                },
                TransactionResult = transactionHash
            };

            result.Result = response;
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
        finally { _nftSigningGate.Release(); }

        return result;
    }

    public OASISResult<IWeb3NFTTransactionResponse> MintNFT(IMintWeb3NFTRequest transation)
        => MintNFTAsync(transation).Result;

    public async Task<OASISResult<IWeb3NFTTransactionResponse>> MintNFTAsync(IMintWeb3NFTRequest transaction)
    {
        OASISResult<IWeb3NFTTransactionResponse> result = new();
        string errorMessage = "Error in MintNFTAsync method in Web3CoreOASIS while minting nft. Reason: ";

        if (_web3CoreOASIS is null)
        {
            OASISErrorHandling.HandleError(
                ref result, Web3CoreOASISBaseProviderHelper.ProviderNotActivatedError);
            return result;
        }

        try
        {
            ArgumentNullException.ThrowIfNull(transaction);
            var requestedRecipient = transaction.SendToAddressAfterMinting;
            var standard = transaction.NFTStandardType ?? NFTStandardType.ERC721;
            if (standard != NFTStandardType.ERC721 && standard != NFTStandardType.ERC1155)
                throw new ArgumentException("EVM mint requires the ERC-721 or ERC-1155 standard.");
            if (standard == NFTStandardType.ERC1155 && string.IsNullOrWhiteSpace(transaction.CollectionPublicKey))
                throw new ArgumentException("ERC-1155 mint requires an explicit compatible collection contract.");
            var recipient = requestedRecipient ?? _web3CoreOASIS.SigningAddress;
            var collection = transaction.CollectionPublicKey ?? _contractAddress;
            if (!AddressUtil.Current.IsValidEthereumAddressHexFormat(collection)
                || string.Equals(collection,"0x"+new string('0',40),StringComparison.OrdinalIgnoreCase)
                || !AddressUtil.Current.IsValidEthereumAddressHexFormat(recipient)
                || string.Equals(recipient,"0x"+new string('0',40),StringComparison.OrdinalIgnoreCase))
                throw new ArgumentException("NFT mint requires a nonzero recipient and collection implementing the OASIS mint extension.");
            var metadataJson = NextGenSoftware.OASIS.Providers.Shared.Evm.EvmNftMintMetadata.Serialize(transaction);
            var memo = transaction.MemoText;
            if (standard == NFTStandardType.ERC1155 && !await _web3CoreOASIS.SupportsErc1155Async(collection))
                throw new ArgumentException("The explicit NFT collection does not support ERC-1155.");
            TransactionReceipt transactionReceipt = await _web3CoreOASIS.MintAsync(recipient, metadataJson, collection);
            BigInteger mintedId;
            try { mintedId = standard == NFTStandardType.ERC1155
                ? NextGenSoftware.OASIS.Providers.Shared.Evm.EvmErc1155MintReceipt.Verify(transactionReceipt, collection, recipient)
                : NextGenSoftware.OASIS.Providers.Shared.Evm.EvmErc721MintReceipt.Verify(transactionReceipt, collection, recipient); }
            catch (Exception cause) { throw new Web3MutationReconciliationException(transactionReceipt?.TransactionHash, transactionReceipt, cause); }
            string transactionHash = transactionReceipt.TransactionHash;

            IWeb3NFTTransactionResponse response = new Web3NFTTransactionResponse
            {
                Web3NFT = new Web3NFT()
                {
                    MemoText = memo,
                    TokenId = mintedId.ToString(System.Globalization.CultureInfo.InvariantCulture),
                    NFTTokenAddress = collection,
                    MintTransactionHash = transactionHash,
                    NFTMintedUsingWalletAddress = _web3CoreOASIS.SigningAddress,
                    OASISMintWalletAddress = _web3CoreOASIS.SigningAddress
                },
                TransactionResult = transactionHash,
                // The native mint receipt proves delivery; avoid a redundant manager transfer.
                SendNFTTransactionResult = string.IsNullOrWhiteSpace(requestedRecipient) ? null : transactionHash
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
            if (ex is ArgumentException) result.ErrorCode = "HYPERDRIVE_PAYLOAD_INVALID";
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
        string errorMessage = "Error in LoadOnChainNFTDataAsync method in Web3CoreOASIS. Reason: ";

        try
        {
            if (!IsProviderActivated || _web3Client == null)
            {
                OASISErrorHandling.HandleError(ref result, "Web3Core provider is not activated");
                return result;
            }

            if (string.IsNullOrWhiteSpace(nftTokenAddress))
            {
                OASISErrorHandling.HandleError(ref result, "NFT token address is required");
                return result;
            }

            // ERC721 ABI for name, symbol, tokenURI
            var erc721Abi = "[{\"constant\":true,\"inputs\":[],\"name\":\"name\",\"outputs\":[{\"name\":\"\",\"type\":\"string\"}],\"type\":\"function\"},{\"constant\":true,\"inputs\":[],\"name\":\"symbol\",\"outputs\":[{\"name\":\"\",\"type\":\"string\"}],\"type\":\"function\"},{\"constant\":true,\"inputs\":[{\"name\":\"_tokenId\",\"type\":\"uint256\"}],\"name\":\"tokenURI\",\"outputs\":[{\"name\":\"\",\"type\":\"string\"}],\"type\":\"function\"},{\"constant\":true,\"inputs\":[{\"name\":\"_tokenId\",\"type\":\"uint256\"}],\"name\":\"ownerOf\",\"outputs\":[{\"name\":\"\",\"type\":\"address\"}],\"type\":\"function\"}]";
            var nftContract = _web3Client.Eth.GetContract(erc721Abi, nftTokenAddress);
            
            var nameFunction = nftContract.GetFunction("name");
            var symbolFunction = nftContract.GetFunction("symbol");
            
            var name = await nameFunction.CallAsync<string>();
            var symbol = await symbolFunction.CallAsync<string>();

            var nft = new Web3NFT
            {
                NFTTokenAddress = nftTokenAddress,
                Title = name,
                Symbol = symbol
            };

            result.Result = nft;
            result.IsError = false;
            result.IsLoaded = true;
            result.Message = "NFT data loaded successfully.";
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

    public async Task<OASISResult<IWeb3NFTTransactionResponse>> BurnNFTAsync(IBurnWeb3NFTRequest request)
    {
        var result = new OASISResult<IWeb3NFTTransactionResponse>();
        if (request != null)
        {
            // Validation, owner lookup, signing and receipt proof must share one intent.
            request = new BurnWeb3NFTRequest
            {
                TokenId = request.TokenId,
                NFTTokenAddress = request.NFTTokenAddress,
                OwnerPrivateKey = request.OwnerPrivateKey,
                OwnerPublicKey = request.OwnerPublicKey,
                OwnerSeedPhrase = request.OwnerSeedPhrase
            };
        }
        if (request == null || !Web3NftTokenId.TryParse(request.TokenId, out var tokenId)
            || !AddressUtil.Current.IsValidEthereumAddressHexFormat(request.NFTTokenAddress)
            || string.Equals(request.NFTTokenAddress, "0x0000000000000000000000000000000000000000", StringComparison.OrdinalIgnoreCase)
            || string.IsNullOrWhiteSpace(request.OwnerPrivateKey))
        {
            result.IsError = true; result.ErrorCode = "HYPERDRIVE_PAYLOAD_INVALID";
            result.Message = "Burn requires explicit decimal uint256 token ID, nonzero contract and owner private key.";
            return result;
        }
        if (!IsProviderActivated || _web3Client == null || _web3CoreOASIS == null)
        {
            result.IsError = true; result.Message = "Web3Core provider is not activated."; return result;
        }
        await _nftSigningGate.WaitAsync();
        try
        {
            var account = new Account(request.OwnerPrivateKey, _expectedChainId);
            var ownerOf = _web3Client.Eth.GetContract(Web3Erc721Burn.Abi, request.NFTTokenAddress).GetFunction("ownerOf");
            var owner = await ownerOf.CallAsync<string>(tokenId);
            if (!string.Equals(owner, account.Address, StringComparison.OrdinalIgnoreCase))
                throw new InvalidOperationException("NFT burn signer is not the token owner.");
            var signer = _web3CoreOASIS;
            if (!string.Equals(account.Address, signer.SigningAddress, StringComparison.OrdinalIgnoreCase)
                || !string.Equals(request.NFTTokenAddress, _contractAddress, StringComparison.OrdinalIgnoreCase))
                signer = signer.ForNftTransaction(request.OwnerPrivateKey, request.NFTTokenAddress, Web3Erc721Burn.Abi);
            // Existing SDK owns nonce/signing, signed preparation and single submission.
            // ForNftTransaction refuses an admitted owner/target change instead of bypassing it.
            var receipt = await signer.BurnErc721Async(tokenId);
            try { Web3Erc721Burn.VerifyReceipt(receipt, request.NFTTokenAddress, account.Address, tokenId); }
            catch (Exception cause) { throw new Web3MutationReconciliationException(receipt?.TransactionHash, receipt, cause); }
            result.Result = new Web3NFTTransactionResponse {
                TransactionResult = receipt.TransactionHash,
                Web3NFT = new Web3NFT { NFTTokenAddress = request.NFTTokenAddress,
                    TokenId = tokenId.ToString(System.Globalization.CultureInfo.InvariantCulture) } };
            result.IsSaved = true; result.IsDeleted = true;
        }
        catch (Exception cause)
        {
            result.IsError = true; result.Exception = cause; result.Message = cause.Message;
        }
        finally { _nftSigningGate.Release(); }
        return result;
    }

    public OASISResult<ITransactionResponse> SendToken(ISendWeb3TokenRequest request)
    {
        return SendTokenAsync(request).GetAwaiter().GetResult();
    }

    public Task<OASISResult<ITransactionResponse>> SendTokenAsync(ISendWeb3TokenRequest request)
        =>SendExplicitTokenAsync(request);

    public OASISResult<ITransactionResponse> MintToken(IMintWeb3TokenRequest request)
    {
        return MintTokenAsync(request).GetAwaiter().GetResult();
    }

    public Task<OASISResult<ITransactionResponse>> MintTokenAsync(IMintWeb3TokenRequest request)
        =>MintExplicitErc20Async(request);

    public OASISResult<ITransactionResponse> BurnToken(IBurnWeb3TokenRequest request)
    {
        return BurnTokenAsync(request).GetAwaiter().GetResult();
    }

    public Task<OASISResult<ITransactionResponse>> BurnTokenAsync(IBurnWeb3TokenRequest request)
        =>BurnExplicitErc20Async(request);

    public OASISResult<ITransactionResponse> LockToken(ILockWeb3TokenRequest request)
        =>LockTokenAsync(request).GetAwaiter().GetResult();

    public Task<OASISResult<ITransactionResponse>> LockTokenAsync(ILockWeb3TokenRequest request)
        =>ExecuteTokenEscrowAsync(request?.LockId??Guid.Empty,request?.TokenAddress,request?.EscrowContractAddress,
            request?.LockedByAvatarId??Guid.Empty,request?.FromWalletPrivateKey,request?.FromWalletAddress,request?.Amount??0,false,null);

    public OASISResult<ITransactionResponse> UnlockToken(IUnlockWeb3TokenRequest request)
        =>UnlockTokenAsync(request).GetAwaiter().GetResult();

    // The release is signed with the releasing avatar's own keys, which WalletManager resolves for the authenticated
    // caller and passes in the request; the provider never looks keys up from UnlockedByAvatarId.
    public Task<OASISResult<ITransactionResponse>> UnlockTokenAsync(IUnlockWeb3TokenRequest request)
        =>ExecuteTokenEscrowAsync(request?.LockId??Guid.Empty,request?.TokenAddress,request?.EscrowContractAddress,
            request?.UnlockedByAvatarId??Guid.Empty,null,null,0,true,request?.SigningPrivateKeys);

    public OASISResult<double> GetBalance(IGetWeb3WalletBalanceRequest request)
    {
        return GetBalanceAsync(request).GetAwaiter().GetResult();
    }

    public Task<OASISResult<double>> GetBalanceAsync(IGetWeb3WalletBalanceRequest request)
        => NextGenSoftware.OASIS.Providers.Shared.Evm.EvmWalletBalance.ReadAsync(request,
            () => Task.FromResult(new OASISResult<Web3> { Result = _walletBalanceClient.Value }), _expectedChainId);

    public OASISResult<IList<IWalletTransaction>> GetTransactions(IGetWeb3TransactionsRequest request)
    {
        return GetTransactionsAsync(request).GetAwaiter().GetResult();
    }

    public Task<OASISResult<IList<IWalletTransaction>>> GetTransactionsAsync(IGetWeb3TransactionsRequest request)
        =>NextGenSoftware.OASIS.Providers.Shared.Evm.EvmWalletHistory.ReadAsync(request,async ()=>
        {
            if (!IsProviderActivated || _web3Client == null)
            {
                var activation=await ActivateProviderAsync();
                if(activation.IsError) return new OASISResult<Web3>{IsError=true,Message=activation.Message,Exception=activation.Exception,ErrorCode=activation.ErrorCode};
            }
            return new OASISResult<Web3>{Result=_web3Client};
        });

    public OASISResult<IKeyPairAndWallet> GenerateKeyPair()
    {
        return GenerateKeyPairAsync().Result;
    }

    public async Task<OASISResult<IKeyPairAndWallet>> GenerateKeyPairAsync()
    {
        var result = new OASISResult<IKeyPairAndWallet>();
        string errorMessage = "Error in GenerateKeyPairAsync method in Web3CoreOASIS. Reason: ";

        try
        {
            if (!IsProviderActivated)
            {
                OASISErrorHandling.HandleError(ref result, "Web3Core provider is not activated");
                return result;
            }

            var ecKey = Nethereum.Signer.EthECKey.GenerateKey();
            var privateKey = ecKey.GetPrivateKeyAsBytes().ToHex();
            var publicKey = ecKey.GetPublicAddress();

            result.Result = new KeyPairAndWallet
            {
                PrivateKey = privateKey,
                PublicKey = publicKey,
                WalletAddressLegacy = publicKey // GetPublicAddress() already returns the Ethereum checksummed address
            };
            result.IsError = false;
            result.Message = "Key pair generated successfully.";
        }
        catch (Exception ex)
        {
            OASISErrorHandling.HandleError(ref result, string.Concat(errorMessage, ex.Message), ex);
        }
        return result;
    }

    // NFT-specific lock/unlock methods
    public OASISResult<IWeb3NFTTransactionResponse> LockNFT(ILockWeb3NFTRequest request)
    {
        return LockNFTAsync(request).Result;
    }
}
