using System;
using System.Threading;
using System.Threading.Tasks;
using NextGenSoftware.OASIS.API.Core.Enums;
using NextGenSoftware.OASIS.API.Core.Interfaces.NFT;
using NextGenSoftware.OASIS.API.Core.Interfaces.NFT.Requests;
using NextGenSoftware.OASIS.API.Core.Interfaces.NFT.Responses;
using NextGenSoftware.OASIS.API.Core.Managers.Bridge.DTOs;
using NextGenSoftware.OASIS.API.Core.Managers.Bridge.Enums;
using NextGenSoftware.OASIS.API.Core.Objects.NFT;
using NextGenSoftware.OASIS.API.Core.Objects.Wallets.Response;
using NextGenSoftware.OASIS.Common;
using NextGenSoftware.OASIS.API.Core.Objects.Wallet.Requests;
using System.Net.Http;
using System.Text.Json;
using Aptos;

namespace NextGenSoftware.OASIS.API.Providers.AptosOASIS;

public partial class AptosOASIS
{
    private const string NftRecordType = "nft";

    private static OASISResult<IWeb3NFTTransactionResponse> NftError(string message, Exception ex = null) =>
        new() { IsError = true, Message = message, Exception = ex };

    /// <summary>The NFT's holder in its OASIS Move record: the address it was last sent to (or delivered to by its
    /// mint), else the account that minted it.</summary>
    private static string NftHolder(Web3NFT nft) =>
        string.IsNullOrWhiteSpace(nft.SendToAddressAfterMinting) ? nft.NFTMintedUsingWalletAddress : nft.SendToAddressAfterMinting;

    /// <summary>Loads the NFT and proves the request's own key controls its holder. The record write that follows is
    /// OASIS's own index entry and stays signed by the configured account, but only after this proof.</summary>
    private async Task<OASISResult<Web3NFT>> LoadNftHeldByKeyAsync(string key, string privateKey, string walletAddress, string operation)
    {
        var signer = ProveOwnerKey(privateKey, walletAddress, operation);
        if (signer.IsError) return OwnershipNotProven<Web3NFT>(signer.Message, signer.Exception);
        if (string.IsNullOrWhiteSpace(key)) return new() { IsError = true, Message = "The NFT token address or id is required." };
        var loaded = await LoadOnChainNFTDataAsync(key);
        if (loaded.Result is not Web3NFT nft) return new() { IsError = true, Message = loaded.Message, Exception = loaded.Exception };
        // The record is written back under the key it names, so it must name the key it was found under: ownership is
        // proven for exactly the record the write replaces.
        if (!string.Equals(nft.NFTTokenAddress, key, StringComparison.Ordinal))
            return new() { IsError = true, Message = $"The Aptos NFT record under '{key}' names another token address; the {operation} was not submitted." };
        if (NormalizeAddress(NftHolder(nft)) != NormalizeAddress(signer.Result.Address.ToString()))
            return OwnershipNotProven<Web3NFT>($"OwnerPrivateKey does not control the wallet that holds this NFT; the {operation} was not submitted.");
        return new(nft);
    }

    private async Task<(Web3NFT Nft, string Hash)> SaveNftAsync(Web3NFT nft)
    {
        var hash = await UpsertRecordWithHashAsync(NftRecordType, nft.NFTTokenAddress, nft);
        return (nft, hash);
    }

    public OASISResult<IWeb3NFTTransactionResponse> MintNFT(IMintWeb3NFTRequest request) => MintNFTAsync(request).Result;
    public async Task<OASISResult<IWeb3NFTTransactionResponse>> MintNFTAsync(IMintWeb3NFTRequest request)
    {
        try
        {
            if (!_isActivated) return NftError("Aptos provider is not activated.");
            if (!string.IsNullOrWhiteSpace(request.SendToAddressAfterMinting) && CanonicalAccountAddress(request.SendToAddressAfterMinting) == null)
                return new() { IsError = true, ErrorCode = AddressInvalidErrorCode, Message = "SendToAddressAfterMinting must be an Aptos account address." };
            // The NFT manager is the one recipient rule: it checks the address is linked to the recipient avatar and sets
            // SendToAddressAfterMinting. A recipient avatar without that address is refused, never minted to the mint account.
            if (string.IsNullOrWhiteSpace(request.SendToAddressAfterMinting) && (request.SendToAvatarAfterMintingId != Guid.Empty
                    || !string.IsNullOrWhiteSpace(request.SendToAvatarAfterMintingUsername) || !string.IsNullOrWhiteSpace(request.SendToAvatarAfterMintingEmail)))
                return new() { IsError = true, ErrorCode = AddressInvalidErrorCode, Message = "A recipient avatar was given without SendToAddressAfterMinting. "
                    + "Mint through the NFT manager: it checks the address is linked to the recipient avatar (or uses its default wallet) and sets it." };
            var id = Guid.NewGuid();
            var nft = new Web3NFT
            {
                Id = id, NFTTokenAddress = id.ToString("N"), Title = request.Title, Description = request.Description,
                Symbol = request.Symbol, JSONMetaData = request.JSONMetaData, JSONMetaDataURL = request.JSONMetaDataURL,
                ImageUrl = request.ImageUrl, ThumbnailUrl = request.ThumbnailUrl, MetaData = request.MetaData,
                Tags = request.Tags, MintedByAvatarId = request.MintedByAvatarId, MintedOn = DateTime.UtcNow,
                SendToAddressAfterMinting = request.SendToAddressAfterMinting,
                NFTMintedUsingWalletAddress = _account.Address.ToString(), OASISMintWalletAddress = _account.Address.ToString(),
                OnChainProvider = new(Core.Enums.ProviderType.AptosOASIS), StoreNFTMetaDataOnChain = true
            };
            var saved = await SaveNftAsync(nft);
            nft.MintTransactionHash = saved.Hash;
            // The one record write both mints and, when a recipient is named, makes it the holder: that transaction is the delivery.
            var delivered = !string.IsNullOrWhiteSpace(nft.SendToAddressAfterMinting);
            if (delivered) nft.SendNFTTransactionHash = saved.Hash;
            return new(new Web3NFTTransactionResponse { Web3NFT = nft, TransactionResult = saved.Hash, SendNFTTransactionResult = delivered ? saved.Hash : null })
            {
                Message = delivered
                    ? "OASIS NFT minted into the Aptos Move contract and delivered by one signed SDK transaction."
                    : "OASIS NFT minted into the Aptos Move contract by a signed SDK transaction."
            };
        }
        catch (Exception ex) { return NftError($"Error minting Aptos NFT: {ex.Message}", ex); }
    }

    public OASISResult<IWeb3NFT> LoadOnChainNFTData(string nftTokenAddress) => LoadOnChainNFTDataAsync(nftTokenAddress).Result;
    public async Task<OASISResult<IWeb3NFT>> LoadOnChainNFTDataAsync(string nftTokenAddress)
    {
        try
        {
            var nft = await GetRecordAsync<Web3NFT>(NftRecordType, nftTokenAddress);
            return new(nft) { Message = nft == null ? $"Aptos NFT '{nftTokenAddress}' was not found." : "Aptos NFT loaded from Move storage." };
        }
        catch (Exception ex) { return new() { IsError = true, Message = ex.Message, Exception = ex }; }
    }

    public OASISResult<IWeb3NFTTransactionResponse> SendNFT(ISendWeb3NFTRequest request) => SendNFTAsync(request).Result;
    public async Task<OASISResult<IWeb3NFTTransactionResponse>> SendNFTAsync(ISendWeb3NFTRequest request)
    {
        try
        {
            if (CanonicalAccountAddress(request.ToWalletAddress) == null)
                return new() { IsError = true, ErrorCode = AddressInvalidErrorCode, Message = "ToWalletAddress must be an Aptos account address." };
            var key = string.IsNullOrWhiteSpace(request.TokenId) ? request.TokenAddress : request.TokenId;
            var held = await LoadNftHeldByKeyAsync(key, request.OwnerPrivateKey, request.FromWalletAddress, "NFT send");
            if (held.IsError) return new() { IsError = true, ErrorCode = held.ErrorCode, Message = held.Message, Exception = held.Exception };
            var nft = held.Result;
            nft.SendToAddressAfterMinting = request.ToWalletAddress;
            var saved = await SaveNftAsync(nft); nft.SendNFTTransactionHash = saved.Hash;
            return new(new Web3NFTTransactionResponse { Web3NFT = nft, TransactionResult = saved.Hash, SendNFTTransactionResult = saved.Hash }) { Message = "Aptos NFT ownership updated by a signed SDK transaction." };
        }
        catch (Exception ex) { return NftError($"Error sending Aptos NFT: {ex.Message}", ex); }
    }

    public OASISResult<IWeb3NFTTransactionResponse> BurnNFT(IBurnWeb3NFTRequest request) => BurnNFTAsync(request).Result;
    public async Task<OASISResult<IWeb3NFTTransactionResponse>> BurnNFTAsync(IBurnWeb3NFTRequest request)
    {
        try
        {
            var key = string.IsNullOrWhiteSpace(request.NFTTokenAddress) ? request.Web3NFTId.ToString("N") : request.NFTTokenAddress;
            var held = await LoadNftHeldByKeyAsync(key, request.OwnerPrivateKey, null, "NFT burn");
            if (held.IsError) return new() { IsError = true, ErrorCode = held.ErrorCode, Message = held.Message, Exception = held.Exception };
            var hash = await DeleteRecordWithHashAsync(NftRecordType, key);
            return new(new Web3NFTTransactionResponse { Web3NFT = held.Result, TransactionResult = hash }) { Message = "Aptos NFT burned by a signed SDK transaction." };
        }
        catch (Exception ex) { return NftError($"Error burning Aptos NFT: {ex.Message}", ex); }
    }

    // Lock and unlock requests carry no owner key, and Aptos has no id-bound escrow to hold an NFT under a lock id,
    // so both are refused before any read or submission.
    public OASISResult<IWeb3NFTTransactionResponse> LockNFT(ILockWeb3NFTRequest request) => EscrowCapabilityRequired<IWeb3NFTTransactionResponse>("lock NFTs");
    public Task<OASISResult<IWeb3NFTTransactionResponse>> LockNFTAsync(ILockWeb3NFTRequest request) => Task.FromResult(LockNFT(request));
    public OASISResult<IWeb3NFTTransactionResponse> UnlockNFT(IUnlockWeb3NFTRequest request) => EscrowCapabilityRequired<IWeb3NFTTransactionResponse>("unlock NFTs");
    public Task<OASISResult<IWeb3NFTTransactionResponse>> UnlockNFTAsync(IUnlockWeb3NFTRequest request) => Task.FromResult(UnlockNFT(request));

    /// <summary>The bridge leg out of Aptos, which must hold the NFT until the bridge releases or returns it. Aptos has
    /// no id-bound escrow to hold it in, and the release (deposit) and the rollback (unlock) are refused, so the
    /// withdrawal is refused before any request: a marker that send and burn do not honour would report a hold while
    /// the NFT stays transferable, and one they did honour could never be lifted.</summary>
    public Task<OASISResult<BridgeTransactionResponse>> WithdrawNFTAsync(string nftTokenAddress, string tokenId, string senderAccountAddress, string senderPrivateKey) =>
        Task.FromResult(EscrowRefused("hold NFTs for a bridge withdrawal"));

    /// <summary>A custody payout. Aptos holds no NFT in id-bound escrow to release, so it is refused before any request.</summary>
    public Task<OASISResult<BridgeTransactionResponse>> DepositNFTAsync(string nftTokenAddress, string tokenId, string receiverAccountAddress, string sourceTransactionHash = null) =>
        Task.FromResult(EscrowRefused("release NFTs from custody"));

    private static OASISResult<BridgeTransactionResponse> EscrowRefused(string operation)
    {
        var refused = EscrowCapabilityRequired<BridgeTransactionResponse>(operation);
        return BridgeResult(null, true, refused.Message, refused.ErrorCode);
    }

    public async Task<OASISResult<BridgeTransactionResponse>> WithdrawAsync(decimal amount, string senderAccountAddress, string senderPrivateKey)
    {
        if (NormalizeAddress(senderAccountAddress) != NormalizeAddress(_account.Address.ToString()))
            return BridgeResult(null, true, "Withdrawal sender must match the configured Aptos signing account.");
        if (string.IsNullOrWhiteSpace(senderPrivateKey))
            return BridgeResult(null, true, "Withdrawal requires the Aptos sender private key.");
        Ed25519Account suppliedAccount;
        try
        {
            suppliedAccount = new Ed25519Account(new Ed25519PrivateKey(senderPrivateKey, strict: false));
            if (NormalizeAddress(suppliedAccount.Address.ToString()) != NormalizeAddress(senderAccountAddress))
                return BridgeResult(null, true, "Withdrawal private key does not control the requested Aptos sender account.");
        }
        catch (Exception ex)
        {
            return BridgeResult(null, true, $"Withdrawal private key is invalid: {ex.Message}");
        }
        var sent = await SendTokenAsync(new SendWeb3TokenRequest { FromWalletAddress = senderAccountAddress, ToWalletAddress = _contractAddress, Amount = amount, OwnerPrivateKey = senderPrivateKey });
        return BridgeResult(sent.Result?.TransactionResult, sent.IsError, sent.Message, sent.ErrorCode);
    }

    /// <summary>Bridge payout: the one transfer the configured (treasury) account signs.</summary>
    public async Task<OASISResult<BridgeTransactionResponse>> DepositAsync(decimal amount, string receiverAccountAddress)
    {
        try
        {
            EnsureTransactionAccount();
            if (amount <= 0 || string.IsNullOrWhiteSpace(receiverAccountAddress))
                return BridgeResult(null, true, "A positive amount and receiver address are required.");
            var sent = await TransferAsync(_account, receiverAccountAddress, amount, null);
            return BridgeResult(sent.Result?.TransactionResult, sent.IsError, sent.Message, sent.ErrorCode);
        }
        catch (Exception ex) { return BridgeResult(null, true, $"Error paying out Aptos deposit: {ex.Message}"); }
    }

    public async Task<OASISResult<BridgeTransactionStatus>> GetTransactionStatusAsync(string transactionHash, CancellationToken token = default)
    {
        var hash = transactionHash?.ToLowerInvariant();
        if (hash == null || !AptosNativeDataReader.HashPattern.IsMatch(hash))
            return new() { IsError = true, ErrorCode = TransactionHashInvalidErrorCode, Message = "The transaction hash must be 0x and 64 hex digits." };
        try
        {
            using var response = await _httpClient.GetAsync($"/v1/transactions/by_hash/{Uri.EscapeDataString(hash)}", token);
            if (response.StatusCode == System.Net.HttpStatusCode.NotFound) return new(BridgeTransactionStatus.NotFound);
            response.EnsureSuccessStatusCode();
            using var json = JsonDocument.Parse(await response.Content.ReadAsStringAsync(token));
            var success = json.RootElement.TryGetProperty("success", out var value) && value.GetBoolean();
            return new(success ? BridgeTransactionStatus.Completed : BridgeTransactionStatus.Pending);
        }
        catch (Exception ex) { return new() { IsError = true, Message = ex.Message, Exception = ex }; }
    }

    // Runs any entry function signed by the configured account, so it is internal: only the provider's own
    // integration tests reach it (InternalsVisibleTo), never a caller acting for an avatar.
    internal OASISResult<string> SendSmartContractFunction(string contractAddress, string functionName, params object[] parameters) => SendSmartContractFunctionAsync(contractAddress, functionName, parameters).Result;
    internal async Task<OASISResult<string>> SendSmartContractFunctionAsync(string contractAddress, string functionName, params object[] parameters)
    {
        try
        {
            var segments = functionName.Split("::", StringSplitOptions.RemoveEmptyEntries);
            var id = segments.Length == 3 ? functionName : $"{contractAddress}::{functionName}";
            var hash = await ExecuteEntryFunctionAsync(id, Array.Empty<object>(), parameters);
            return new(hash) { Message = "Aptos entry function executed by a signed SDK transaction." };
        }
        catch (Exception ex) { return new() { IsError = true, Message = ex.Message, Exception = ex }; }
    }

    private static OASISResult<BridgeTransactionResponse> BridgeResult(string hash, bool error, string message, string errorCode = null) => new(new BridgeTransactionResponse
    { TransactionId = hash ?? string.Empty, IsSuccessful = !error, ErrorMessage = error ? message : null, Status = error ? BridgeTransactionStatus.NotFound : BridgeTransactionStatus.Completed }) { IsError = error, ErrorCode = errorCode, Message = message };
}
