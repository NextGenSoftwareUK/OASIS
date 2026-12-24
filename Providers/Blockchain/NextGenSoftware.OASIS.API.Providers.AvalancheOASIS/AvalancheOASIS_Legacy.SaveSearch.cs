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
    public override OASISResult<IAvatar> SaveAvatar(IAvatar avatar)
    {
        ArgumentNullException.ThrowIfNull(avatar);

        OASISResult<IAvatar> result = new();

        try
        {
            Task<OASISResult<IAvatar>> saveAvatarTask = SaveAvatarAsync(avatar);
            saveAvatarTask.Wait();

            if (saveAvatarTask.IsCompletedSuccessfully)
                result = saveAvatarTask.Result;
            else
                OASISErrorHandling.HandleError(ref result, saveAvatarTask.Exception?.Message, saveAvatarTask.Exception);
        }
        catch (Exception ex)
        {
            OASISErrorHandling.HandleError(ref result, ex.Message, ex);
        }

        return result;
    }

    public override async Task<OASISResult<IAvatar>> SaveAvatarAsync(IAvatar avatar)
    {
        ArgumentNullException.ThrowIfNull(avatar);

        OASISResult<IAvatar> result = new();
        string errorMessage = "Error in SaveAvatarAsync method in AvalancheOASIS while saving avatar. Reason: ";

        try
        {
            // A chain record is public and permanent: it holds only the avatar's storage record.
            string avatarInfo = JsonSerializer.Serialize(AvatarStorageRecord.From(avatar));
            int avatarEntityId = HashUtility.GetNumericHash(avatar.Id.ToString());
            string avatarId = avatar.Username;

            // The provider pays for storage: the configured account sends the transaction and the record names the
            // avatar in its data. An avatar's wallet never has to fund, or be able to sign, a storage write.
            if (_contract == null || _oasisAccount == null)
            {
                OASISErrorHandling.HandleError(ref result, string.Concat(errorMessage, "The provider is not activated."));
                return result;
            }

            Function createAvatarFunc = _contract.GetFunction(AvalancheContractHelper.CreateAvatarFuncName);
            TransactionReceipt txReceipt = await createAvatarFunc.SendTransactionAndWaitForReceiptAsync(
                _oasisAccount.Address, receiptRequestCancellationToken: null, avatarEntityId, avatarId, avatarInfo);

            var outcome = EvmOwnerSignedOperations.ReceiptOutcome(txReceipt, string.Empty, errorMessage);
            if (outcome.IsError)
            {
                OASISErrorHandling.HandleError(ref result, outcome.Message);
                result.ErrorCode = outcome.ErrorCode;
                return result;
            }

            result.Result = avatar;
            result.IsError = false;
            result.IsSaved = true;
        }
        catch (RpcResponseException ex)
        {
            OASISErrorHandling.HandleError(ref result, string.Concat(errorMessage, ex.RpcError), ex);
        }
        catch (Exception ex)
        {
            OASISErrorHandling.HandleError(ref result, string.Concat(errorMessage, ex.Message), ex);
        }

        return result;
    }

    public override OASISResult<IAvatarDetail> SaveAvatarDetail(IAvatarDetail avatarDetail)
    {
        ArgumentNullException.ThrowIfNull(avatarDetail);

        OASISResult<IAvatarDetail> result = new();

        try
        {
            Task<OASISResult<IAvatarDetail>> saveAvatarDetailTask = SaveAvatarDetailAsync(avatarDetail);
            saveAvatarDetailTask.Wait();

            if (saveAvatarDetailTask.IsCompletedSuccessfully)
                result = saveAvatarDetailTask.Result;
            else
                OASISErrorHandling.HandleError(ref result, saveAvatarDetailTask.Exception?.Message, saveAvatarDetailTask.Exception);
        }
        catch (Exception ex)
        {
            OASISErrorHandling.HandleError(ref result, ex.Message, ex);
        }

        return result;
    }

    public override async Task<OASISResult<IAvatarDetail>> SaveAvatarDetailAsync(IAvatarDetail avatarDetail)
    {
        ArgumentNullException.ThrowIfNull(avatarDetail);

        OASISResult<IAvatarDetail> result = new();
        string errorMessage = "Error in SaveAvatarDetailAsync method in AvalancheOASIS while saving and avatar detail. Reason: ";

        try
        {
            string avatarDetailInfo = JsonSerializer.Serialize(avatarDetail);
            int avatarDetailEntityId = HashUtility.GetNumericHash(avatarDetail.Id.ToString());
            string avatarDetailId = avatarDetail.Id.ToString();

            // The provider pays for storage: the configured account sends the transaction and the record names the
            // avatar in its data. An avatar's wallet never has to fund, or be able to sign, a storage write.
            if (_contract == null || _oasisAccount == null)
            {
                OASISErrorHandling.HandleError(ref result, string.Concat(errorMessage, "The provider is not activated."));
                return result;
            }

            Function createAvatarDetailFunc = _contract.GetFunction(AvalancheContractHelper.CreateAvatarDetailFuncName);
            TransactionReceipt txReceipt = await createAvatarDetailFunc.SendTransactionAndWaitForReceiptAsync(
                _oasisAccount.Address, receiptRequestCancellationToken: null, avatarDetailEntityId, avatarDetailId, avatarDetailInfo);

            var outcome = EvmOwnerSignedOperations.ReceiptOutcome(txReceipt, string.Empty, errorMessage);
            if (outcome.IsError)
            {
                OASISErrorHandling.HandleError(ref result, outcome.Message);
                result.ErrorCode = outcome.ErrorCode;
                return result;
            }

            result.Result = avatarDetail;
            result.IsError = false;
            result.IsSaved = true;
        }
        catch (RpcResponseException ex)
        {
            OASISErrorHandling.HandleError(ref result, string.Concat(errorMessage, ex.RpcError), ex);
        }
        catch (Exception ex)
        {
            OASISErrorHandling.HandleError(ref result, string.Concat(errorMessage, ex.Message), ex);
        }

        return result;
    }

    public override OASISResult<IHolon> SaveHolon(IHolon holon, bool saveChildren = true, bool recursive = true, int maxChildDepth = 0, bool continueOnError = true, bool saveChildrenOnProvider = false)
    {
        return SaveHolonAsync(holon, saveChildren, recursive, maxChildDepth, continueOnError, saveChildrenOnProvider).Result;
    }

    public override async Task<OASISResult<IHolon>> SaveHolonAsync(IHolon holon, bool saveChildren = true, bool recursive = true, int maxChildDepth = 0, bool continueOnError = true, bool saveChildrenOnProvider = false)
    {
        ArgumentNullException.ThrowIfNull(holon);

        OASISResult<IHolon> result = new();
        string errorMessage = "Error in SaveHolonAsync method in AvalancheOASIS while saving holon. Reason: ";

        try
        {
            string holonInfo = JsonSerializer.Serialize(holon);
            int holonEntityId = HashUtility.GetNumericHash(holon.Id.ToString());
            string holonId = holon.Id.ToString();

            // The provider pays for storage: the configured account sends the transaction and the record names the
            // avatar in its data. An avatar's wallet never has to fund, or be able to sign, a storage write.
            if (_contract == null || _oasisAccount == null)
            {
                OASISErrorHandling.HandleError(ref result, string.Concat(errorMessage, "The provider is not activated."));
                return result;
            }

            Function createHolonFunc = _contract.GetFunction(AvalancheContractHelper.CreateHolonFuncName);
            TransactionReceipt txReceipt = await createHolonFunc.SendTransactionAndWaitForReceiptAsync(
                _oasisAccount.Address, receiptRequestCancellationToken: null, holonEntityId, holonId, holonInfo);

            var outcome = EvmOwnerSignedOperations.ReceiptOutcome(txReceipt, string.Empty, errorMessage);
            if (outcome.IsError)
            {
                OASISErrorHandling.HandleError(ref result, outcome.Message);
                result.ErrorCode = outcome.ErrorCode;
                return result;
            }

            result.Result = holon;
            result.IsError = false;
            result.IsSaved = true;
        }
        catch (RpcResponseException ex)
        {
            OASISErrorHandling.HandleError(ref result, string.Concat(errorMessage, ex.RpcError), ex);
        }
        catch (Exception ex)
        {
            OASISErrorHandling.HandleError(ref result, string.Concat(errorMessage, ex.Message), ex);
        }

        return result;
    }

    public override OASISResult<IEnumerable<IHolon>> SaveHolons(IEnumerable<IHolon> holons, bool saveChildren = true, bool recursive = true, int maxChildDepth = 0, int curentChildDepth = 0, bool continueOnError = true, bool saveChildrenOnProvider = false)
    {
        return SaveHolonsAsync(holons, saveChildren, recursive, maxChildDepth, curentChildDepth, continueOnError, saveChildrenOnProvider).Result;
    }

    public override async Task<OASISResult<IEnumerable<IHolon>>> SaveHolonsAsync(IEnumerable<IHolon> holons, bool saveChildren = true, bool recursive = true, int maxChildDepth = 0, int curentChildDepth = 0, bool continueOnError = true, bool saveChildrenOnProvider = false)
    {
        ArgumentNullException.ThrowIfNull(holons);

        OASISResult<IEnumerable<IHolon>> result = new();
        string errorMessage = "Error in SaveHolonsAsync method in AvalancheOASIS while saving holons. Reason: ";

        try
        {
            foreach (IHolon holon in holons)
            {
                OASISResult<IHolon> saveHolonResult = await SaveHolonAsync(holon, saveChildren, recursive, maxChildDepth, continueOnError, saveChildrenOnProvider);
                if (saveHolonResult.IsError)
                {
                    OASISErrorHandling.HandleError(ref result, string.Concat(errorMessage, saveHolonResult.DetailedMessage));

                    if (!continueOnError) break;
                }
            }

            result.Result = holons;
            result.IsError = false;
            result.IsSaved = true;
        }
        catch (RpcResponseException ex)
        {
            OASISErrorHandling.HandleError(ref result, string.Concat(errorMessage, ex.RpcError), ex);
        }
        catch (Exception ex)
        {
            OASISErrorHandling.HandleError(ref result, string.Concat(errorMessage, ex.Message), ex);
        }

        return result;
    }

    public override OASISResult<ISearchResults> Search(ISearchParams searchParams, bool loadChildren = true, bool recursive = true, int maxChildDepth = 0, bool continueOnError = true, int version = 0)
    {
        return SearchAsync(searchParams, loadChildren, recursive, maxChildDepth, continueOnError, version).Result;
    }

    public override async Task<OASISResult<ISearchResults>> SearchAsync(ISearchParams searchParams, bool loadChildren = true, bool recursive = true, int maxChildDepth = 0, bool continueOnError = true, int version = 0)
    {
        var result = new OASISResult<ISearchResults>();
        try
        {
            if (!IsProviderActivated)
            {
                var activateResult = await ActivateProviderAsync();
                if (activateResult.IsError)
                {
                    OASISErrorHandling.HandleError(ref result, $"Failed to activate Avalanche provider: {activateResult.Message}");
                    return result;
                }
            }

            // Search avatars and holons using Avalanche smart contract
            try
            {
                var searchResults = new SearchResults();
                var holons = new List<IHolon>();
                
                // For now, we'll return all holons since we don't have advanced search in the smart contract
                // In a real implementation, you'd have a mapping for search functionality
                var holonsCountFunction = _contract.GetFunction(GetHolonsCountFuncName);
                var holonsCount = await holonsCountFunction.CallAsync<BigInteger>();

                for (uint i = 0; i < holonsCount; i++)
                {
                    try
                    {
                        var getHolonFunction = _contract.GetFunction(GetHolonByIdFuncName);
                        var holonData = await getHolonFunction.CallDeserializingToObjectAsync<HolonStruct>(i);
                        
                        var holon = new Holon();
                        holon.Id = AvalancheContractHelper.CreateDeterministicGuid($"{ProviderType.Value}:holon:{holonData.EntityId}");
                        holon.Name = holonData.HolonId;
                        holon.ProviderMetaData.Add(this.ProviderType.Value, new Dictionary<string, string>
                        {
                            {"AvalancheEntityId", holonData.EntityId.ToString()},
                            {"AvalancheInfo", holonData.Info}
                        });
                        
                        holons.Add(holon);
                    }
                    catch (Exception ex)
                    {
                        // Skip invalid holons
                        continue;
                    }
                }
                
                searchResults.SearchResultHolons = holons;
                result.Result = searchResults;
                result.IsError = false;
                result.Message = "Search completed successfully from Avalanche";
            }
            catch (Exception ex)
            {
                OASISErrorHandling.HandleError(ref result, $"Error searching from Avalanche: {ex.Message}");
            }
        }
        catch (Exception ex)
        {
            OASISErrorHandling.HandleError(ref result, $"Error searching from Avalanche: {ex.Message}", ex);
        }
        return result;
    }

    public OASISResult<ITransactionResponse> SendTransaction(string fromWalletAddress, string toWalletAddress, decimal amount, string memoText)
    {
        return SendTransactionAsync(fromWalletAddress, toWalletAddress, amount, memoText).Result;
    }

    // This overload carries no key for fromWalletAddress, and the configured key never signs on another wallet's behalf,
    // so it cannot send. Use a send by avatar, which is signed by the sender's own wallet.
    public Task<OASISResult<ITransactionResponse>> SendTransactionAsync(string fromWalletAddress, string toWalletAddress, decimal amount, string memoText)
    {
        OASISResult<ITransactionResponse> result = new();
        OASISErrorHandling.HandleError(ref result, $"Error in SendTransactionAsync method in AvalancheOASIS. Reason: A send from {fromWalletAddress} needs that wallet's own key. Nothing was submitted.");
        result.ErrorCode = OwnerKeyRequiredErrorCode;
        return Task.FromResult(result);
    }

    /// <summary>The operation must be signed by its owner and no owner key was supplied.</summary>
    public const string OwnerKeyRequiredErrorCode = "OWNER_KEY_REQUIRED";

    public OASISResult<ITransactionResponse> SendTransactionByDefaultWallet(Guid fromAvatarId, Guid toAvatarId, decimal amount)
    {
        return SendTransactionByDefaultWalletAsync(fromAvatarId, toAvatarId, amount).Result;
    }

    public Task<OASISResult<ITransactionResponse>> SendTransactionByDefaultWalletAsync(Guid fromAvatarId, Guid toAvatarId, decimal amount)
        => SendFromCallerDefaultWalletAsync("SendTransactionByDefaultWalletAsync", "AVAX", amount,
            () => WalletManager.Instance.LoadCallerSigningDefaultWalletAsync(fromAvatarId, Chain),
            async () => WalletManager.RequireDefaultWallet(await WalletManager.Instance.GetAvatarDefaultWalletByIdAsync(toAvatarId, Chain), toAvatarId.ToString(), Chain));

    public OASISResult<ITransactionResponse> SendTransactionByEmail(string fromAvatarEmail, string toAvatarEmail, decimal amount)
        => SendTransactionByEmailAsync(fromAvatarEmail, toAvatarEmail, amount, "AVAX").Result;

    public OASISResult<ITransactionResponse> SendTransactionByEmail(string fromAvatarEmail, string toAvatarEmail, decimal amount, string token)
        => SendTransactionByEmailAsync(fromAvatarEmail, toAvatarEmail, amount, token).Result;

    public Task<OASISResult<ITransactionResponse>> SendTransactionByEmailAsync(string fromAvatarEmail, string toAvatarEmail, decimal amount)
        => SendTransactionByEmailAsync(fromAvatarEmail, toAvatarEmail, amount, "AVAX");

    public Task<OASISResult<ITransactionResponse>> SendTransactionByEmailAsync(string fromAvatarEmail, string toAvatarEmail, decimal amount, string token)
        => SendFromCallerDefaultWalletAsync("SendTransactionByEmailAsync", token, amount,
            () => WalletManager.Instance.LoadCallerSigningDefaultWalletByEmailAsync(fromAvatarEmail, Chain),
            async () => WalletManager.RequireDefaultWallet(await WalletManager.Instance.GetAvatarDefaultWalletByEmailAsync(toAvatarEmail, Chain), toAvatarEmail, Chain));

    public OASISResult<ITransactionResponse> SendTransactionById(Guid fromAvatarId, Guid toAvatarId, decimal amount)
        => SendTransactionByIdAsync(fromAvatarId, toAvatarId, amount, "AVAX").Result;

    public OASISResult<ITransactionResponse> SendTransactionById(Guid fromAvatarId, Guid toAvatarId, decimal amount, string token)
        => SendTransactionByIdAsync(fromAvatarId, toAvatarId, amount, token).Result;

    public Task<OASISResult<ITransactionResponse>> SendTransactionByIdAsync(Guid fromAvatarId, Guid toAvatarId, decimal amount)
        => SendTransactionByIdAsync(fromAvatarId, toAvatarId, amount, "AVAX");

    public Task<OASISResult<ITransactionResponse>> SendTransactionByIdAsync(Guid fromAvatarId, Guid toAvatarId, decimal amount, string token)
        => SendFromCallerDefaultWalletAsync("SendTransactionByIdAsync", token, amount,
            () => WalletManager.Instance.LoadCallerSigningDefaultWalletAsync(fromAvatarId, Chain),
            async () => WalletManager.RequireDefaultWallet(await WalletManager.Instance.GetAvatarDefaultWalletByIdAsync(toAvatarId, Chain), toAvatarId.ToString(), Chain));

    private const Core.Enums.ProviderType Chain = Core.Enums.ProviderType.AvalancheOASIS;

    // A send by avatar is signed with the sender's own decrypted default Avalanche wallet. The caller check runs before
    // anything is loaded: no wallet is decrypted unless the sender is the authenticated caller. These sends move native
    // AVAX; another token is refused rather than sent as AVAX.
    private async Task<OASISResult<ITransactionResponse>> SendFromCallerDefaultWalletAsync(string operation, string token, decimal amount,
        Func<Task<OASISResult<IProviderWallet>>> loadSender, Func<Task<OASISResult<IProviderWallet>>> loadReceiver)
    {
        string errorMessage = $"Error in {operation} method in AvalancheOASIS. Reason: ";
        if (!string.IsNullOrWhiteSpace(token) && !string.Equals(token, "AVAX", StringComparison.OrdinalIgnoreCase))
        {
            var refused = new OASISResult<ITransactionResponse>();
            OASISErrorHandling.HandleError(ref refused, string.Concat(errorMessage, $"Only native AVAX can be sent by avatar, not {token}. Nothing was submitted."));
            refused.ErrorCode = "WALLET_SEND_REQUEST_INVALID";
            return refused;
        }

        var senderWallet = await loadSender();
        if (senderWallet.IsError)
            return SendRefused(errorMessage, senderWallet);
        var receiver = await loadReceiver();
        if (receiver.IsError)
            return SendRefused(errorMessage, receiver);

        var result = await SendAvalancheTransaction(senderWallet.Result.PrivateKey, receiver.Result.WalletAddress, amount);
        if (result.IsError)
            OASISErrorHandling.HandleError(ref result, string.Concat(errorMessage, result.Message), result.Exception);
        return result;
    }

    private static OASISResult<ITransactionResponse> SendRefused(string errorMessage, OASISResult<IProviderWallet> lookup)
    {
        var refused = new OASISResult<ITransactionResponse>();
        OASISErrorHandling.HandleError(ref refused, string.Concat(errorMessage, lookup.Message), lookup.Exception);
        refused.ErrorCode = lookup.ErrorCode;
        return refused;
    }
}
