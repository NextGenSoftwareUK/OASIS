using System;
using System.Linq;
using System.Numerics;
using System.Threading.Tasks;
using Nethereum.Hex.HexTypes;
using Nethereum.RPC.Eth.DTOs;
using Nethereum.Util;
using Nethereum.Web3;
using Nethereum.Web3.Accounts;
using NextGenSoftware.OASIS.API.Core.Interfaces.NFT.Requests;
using NextGenSoftware.OASIS.API.Core.Interfaces.Wallet.Requests;
using NextGenSoftware.OASIS.API.Core.Interfaces.Wallet.Responses;
using NextGenSoftware.OASIS.API.Core.Objects.Wallet.Responses;
using NextGenSoftware.OASIS.Common;

namespace NextGenSoftware.OASIS.Providers.Shared.Evm;

/// <summary>
/// Token and NFT operations that are signed only by their owner's key, shared by the legacy EVM providers (source-linked).
/// Every request is checked before anything is read from or sent to the chain, and every result reports the receipt's
/// real outcome.
/// </summary>
internal static class EvmOwnerSignedOperations
{
    internal const string OwnerKeyRequiredErrorCode = "OWNER_KEY_REQUIRED";
    internal const string EscrowCapabilityRequiredErrorCode = "OASIS_ESCROW_CAPABILITY_REQUIRED";
    internal const string InvalidRequestErrorCode = "HYPERDRIVE_PAYLOAD_INVALID";
    internal const string RevertedErrorCode = "NATIVE_TRANSACTION_REVERTED";
    internal const string MinterSignedMintUnsupportedErrorCode = "OASIS_MINTER_SIGNED_MINT_UNSUPPORTED";

    private const string Erc20Abi = "[{\"constant\":true,\"inputs\":[],\"name\":\"decimals\",\"outputs\":[{\"name\":\"\",\"type\":\"uint8\"}],\"type\":\"function\"},{\"constant\":false,\"inputs\":[{\"name\":\"_to\",\"type\":\"address\"},{\"name\":\"_value\",\"type\":\"uint256\"}],\"name\":\"mint\",\"outputs\":[],\"type\":\"function\"},{\"constant\":false,\"inputs\":[{\"name\":\"_value\",\"type\":\"uint256\"}],\"name\":\"burn\",\"outputs\":[],\"type\":\"function\"},{\"constant\":false,\"inputs\":[{\"name\":\"_to\",\"type\":\"address\"},{\"name\":\"_value\",\"type\":\"uint256\"}],\"name\":\"transfer\",\"outputs\":[{\"name\":\"\",\"type\":\"bool\"}],\"type\":\"function\"}]";
    internal const string Erc721OwnerAbi = "[{\"type\":\"function\",\"name\":\"ownerOf\",\"inputs\":[{\"name\":\"tokenId\",\"type\":\"uint256\"}],\"outputs\":[{\"name\":\"owner\",\"type\":\"address\"}],\"stateMutability\":\"view\"},{\"type\":\"function\",\"name\":\"burn\",\"inputs\":[{\"name\":\"tokenId\",\"type\":\"uint256\"}],\"outputs\":[],\"stateMutability\":\"nonpayable\"}]";

    /// <summary>An explicit refusal: nothing was read or submitted.</summary>
    internal static OASISResult<T> Refused<T>(string errorCode, string message) => new() { IsError = true, ErrorCode = errorCode, Message = message };

    internal static OASISResult<ITransactionResponse> TokenEscrowUnsupported(string provider, string operation)
        => Refused<ITransactionResponse>(EscrowCapabilityRequiredErrorCode, $"{provider} has no reviewed token escrow, so it cannot {operation} tokens. Nothing was submitted.");

    internal static OASISResult<T> NftEscrowUnsupported<T>(string provider, string operation)
        => Refused<T>(EscrowCapabilityRequiredErrorCode, $"{provider} has no reviewed NFT escrow, so it cannot {operation} an NFT. Nothing was submitted.");

    /// <summary>An NFT bridge step (withdraw locks the NFT in escrow, deposit releases or mints it) on a provider with no
    /// reviewed NFT escrow: refused before anything is read or submitted.</summary>
    internal static OASISResult<NextGenSoftware.OASIS.API.Core.Managers.Bridge.DTOs.BridgeTransactionResponse> NftBridgeUnsupported(string provider, string operation)
    {
        var refused = NftEscrowUnsupported<NextGenSoftware.OASIS.API.Core.Managers.Bridge.DTOs.BridgeTransactionResponse>(provider, operation);
        refused.Result = new NextGenSoftware.OASIS.API.Core.Managers.Bridge.DTOs.BridgeTransactionResponse
        {
            TransactionId = string.Empty,
            IsSuccessful = false,
            ErrorMessage = refused.Message,
            Status = NextGenSoftware.OASIS.API.Core.Managers.Bridge.Enums.BridgeTransactionStatus.Canceled
        };
        return refused;
    }

    /// <summary>The provider's NFT contract mints only for its owner (the configured account), so a mint signed by the
    /// minting avatar's own key cannot be made, and the configured key never mints on an avatar's behalf.</summary>
    internal static OASISResult<T> NftMintUnsupported<T>(string provider)
        => Refused<T>(MinterSignedMintUnsupportedErrorCode, $"{provider}'s NFT contract mints only for its owner, so it cannot mint an NFT signed by the minting avatar. Use a provider that mints with the minter's own key. Nothing was submitted.");

    /// <summary>Transfers exactly <c>Amount</c> of <c>FromTokenAddress</c> (scaled by the token's decimals) from
    /// <c>FromWalletAddress</c> to <c>ToWalletAddress</c>, signed by the owner's key (<c>OwnerPrivateKey</c>, or
    /// <c>FromWalletPrivateKey</c>), whose address on <paramref name="chainId"/> must equal <c>FromWalletAddress</c>.</summary>
    internal static async Task<OASISResult<ITransactionResponse>> TransferErc20Async(ISendWeb3TokenRequest request, BigInteger chainId,
        Func<bool> activated, Func<Account, Web3> signer, HexBigInteger gas, string errorMessage)
    {
        var alias = (request as NextGenSoftware.OASIS.API.Core.Objects.Wallet.Requests.SendWeb3TokenRequest)?.FromWalletPrivateKey;
        if (request != null && !string.IsNullOrWhiteSpace(request.OwnerPrivateKey) && !string.IsNullOrWhiteSpace(alias) && alias != request.OwnerPrivateKey)
            return Refused<ITransactionResponse>(InvalidRequestErrorCode, string.Concat(errorMessage, "The request carries two different owner keys. Nothing was submitted."));
        var key = string.IsNullOrWhiteSpace(request?.OwnerPrivateKey) ? alias : request.OwnerPrivateKey;
        if (string.IsNullOrWhiteSpace(key))
            return Refused<ITransactionResponse>(OwnerKeyRequiredErrorCode, string.Concat(errorMessage, "The token owner's private key is required. Nothing was submitted."));
        if (request.Amount <= 0 || !AddressUtil.Current.IsValidEthereumAddressHexFormat(request.FromTokenAddress)
            || !AddressUtil.Current.IsValidEthereumAddressHexFormat(request.ToWalletAddress)
            || string.Equals(request.ToWalletAddress, "0x" + new string('0', 40), StringComparison.OrdinalIgnoreCase))
            return Refused<ITransactionResponse>(InvalidRequestErrorCode, string.Concat(errorMessage, "A transfer requires a positive amount, a token contract and a nonzero recipient. Nothing was submitted."));
        var owner = new Account(key, chainId);
        if (!string.Equals(owner.Address, request.FromWalletAddress, StringComparison.OrdinalIgnoreCase))
            return Refused<ITransactionResponse>(InvalidRequestErrorCode, string.Concat(errorMessage, "The owner key does not belong to the sending wallet. Nothing was submitted."));
        if (!activated())
            return Refused<ITransactionResponse>(null, string.Concat(errorMessage, "The provider is not activated."));

        var token = signer(owner).Eth.GetContract(Erc20Abi, request.FromTokenAddress);
        var decimals = await token.GetFunction("decimals").CallAsync<byte>();
        var units = NextGenSoftware.OASIS.Providers.Shared.KeyValueStorage.ExactEvmTokenAmount.ToUnits(request.Amount, decimals);
        var receipt = await token.GetFunction("transfer").SendTransactionAndWaitForReceiptAsync(owner.Address, gas, new HexBigInteger(0), null, request.ToWalletAddress, units);
        return ReceiptOutcome(receipt, "Token sent successfully.", errorMessage);
    }

    /// <summary>Mints <c>Amount</c> of an existing ERC-20 to <c>ToWalletAddress</c>, signed by one of the minter's keys in
    /// <c>SigningPrivateKeys</c>. Keys are never resolved from an avatar id in the request.</summary>
    internal static async Task<OASISResult<ITransactionResponse>> MintErc20Async(IMintWeb3TokenRequest request, BigInteger chainId,
        Func<bool> activated, Func<Account, Web3> signer, Func<Task<OASISResult<string>>> readDefaultAddress, HexBigInteger gas, string errorMessage)
    {
        if (request == null)
            return Refused<ITransactionResponse>(InvalidRequestErrorCode, string.Concat(errorMessage, "Mint request is required."));
        if (request.SigningPrivateKeys == null || request.SigningPrivateKeys.Count == 0)
            return Refused<ITransactionResponse>(OwnerKeyRequiredErrorCode, string.Concat(errorMessage, "The minting avatar's signing keys are required. Nothing was submitted."));
        if (request.Amount <= 0 || !AddressUtil.Current.IsValidEthereumAddressHexFormat(request.TokenAddress)
            || !AddressUtil.Current.IsValidEthereumAddressHexFormat(request.ToWalletAddress)
            || string.Equals(request.ToWalletAddress, "0x" + new string('0', 40), StringComparison.OrdinalIgnoreCase))
            return Refused<ITransactionResponse>(InvalidRequestErrorCode, string.Concat(errorMessage, "Mint requires a positive amount, an existing token contract and a nonzero recipient."));
        if (!activated())
            return Refused<ITransactionResponse>(null, string.Concat(errorMessage, "The provider is not activated."));

        var selected = await EvmMintAccountSelection.SelectAsync(request.SigningPrivateKeys.ToList(), chainId, readDefaultAddress);
        if (selected.IsError)
            return Refused<ITransactionResponse>(selected.ErrorCode, string.Concat(errorMessage, selected.Message));

        var minter = selected.Result;
        var token = signer(minter).Eth.GetContract(Erc20Abi, request.TokenAddress);
        var decimals = await token.GetFunction("decimals").CallAsync<byte>();
        var units = NextGenSoftware.OASIS.Providers.Shared.KeyValueStorage.ExactEvmTokenAmount.ToUnits(request.Amount, decimals);
        var receipt = await token.GetFunction("mint").SendTransactionAndWaitForReceiptAsync(minter.Address, gas, null, null, request.ToWalletAddress, units);
        return ReceiptOutcome(receipt, "Token minted successfully.", errorMessage);
    }

    /// <summary>Burns exactly <c>Amount</c> (scaled by the token's decimals), signed by <c>OwnerPrivateKey</c>, whose
    /// address must equal <c>FromWalletAddress</c>.</summary>
    internal static async Task<OASISResult<ITransactionResponse>> BurnErc20Async(IBurnWeb3TokenRequest request, BigInteger chainId,
        Func<bool> activated, Func<Account, Web3> signer, HexBigInteger gas, string errorMessage)
    {
        if (request == null || string.IsNullOrWhiteSpace(request.OwnerPrivateKey))
            return Refused<ITransactionResponse>(OwnerKeyRequiredErrorCode, string.Concat(errorMessage, "The token owner's private key is required. Nothing was submitted."));
        if (request.Amount <= 0 || !AddressUtil.Current.IsValidEthereumAddressHexFormat(request.TokenAddress))
            return Refused<ITransactionResponse>(InvalidRequestErrorCode, string.Concat(errorMessage, "Burn requires a positive amount and a token contract address."));
        var owner = new Account(request.OwnerPrivateKey, chainId);
        if (!string.Equals(owner.Address, request.FromWalletAddress, StringComparison.OrdinalIgnoreCase))
            return Refused<ITransactionResponse>(InvalidRequestErrorCode, string.Concat(errorMessage, "The owner key does not belong to the burning wallet. Nothing was submitted."));
        if (!activated())
            return Refused<ITransactionResponse>(null, string.Concat(errorMessage, "The provider is not activated."));

        var token = signer(owner).Eth.GetContract(Erc20Abi, request.TokenAddress);
        var decimals = await token.GetFunction("decimals").CallAsync<byte>();
        var units = NextGenSoftware.OASIS.Providers.Shared.KeyValueStorage.ExactEvmTokenAmount.ToUnits(request.Amount, decimals);
        var receipt = await token.GetFunction("burn").SendTransactionAndWaitForReceiptAsync(owner.Address, gas, null, null, units);
        return ReceiptOutcome(receipt, "Token burned successfully.", errorMessage);
    }

    /// <summary>Builds the NFT owner's signing account and checks it against the expected sender (when one is given) and
    /// the token's on-chain owner, before anything is submitted.</summary>
    internal static async Task<OASISResult<(Account Owner, BigInteger TokenId)>> NftOwnerAsync(string ownerPrivateKey, string tokenIdText,
        string expectedSender, bool requireSender, BigInteger chainId, Func<bool> activated, Func<Web3> reader, string nftContract, string errorMessage)
    {
        if (string.IsNullOrWhiteSpace(ownerPrivateKey))
            return Refused<(Account, BigInteger)>(OwnerKeyRequiredErrorCode, string.Concat(errorMessage, "The NFT owner's private key is required. Nothing was submitted."));
        if (!NextGenSoftware.OASIS.API.Providers.Web3CoreOASIS.Web3NftTokenId.TryParse(tokenIdText, out var tokenId))
            return Refused<(Account, BigInteger)>(InvalidRequestErrorCode, string.Concat(errorMessage, "NFT token ID must be a decimal uint256 value. Nothing was submitted."));
        var account = new Account(ownerPrivateKey, chainId);
        if (requireSender && !string.Equals(account.Address, expectedSender, StringComparison.OrdinalIgnoreCase))
            return Refused<(Account, BigInteger)>(InvalidRequestErrorCode, string.Concat(errorMessage, "The owner key does not belong to the sending wallet. Nothing was submitted."));
        if (!AddressUtil.Current.IsValidEthereumAddressHexFormat(nftContract))
            return Refused<(Account, BigInteger)>(InvalidRequestErrorCode, string.Concat(errorMessage, "A valid NFT contract address is required. Nothing was submitted."));
        if (!activated())
            return Refused<(Account, BigInteger)>(null, string.Concat(errorMessage, "The provider is not activated."));
        var onChainOwner = await reader().Eth.GetContract(Erc721OwnerAbi, nftContract).GetFunction("ownerOf").CallAsync<string>(tokenId);
        if (!string.Equals(onChainOwner, account.Address, StringComparison.OrdinalIgnoreCase))
            return Refused<(Account, BigInteger)>(InvalidRequestErrorCode, string.Concat(errorMessage, "The owner key's wallet does not own this NFT. Nothing was submitted."));
        return new OASISResult<(Account, BigInteger)>((account, tokenId));
    }

    /// <summary>Burns an NFT, signed by its on-chain owner.</summary>
    internal static async Task<OASISResult<ITransactionResponse>> BurnNftAsync(IBurnWeb3NFTRequest request, string nftContract, BigInteger chainId,
        Func<bool> activated, Func<Web3> reader, Func<Account, Web3> signer, HexBigInteger gas, string errorMessage)
    {
        var owner = await NftOwnerAsync(request?.OwnerPrivateKey, request?.TokenId, null, false, chainId, activated, reader, nftContract, errorMessage);
        if (owner.IsError)
            return Refused<ITransactionResponse>(owner.ErrorCode, owner.Message);
        var (account, tokenId) = owner.Result;
        var receipt = await signer(account).Eth.GetContract(Erc721OwnerAbi, nftContract).GetFunction("burn")
            .SendTransactionAndWaitForReceiptAsync(account.Address, gas, new HexBigInteger(0), null, tokenId);
        return ReceiptOutcome(receipt, "NFT burned successfully.", errorMessage);
    }

    /// <summary>A transaction reports the chain's outcome: a missing or reverted receipt is an error, never a success.</summary>
    internal static OASISResult<ITransactionResponse> ReceiptOutcome(TransactionReceipt receipt, string success, string errorMessage)
    {
        var outcome = new OASISResult<ITransactionResponse>(new TransactionResponse { TransactionResult = receipt?.TransactionHash });
        if (receipt?.Status?.Value != BigInteger.One)
        {
            outcome.IsError = true;
            outcome.ErrorCode = RevertedErrorCode;
            outcome.Message = string.Concat(errorMessage, receipt == null
                ? "The transaction returned no receipt, so its outcome is unknown."
                : $"The transaction {receipt.TransactionHash} was mined but reverted.");
            return outcome;
        }
        outcome.Message = success;
        return outcome;
    }
}
