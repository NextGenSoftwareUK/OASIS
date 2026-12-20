using System;
using System.Collections.Generic;
using System.Numerics;
using System.Threading;
using System.Threading.Tasks;
using Nethereum.JsonRpc.Client;
using Newtonsoft.Json;
using NextGenSoftware.OASIS.API.Core;
using NextGenSoftware.OASIS.API.Core.Enums;
using NextGenSoftware.OASIS.API.Core.Helpers;
using NextGenSoftware.OASIS.API.Core.Interfaces;
using NextGenSoftware.OASIS.API.Core.Interfaces.Avatar;
using System.Text.Json;
using System.Linq;
using NextGenSoftware.OASIS.API.Core.Interfaces.Search;
using NextGenSoftware.OASIS.API.Core.Objects.Search;
using System.Net.Http;
using NextGenSoftware.OASIS.API.Core.Interfaces.STAR;
using NextGenSoftware.OASIS.API.Core.Utilities;
using Nethereum.Web3;
using Nethereum.Web3.Accounts;
using NextGenSoftware.OASIS.API.Core.Holons;
using NextGenSoftware.OASIS.API.Core.Managers;
using NextGenSoftware.OASIS.API.Core.Managers.Bridge.DTOs;
using NextGenSoftware.OASIS.API.Core.Managers.Bridge.Enums;
using NextGenSoftware.OASIS.Common;
using NextGenSoftware.Utilities;
using NextGenSoftware.Utilities.ExtentionMethods;
using NextGenSoftware.OASIS.API.Core.Interfaces.Wallet.Responses;
using NextGenSoftware.OASIS.API.Core.Interfaces.Wallet.Requests;
using NextGenSoftware.OASIS.API.Core.Objects;
using Nethereum.Hex.HexTypes;
using Nethereum.Hex.HexConvertors.Extensions;
using NextGenSoftware.OASIS.API.Core.Objects.Wallet.Requests;
using NextGenSoftware.OASIS.API.Core.Interfaces.NFT;
using NextGenSoftware.OASIS.API.Core.Interfaces.NFT.Requests;
using NextGenSoftware.OASIS.API.Core.Interfaces.NFT.Responses;
using NextGenSoftware.OASIS.API.Core.Objects.NFT;
using NextGenSoftware.OASIS.API.Core.Objects.NFT.Requests;
using NextGenSoftware.OASIS.API.Core.Objects.Wallets.Response;
using Nethereum.Contracts;
using Nethereum.ABI.FunctionEncoding.Attributes;
using System.IO;
using System.Reflection;
using System.Text;
using Nethereum.RPC.Accounts;
// using Nethereum.StandardTokenEIP20; // Commented out - type doesn't exist

namespace NextGenSoftware.OASIS.API.Providers.EthereumOASIS
{
    public partial class EthereumOASIS
    {
        public async Task<OASISResult<BridgeTransactionResponse>> WithdrawAsync(decimal amount, string senderAccountAddress, string senderPrivateKey)
        {
            var result = new OASISResult<BridgeTransactionResponse>();
            try
            {
                if (!IsProviderActivated)
                {
                    var activateResult = ActivateProvider();
                    if (activateResult.IsError)
                    {
                        OASISErrorHandling.HandleError(ref result, $"Failed to activate Ethereum provider: {activateResult.Message}");
                        return result;
                    }
                }
                if (Web3Client == null)
                {
                    OASISErrorHandling.HandleError(ref result, "Ethereum Web3Client is not initialized");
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

                var account = new Account(senderPrivateKey, ChainId);
                var web3 = CreateWeb3WithAccount(account, HostURI);

                // For bridge withdrawals, send to OASIS bridge pool address
                var bridgePoolAddress = _oasisAccount?.Address ?? ContractAddress;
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
                if (!IsProviderActivated)
                {
                    var activateResult = ActivateProvider();
                    if (activateResult.IsError)
                    {
                        OASISErrorHandling.HandleError(ref result, $"Failed to activate Ethereum provider: {activateResult.Message}");
                        return result;
                    }
                }
                if (Web3Client == null)
                {
                    OASISErrorHandling.HandleError(ref result, "Ethereum Web3Client is not initialized");
                    return result;
                }
                if (_oasisAccount == null)
                {
                    OASISErrorHandling.HandleError(ref result, "Ethereum OASIS account is not initialized");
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

                // For bridge deposits, send from OASIS bridge pool to receiver
                var transactionReceipt = await Web3Client.Eth.GetEtherTransferService()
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

public Task<OASISResult<BridgeTransactionStatus>> GetTransactionStatusAsync(string transactionHash, CancellationToken token = default)
        => NextGenSoftware.OASIS.Providers.Shared.Evm.EvmTransactionStatus.ReadAsync(transactionHash,async ()=>{
            if(!IsProviderActivated){
                var activation=await ActivateProviderAsync();
                if(activation.IsError)return new OASISResult<Nethereum.Web3.Web3>{IsError=true,Message=activation.Message,Exception=activation.Exception,ErrorCode=activation.ErrorCode};
            }
            return new OASISResult<Nethereum.Web3.Web3>{Result=Web3Client};
        },token);



        public OASISResult<IWeb3NFTTransactionResponse> SendNFT(ISendWeb3NFTRequest transaction)
        {
            return SendNFTAsync(transaction).Result;
        }

        private readonly SemaphoreSlim _nftSendGate = new(1, 1);

        public async Task<OASISResult<IWeb3NFTTransactionResponse>> SendNFTAsync(ISendWeb3NFTRequest transaction)
        {
            var result = new OASISResult<IWeb3NFTTransactionResponse>();
            var dispatched = false;
            Nethereum.RPC.Eth.DTOs.TransactionReceipt receipt = null;
            try
            {
                // Freeze consumed intent before activation, the signing gate and owner reads yield.
                // Signing material stays in memory; never serialize this request.
                if (transaction != null)
                    transaction = new SendWeb3NFTRequest
                    {
                        Amount = transaction.Amount, TokenId = transaction.TokenId,
                        TokenAddress = transaction.TokenAddress, FromNFTTokenAddress = transaction.FromNFTTokenAddress,
                        FromWalletAddress = transaction.FromWalletAddress, ToWalletAddress = transaction.ToWalletAddress,
                        OwnerPrivateKey = transaction.OwnerPrivateKey, MemoText = transaction.MemoText
                    };
                if (transaction == null || transaction.Amount != 1)
                    throw new ArgumentException("ERC-721 transfer requires a request with amount exactly one.");
                if (!BigInteger.TryParse(transaction.TokenId, System.Globalization.NumberStyles.None,
                    System.Globalization.CultureInfo.InvariantCulture, out var tokenId)
                    || tokenId < 0 || tokenId >= (BigInteger.One << 256))
                    throw new ArgumentException("NFT token ID must be a decimal uint256 value.");
                var addresses = new[] { transaction.TokenAddress, transaction.FromWalletAddress, transaction.ToWalletAddress };
                if (addresses.Any(address => !Nethereum.Util.AddressUtil.Current.IsValidEthereumAddressHexFormat(address)
                    || string.Equals(address, "0x0000000000000000000000000000000000000000", StringComparison.OrdinalIgnoreCase)))
                    throw new ArgumentException("Nonzero NFT contract, sender and recipient addresses are required.");
                if (!string.IsNullOrWhiteSpace(transaction.FromNFTTokenAddress)
                    && !string.Equals(transaction.FromNFTTokenAddress, transaction.TokenAddress, StringComparison.OrdinalIgnoreCase))
                    throw new ArgumentException("NFT token-contract addresses conflict.");
                // This interface supplies owner credentials, not an avatar identity.
                // Never query Guid.Empty or silently use the platform's funded account.
                if (string.IsNullOrWhiteSpace(transaction.OwnerPrivateKey))
                    throw new ArgumentException("NFT owner private key is required.");
                var account = new Account(transaction.OwnerPrivateKey, ChainId);
                if (!string.Equals(account.Address, transaction.FromWalletAddress, StringComparison.OrdinalIgnoreCase))
                    throw new ArgumentException("NFT sender does not match the signing account.");
                if (!IsProviderActivated)
                {
                    var activated = await ActivateProviderAsync();
                    if (activated.IsError) throw new InvalidOperationException(activated.Message, activated.Exception);
                }
                if (Web3Client == null) throw new InvalidOperationException("Ethereum provider is not initialized.");

                await _nftSendGate.WaitAsync();
                try
                {
                    const string abi = "[{\"type\":\"function\",\"name\":\"ownerOf\",\"inputs\":[{\"name\":\"id\",\"type\":\"uint256\"}],\"outputs\":[{\"name\":\"owner\",\"type\":\"address\"}],\"stateMutability\":\"view\"},{\"type\":\"function\",\"name\":\"transferFrom\",\"inputs\":[{\"name\":\"from\",\"type\":\"address\"},{\"name\":\"to\",\"type\":\"address\"},{\"name\":\"id\",\"type\":\"uint256\"}],\"outputs\":[],\"stateMutability\":\"nonpayable\"}]";
                    var web3 = CreateWeb3WithAccount(account, HostURI);
                    var contract = web3.Eth.GetContract(abi, transaction.TokenAddress);
                    var ownerOf = contract.GetFunction("ownerOf");
                    var owner = await ownerOf.CallAsync<string>(tokenId);
                    if (!string.Equals(owner, account.Address, StringComparison.OrdinalIgnoreCase))
                        throw new InvalidOperationException("NFT is not owned by the signing account.");
                    dispatched = true;
                    receipt = await SubmitNftAsync(web3, contract.GetFunction("transferFrom"),
                        account.Address, new HexBigInteger(600000),
                        account.Address, transaction.ToWalletAddress, tokenId);
                    if (!StorageReceiptSucceeded(receipt))
                    {
                        result.IsError = true;
                        result.ErrorCode = "ETHEREUM_NFT_REVERTED";
                        result.Result = new Web3NFTTransactionResponse { TransactionResult = receipt.TransactionHash };
                        result.Message = "ERC-721 transaction reverted.";
                        return result;
                    }
                    NextGenSoftware.OASIS.Providers.Shared.Evm.EvmErc721TransferReceipt.Verify(receipt,
                        transaction.TokenAddress, transaction.FromWalletAddress, transaction.ToWalletAddress, tokenId);
                    owner = await ownerOf.CallAsync<string>(new Nethereum.RPC.Eth.DTOs.BlockParameter(receipt.BlockNumber), tokenId);
                    if (!string.Equals(owner, transaction.ToWalletAddress, StringComparison.OrdinalIgnoreCase))
                        throw new InvalidDataException("NFT receipt did not establish recipient ownership.");
                    result.Result = new Web3NFTTransactionResponse
                    {
                        TransactionResult = receipt.TransactionHash,
                        Web3NFT = new Web3NFT { NFTTokenAddress = transaction.TokenAddress,
                            TokenId = tokenId.ToString(System.Globalization.CultureInfo.InvariantCulture),
                            SendNFTTransactionHash = receipt.TransactionHash, MemoText = transaction.MemoText }
                    };
                    result.IsSaved = true;
                }
                finally { _nftSendGate.Release(); }
            }
            catch (Exception cause)
            {
                result.IsError = true;
                result.Exception = cause is INativeMutationReconciliationRequired ? cause
                    : dispatched ? new EthereumNftMutationReconciliationException(receipt?.TransactionHash, cause) : cause;
                if (!dispatched && cause is ArgumentException) result.ErrorCode = "HYPERDRIVE_PAYLOAD_INVALID";
                result.Message = result.Exception.Message;
            }
            return result;
        }

        public OASISResult<IWeb3NFTTransactionResponse> MintNFT(IMintWeb3NFTRequest transaction)
        {
            return MintNFTAsync(transaction).Result;
        }

        public async Task<OASISResult<IWeb3NFTTransactionResponse>> MintNFTAsync(IMintWeb3NFTRequest transaction)
        {
            var result = new OASISResult<IWeb3NFTTransactionResponse>(new Web3NFTTransactionResponse());
            string errorMessage = "Error in MintNFTAsync method in EthereumOASIS. Reason: ";
            var dispatched = false;
            string submittedHash = null;

            try
            {
                if (transaction == null || transaction.MintedByAvatarId == Guid.Empty)
                    throw new ArgumentException("Mint requires a request and an authorized minter avatar.");
                var minter = transaction.MintedByAvatarId;
                var requestedRecipient = transaction.SendToAddressAfterMinting;
                var requestedCollection = transaction.CollectionPublicKey;
                var standard = transaction.NFTStandardType ?? NFTStandardType.ERC721;
                if (standard != NFTStandardType.ERC721 && standard != NFTStandardType.ERC1155)
                    throw new ArgumentException("Ethereum mint requires the ERC-721 or ERC-1155 standard.");
                if (standard == NFTStandardType.ERC1155 && string.IsNullOrWhiteSpace(requestedCollection))
                    throw new ArgumentException("ERC-1155 mint requires an explicit compatible collection contract.");
                var memo = transaction.MemoText;
                // NFTManager prepares public NFT metadata. Never serialize the
                // administrative mint request (avatar/email/routing/signing controls).
                // An omitted on-chain flag does not authorize publishing its JSON.
                var metadataJson = NextGenSoftware.OASIS.Providers.Shared.Evm.EvmNftMintMetadata.Serialize(transaction);
                if (requestedCollection != null
                    && (!Nethereum.Util.AddressUtil.Current.IsValidEthereumAddressHexFormat(requestedCollection)
                        || string.Equals(requestedCollection, "0x" + new string('0', 40), StringComparison.OrdinalIgnoreCase)))
                    throw new ArgumentException("An explicitly supplied NFT collection must be a nonzero contract address.");
                // Reuse the existing KeyManager/default-wallet policy, not the first key in storage.
                var keysResult = ResolveTokenSigningKeys(minter);
                if (keysResult.IsError)
                {
                    OASISErrorHandling.HandleError(ref result, keysResult.Message, keysResult.Exception);
                    result.ErrorCode = keysResult.ErrorCode;
                    return result;
                }
                var selected = await NextGenSoftware.OASIS.Providers.Shared.Evm.EvmMintAccountSelection.SelectAsync(
                    keysResult.Result, ChainId, () => ResolveDefaultTokenMintWalletAsync(minter));
                if (selected.IsError)
                {
                    OASISErrorHandling.HandleError(ref result, selected.Message, selected.Exception);
                    result.ErrorCode = selected.ErrorCode;
                    return result;
                }
                var senderAccount = selected.Result;
                if (!IsProviderActivated)
                {
                    var activateResult = await ActivateProviderAsync();
                    if (activateResult.IsError)
                    {
                        OASISErrorHandling.HandleError(ref result, $"Failed to activate Ethereum provider: {activateResult.Message}", activateResult.Exception);
                        result.ErrorCode = activateResult.ErrorCode;
                        return result;
                    }
                }
                if (Web3Client == null)
                {
                    OASISErrorHandling.HandleError(ref result, "Ethereum Web3Client is not initialized");
                    return result;
                }

                var web3 = CreateWeb3WithAccount(senderAccount, HostURI);

                // Explicit collection override or the existing configured contract; never guess another ABI.
                var nftContractAddress = requestedCollection ?? _contractAddress ?? ContractAddress;
                if (!Nethereum.Util.AddressUtil.Current.IsValidEthereumAddressHexFormat(nftContractAddress)
                    || string.Equals(nftContractAddress, "0x" + new string('0', 40), StringComparison.OrdinalIgnoreCase))
                    throw new ArgumentException("NFT mint requires a configured nonzero contract address.");
                
                if (standard == NFTStandardType.ERC1155)
                {
                    const string interfaceAbi = "[{\"inputs\":[{\"name\":\"interfaceId\",\"type\":\"bytes4\"}],\"name\":\"supportsInterface\",\"outputs\":[{\"type\":\"bool\"}],\"stateMutability\":\"view\",\"type\":\"function\"}]";
                    var supports = web3.Eth.GetContract(interfaceAbi, nftContractAddress).GetFunction("supportsInterface");
                    if (!await supports.CallAsync<bool>(new byte[] { 0xd9, 0xb6, 0x7a, 0x26 }))
                        throw new ArgumentException("The explicit NFT collection does not support ERC-1155.");
                }

                // Explicit maintained Web3CoreOASIS.sol extension, not a generic
                // ERC-721 mint ABI. The contract owns allocation and metadata storage.
                var erc721Abi = @"[{""inputs"":[{""name"":""to"",""type"":""address""},{""name"":""metadataJson"",""type"":""string""}],""name"":""mint"",""outputs"":[],""stateMutability"":""nonpayable"",""type"":""function""}]";
                var erc721Contract = web3.Eth.GetContract(erc721Abi, nftContractAddress);
                var mintFunction = erc721Contract.GetFunction("mint");

                var mintToAddress = requestedRecipient ?? senderAccount.Address;
                // Validate the actual configured mint extension/authorization before nonce or signing.
                // ERC-721 itself does not standardize a mint function.
                var mintGas = await mintFunction.EstimateGasAsync(senderAccount.Address, null, null, mintToAddress, metadataJson);

                dispatched = true;
                var receipt = await SubmitNftAsync(web3, mintFunction,
                    senderAccount.Address,
                    mintGas,
                    mintToAddress,
                    metadataJson);
                submittedHash = receipt.TransactionHash;

                if (receipt.HasErrors() == true)
                {
                    result.Result.TransactionResult = submittedHash;
                    result.ErrorCode = "ETHEREUM_NFT_REVERTED";
                    OASISErrorHandling.HandleError(ref result, string.Concat(errorMessage, "ERC-721 mint failed."));
                    return result;
                }

                var tokenId = standard == NFTStandardType.ERC1155
                    ? NextGenSoftware.OASIS.Providers.Shared.Evm.EvmErc1155MintReceipt.Verify(receipt, nftContractAddress, mintToAddress)
                    : NextGenSoftware.OASIS.Providers.Shared.Evm.EvmErc721MintReceipt.Verify(receipt, nftContractAddress, mintToAddress);
                result.Result.TransactionResult = receipt.TransactionHash;
                // The verified mint event already delivered the NFT to the requested recipient.
                if (!string.IsNullOrWhiteSpace(requestedRecipient))
                    result.Result.SendNFTTransactionResult = receipt.TransactionHash;
                result.Result.Web3NFT = new Web3NFT
                {
                    MemoText = memo,
                    TokenId = tokenId.ToString(System.Globalization.CultureInfo.InvariantCulture),
                    NFTTokenAddress = nftContractAddress,
                    MintTransactionHash = receipt.TransactionHash,
                    NFTMintedUsingWalletAddress = senderAccount.Address,
                    OASISMintWalletAddress = _oasisAccount?.Address ?? senderAccount.Address
                };
                TransactionHelper.CheckForTransactionErrors(ref result, true, errorMessage);
            }
            catch (Exception ex)
            {
                var cause = ex is INativeMutationReconciliationRequired ? ex
                    : dispatched ? new EthereumNftMutationReconciliationException(submittedHash, ex) : ex;
                OASISErrorHandling.HandleError(ref result, string.Concat(errorMessage, cause.Message), cause);
                if (!dispatched && ex is ArgumentException) result.ErrorCode = "HYPERDRIVE_PAYLOAD_INVALID";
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
            var dispatched = false;
            Nethereum.RPC.Eth.DTOs.TransactionReceipt receipt = null;
            try
            {
                // Owner lookup, native submission and receipt proof must use the same admitted contract.
                if (request != null)
                    request = new BurnWeb3NFTRequest
                    {
                        TokenId = request.TokenId, NFTTokenAddress = request.NFTTokenAddress,
                        OwnerPrivateKey = request.OwnerPrivateKey, OwnerPublicKey = request.OwnerPublicKey,
                        OwnerSeedPhrase = request.OwnerSeedPhrase
                    };
                if (request == null || !BigInteger.TryParse(request.TokenId, System.Globalization.NumberStyles.None,
                    System.Globalization.CultureInfo.InvariantCulture, out var tokenId)
                    || tokenId < 0 || tokenId >= (BigInteger.One << 256))
                    throw new ArgumentException("Burn requires an explicit decimal uint256 token ID; the OASIS GUID is not a native token ID.");
                if (!Nethereum.Util.AddressUtil.Current.IsValidEthereumAddressHexFormat(request.NFTTokenAddress)
                    || string.Equals(request.NFTTokenAddress, "0x0000000000000000000000000000000000000000", StringComparison.OrdinalIgnoreCase))
                    throw new ArgumentException("A nonzero NFT contract address is required.");
                if (string.IsNullOrWhiteSpace(request.OwnerPrivateKey))
                    throw new ArgumentException("NFT owner private key is required.");
                var account = new Account(request.OwnerPrivateKey, ChainId);
                if (!IsProviderActivated)
                {
                    var activation = await ActivateProviderAsync();
                    if (activation.IsError) throw new InvalidOperationException(activation.Message, activation.Exception);
                }
                await _nftSendGate.WaitAsync();
                try
                {
                    const string abi = "[{\"type\":\"function\",\"name\":\"ownerOf\",\"inputs\":[{\"name\":\"id\",\"type\":\"uint256\"}],\"outputs\":[{\"name\":\"owner\",\"type\":\"address\"}],\"stateMutability\":\"view\"},{\"type\":\"function\",\"name\":\"burn\",\"inputs\":[{\"name\":\"id\",\"type\":\"uint256\"}],\"outputs\":[],\"stateMutability\":\"nonpayable\"}]";
                    var web3 = CreateWeb3WithAccount(account, HostURI);
                    var contract = web3.Eth.GetContract(abi, request.NFTTokenAddress);
                    var owner = await contract.GetFunction("ownerOf").CallAsync<string>(tokenId);
                    if (!string.Equals(owner, account.Address, StringComparison.OrdinalIgnoreCase))
                        throw new InvalidOperationException("NFT burn signer is not the token owner.");
                    // Explicit ERC-721 burn(uint256) extension, not an assumed GUID mapping.
                    dispatched = true;
                    receipt = await SubmitNftAsync(web3, contract.GetFunction("burn"),
                        account.Address, new HexBigInteger(600000), tokenId);
                    if (!StorageReceiptSucceeded(receipt))
                    {
                        result.IsError = true; result.ErrorCode = "ETHEREUM_NFT_REVERTED";
                        result.Result = new Web3NFTTransactionResponse { TransactionResult = receipt.TransactionHash };
                        result.Message = "ERC-721 burn transaction reverted."; return result;
                    }
                    NextGenSoftware.OASIS.Providers.Shared.Evm.EvmErc721TransferReceipt.Verify(receipt,
                        request.NFTTokenAddress, account.Address, "0x" + new string('0',40), tokenId);
                    result.Result = new Web3NFTTransactionResponse {
                        TransactionResult = receipt.TransactionHash,
                        Web3NFT = new Web3NFT { NFTTokenAddress = request.NFTTokenAddress,
                            TokenId = tokenId.ToString(System.Globalization.CultureInfo.InvariantCulture) } };
                    result.IsSaved = true; result.IsDeleted = true;
                }
                finally { _nftSendGate.Release(); }
            }
            catch (Exception cause)
            {
                result.IsError = true;
                result.Exception = cause is INativeMutationReconciliationRequired ? cause
                    : dispatched ? new EthereumNftMutationReconciliationException(receipt?.TransactionHash, cause) : cause;
                result.Message = result.Exception.Message;
                if (!dispatched && cause is ArgumentException) result.ErrorCode = "HYPERDRIVE_PAYLOAD_INVALID";
            }
            return result;
        }

        public OASISResult<IWeb3NFTTransactionResponse> LockNFT(ILockWeb3NFTRequest request)
        {
            return LockNFTAsync(request).Result;
        }

        public async Task<OASISResult<IWeb3NFTTransactionResponse>> LockNFTAsync(ILockWeb3NFTRequest request)
        {
            var result = new OASISResult<IWeb3NFTTransactionResponse>(new Web3NFTTransactionResponse());
            string errorMessage = "Error in LockNFTAsync method in EthereumOASIS. Reason: ";

            try
            {
                if (!IsProviderActivated)
                {
                    var activateResult = ActivateProvider();
                    if (activateResult.IsError)
                    {
                        OASISErrorHandling.HandleError(ref result, $"Failed to activate Ethereum provider: {activateResult.Message}");
                        return result;
                    }
                }
                if (Web3Client == null)
                {
                    OASISErrorHandling.HandleError(ref result, "Ethereum Web3Client is not initialized");
                    return result;
                }

                if (request == null || string.IsNullOrWhiteSpace(request.NFTTokenAddress))
                {
                    OASISErrorHandling.HandleError(ref result, "NFT token address is required");
                    return result;
                }

                // Lock NFT by transferring to bridge pool address
                var bridgePoolAddress = _contractAddress ?? ContractAddress ?? "0x0000000000000000000000000000000000000000";
                
                var sendRequest = new SendWeb3NFTRequest
                {
                    TokenAddress = request.NFTTokenAddress,
                    FromWalletAddress = "", // Will be retrieved from KeyManager
                    ToWalletAddress = bridgePoolAddress
                };

                // Get owner address from KeyManager
                var keysResult = KeyManager.GetProviderPrivateKeysForAvatarById(request.LockedByAvatarId, Core.Enums.ProviderType.EthereumOASIS);
                if (keysResult.IsError || keysResult.Result == null || keysResult.Result.Count == 0)
                {
                    OASISErrorHandling.HandleError(ref result, "Could not retrieve private key for avatar");
                    return result;
                }

                var senderAccount = new Account(keysResult.Result[0], ChainId);
                sendRequest.FromWalletAddress = senderAccount.Address;

                return await SendNFTAsync(sendRequest);
            }
            catch (Exception ex)
            {
                OASISErrorHandling.HandleError(ref result, string.Concat(errorMessage, ex.Message), ex);
            }
            return result;
        }

        public OASISResult<IWeb3NFTTransactionResponse> UnlockNFT(IUnlockWeb3NFTRequest request)
        {
            return UnlockNFTAsync(request).Result;
        }

        public async Task<OASISResult<IWeb3NFTTransactionResponse>> UnlockNFTAsync(IUnlockWeb3NFTRequest request)
        {
            var result = new OASISResult<IWeb3NFTTransactionResponse>(new Web3NFTTransactionResponse());
            string errorMessage = "Error in UnlockNFTAsync method in EthereumOASIS. Reason: ";

            try
            {
                if (!IsProviderActivated)
                {
                    var activateResult = ActivateProvider();
                    if (activateResult.IsError)
                    {
                        OASISErrorHandling.HandleError(ref result, $"Failed to activate Ethereum provider: {activateResult.Message}");
                        return result;
                    }
                }
                if (Web3Client == null)
                {
                    OASISErrorHandling.HandleError(ref result, "Ethereum Web3Client is not initialized");
                    return result;
                }

                if (request == null || string.IsNullOrWhiteSpace(request.NFTTokenAddress))
                {
                    OASISErrorHandling.HandleError(ref result, "NFT token address is required");
                    return result;
                }

                // Unlock NFT by transferring from bridge pool to receiver
                // In a real implementation, the receiver address would come from the request or be determined by the bridge
                var bridgePoolAddress = _contractAddress ?? ContractAddress ?? "0x0000000000000000000000000000000000000000";
                
                // Get receiver address from KeyManager
                var keysResult = KeyManager.GetProviderPrivateKeysForAvatarById(request.UnlockedByAvatarId, Core.Enums.ProviderType.EthereumOASIS);
                if (keysResult.IsError || keysResult.Result == null || keysResult.Result.Count == 0)
                {
                    OASISErrorHandling.HandleError(ref result, "Could not retrieve private key for avatar");
                    return result;
                }

                var receiverAccount = new Account(keysResult.Result[0], ChainId);
                
                var sendRequest = new SendWeb3NFTRequest
                {
                    TokenAddress = request.NFTTokenAddress,
                    FromWalletAddress = bridgePoolAddress,
                    ToWalletAddress = receiverAccount.Address
                };

                // Use OASIS account to send from bridge pool
                var oasisAccount = _oasisAccount ?? new Account(ChainPrivateKey, ChainId);
                var web3 = CreateWeb3WithAccount(oasisAccount, HostURI);
                
                var erc721Abi = @"[{""constant"":false,""inputs"":[{""name"":""_from"",""type"":""address""},{""name"":""_to"",""type"":""address""},{""name"":""_tokenId"",""type"":""uint256""}],""name"":""transferFrom"",""outputs"":[],""payable"":false,""stateMutability"":""nonpayable"",""type"":""function""}]";
                var erc721Contract = web3.Eth.GetContract(erc721Abi, request.NFTTokenAddress);
                var transferFunction = erc721Contract.GetFunction("transferFrom");

                // Token ID would need to be retrieved from the NFT record
                var tokenId = BigInteger.Zero; // Should be retrieved from request.Web3NFTId

                var receipt = await transferFunction.SendTransactionAndWaitForReceiptAsync(
                    oasisAccount.Address,
                    new HexBigInteger(600000),
                    null,
                    null,
                    bridgePoolAddress,
                    receiverAccount.Address,
                    tokenId);

                if (receipt.HasErrors() == true)
                {
                    OASISErrorHandling.HandleError(ref result, string.Concat(errorMessage, "ERC-721 unlock transfer failed."));
                    return result;
                }

                result.Result.TransactionResult = receipt.TransactionHash;
                TransactionHelper.CheckForTransactionErrors(ref result, true, errorMessage);
            }
            catch (Exception ex)
            {
                OASISErrorHandling.HandleError(ref result, string.Concat(errorMessage, ex.Message), ex);
            }
            return result;
        }

        public async Task<OASISResult<BridgeTransactionResponse>> WithdrawNFTAsync(string nftTokenAddress, string tokenId, string senderAccountAddress, string senderPrivateKey)
        {
            var result = new OASISResult<BridgeTransactionResponse>();
            try
            {
                if (!IsProviderActivated)
                {
                    var activateResult = ActivateProvider();
                    if (activateResult.IsError)
                    {
                        OASISErrorHandling.HandleError(ref result, $"Failed to activate Ethereum provider: {activateResult.Message}");
                        return result;
                    }
                }
                if (Web3Client == null)
                {
                    OASISErrorHandling.HandleError(ref result, "Ethereum Web3Client is not initialized");
                    return result;
                }

                if (string.IsNullOrWhiteSpace(nftTokenAddress) || string.IsNullOrWhiteSpace(tokenId) ||
                    string.IsNullOrWhiteSpace(senderAccountAddress) || string.IsNullOrWhiteSpace(senderPrivateKey))
                {
                    OASISErrorHandling.HandleError(ref result, "NFT token address, token ID, sender account address, and private key are required");
                    return result;
                }

                // Lock NFT by transferring to bridge pool
                var bridgePoolAddress = _contractAddress ?? ContractAddress ?? "0x0000000000000000000000000000000000000000";
                
                var lockRequest = new LockWeb3NFTRequest
                {
                    NFTTokenAddress = nftTokenAddress,
                    LockedByAvatarId = Guid.Empty // Would be retrieved from senderAccountAddress in production
                };

                var lockResult = await LockNFTAsync(lockRequest);
                
                if (lockResult.IsError)
                {
                    result.IsError = true;
                    result.Message = lockResult.Message;
                    result.Result = new BridgeTransactionResponse
                    {
                        TransactionId = string.Empty,
                        IsSuccessful = false,
                        ErrorMessage = lockResult.Message,
                        Status = BridgeTransactionStatus.Canceled
                    };
                    return result;
                }

                result.Result = new BridgeTransactionResponse
                {
                    TransactionId = lockResult.Result.TransactionResult,
                    IsSuccessful = !lockResult.IsError,
                    Status = !lockResult.IsError ? BridgeTransactionStatus.Completed : BridgeTransactionStatus.Canceled
                };
                result.IsError = false;
            }
            catch (Exception ex)
            {
                OASISErrorHandling.HandleError(ref result, $"Error withdrawing NFT: {ex.Message}", ex);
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

        public async Task<OASISResult<BridgeTransactionResponse>> DepositNFTAsync(string nftTokenAddress, string tokenId, string receiverAccountAddress, string sourceTransactionHash = null)
        {
            var result = new OASISResult<BridgeTransactionResponse>();
            try
            {
                if (!IsProviderActivated)
                {
                    var activateResult = ActivateProvider();
                    if (activateResult.IsError)
                    {
                        OASISErrorHandling.HandleError(ref result, $"Failed to activate Ethereum provider: {activateResult.Message}");
                        return result;
                    }
                }
                if (Web3Client == null)
                {
                    OASISErrorHandling.HandleError(ref result, "Ethereum Web3Client is not initialized");
                    return result;
                }

                if (string.IsNullOrWhiteSpace(nftTokenAddress) || string.IsNullOrWhiteSpace(tokenId) ||
                    string.IsNullOrWhiteSpace(receiverAccountAddress))
                {
                    OASISErrorHandling.HandleError(ref result, "NFT token address, token ID, and receiver account address are required");
                    return result;
                }

                // Mint or unlock NFT on destination chain
                // For now, we'll use unlock (assuming NFT was locked on source chain)
                var unlockRequest = new UnlockWeb3NFTRequest
                {
                    NFTTokenAddress = nftTokenAddress,
                    UnlockedByAvatarId = Guid.Empty // Would be retrieved from receiverAccountAddress in production
                };

                var unlockResult = await UnlockNFTAsync(unlockRequest);
                
                if (unlockResult.IsError)
                {
                    result.IsError = true;
                    result.Message = unlockResult.Message;
                    result.Result = new BridgeTransactionResponse
                    {
                        TransactionId = string.Empty,
                        IsSuccessful = false,
                        ErrorMessage = unlockResult.Message,
                        Status = BridgeTransactionStatus.Canceled
                    };
                    return result;
                }

                result.Result = new BridgeTransactionResponse
                {
                    TransactionId = unlockResult.Result.TransactionResult,
                    IsSuccessful = !unlockResult.IsError,
                    Status = !unlockResult.IsError ? BridgeTransactionStatus.Completed : BridgeTransactionStatus.Canceled
                };
                result.IsError = false;
            }
            catch (Exception ex)
            {
                OASISErrorHandling.HandleError(ref result, $"Error depositing NFT: {ex.Message}", ex);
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

        public OASISResult<IWeb3NFT> LoadOnChainNFTData(string nftTokenAddress)
        {
            return LoadOnChainNFTDataAsync(nftTokenAddress).Result;
        }

        public async Task<OASISResult<IWeb3NFT>> LoadOnChainNFTDataAsync(string nftTokenAddress)
        {
            var result = new OASISResult<IWeb3NFT>();
            string errorMessage = "Error in LoadOnChainNFTDataAsync method in EthereumOASIS. Reason: ";

            try
            {
                if (!IsProviderActivated)
                {
                    var activateResult = ActivateProvider();
                    if (activateResult.IsError)
                    {
                        OASISErrorHandling.HandleError(ref result, $"Failed to activate Ethereum provider: {activateResult.Message}");
                        return result;
                    }
                }
                if (Web3Client == null)
                {
                    OASISErrorHandling.HandleError(ref result, "Ethereum Web3Client is not initialized");
                    return result;
                }

                if (string.IsNullOrWhiteSpace(nftTokenAddress))
                {
                    OASISErrorHandling.HandleError(ref result, "NFT token address is required");
                    return result;
                }

                // ERC-721 standard functions ABI
                var erc721Abi = @"[
                    {""constant"":true,""inputs"":[{""name"":""_tokenId"",""type"":""uint256""}],""name"":""ownerOf"",""outputs"":[{""name"":""owner"",""type"":""address""}],""type"":""function""},
                    {""constant"":true,""inputs"":[{""name"":""_tokenId"",""type"":""uint256""}],""name"":""tokenURI"",""outputs"":[{""name"":""_tokenURI"",""type"":""string""}],""type"":""function""},
                    {""constant"":true,""inputs"":[],""name"":""name"",""outputs"":[{""name"":""_name"",""type"":""string""}],""type"":""function""},
                    {""constant"":true,""inputs"":[],""name"":""symbol"",""outputs"":[{""name"":""_symbol"",""type"":""string""}],""type"":""function""}
                ]";
                
                var erc721Contract = Web3Client.Eth.GetContract(erc721Abi, nftTokenAddress);
                
                var nameFunction = erc721Contract.GetFunction("name");
                var symbolFunction = erc721Contract.GetFunction("symbol");
                
                var name = await nameFunction.CallAsync<string>();
                var symbol = await symbolFunction.CallAsync<string>();

                var web3NFT = new Web3NFT
                {
                    NFTTokenAddress = nftTokenAddress,
                    Title = name,
                    Symbol = symbol
                };

                result.Result = web3NFT;
                result.IsError = false;
            }
            catch (Exception ex)
            {
                OASISErrorHandling.HandleError(ref result, string.Concat(errorMessage, ex.Message), ex);
            }
            return result;
        }


    }
}
