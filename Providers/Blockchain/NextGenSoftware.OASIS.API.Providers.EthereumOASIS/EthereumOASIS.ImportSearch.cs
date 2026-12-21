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
        public override async Task<OASISResult<bool>> ImportAsync(IEnumerable<IHolon> holons)
        {
            var result = new OASISResult<bool>();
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

                var importedCount = 0;
                foreach (var holon in holons)
                {
                    var saveResult = await SaveHolonAsync(holon);
                    if (saveResult.IsError)
                    {
                        OASISErrorHandling.HandleError(ref result, $"Error importing holon {holon.Id}: {saveResult.Message}");
                        return result;
                    }
                    importedCount++;
                }

                result.Result = true;
                result.IsError = false;
                result.Message = $"Successfully imported {importedCount} holons to Ethereum";
            }
            catch (Exception ex)
            {
                OASISErrorHandling.HandleError(ref result, $"Error importing holons to Ethereum: {ex.Message}", ex);
            }
            return result;
        }

        public override OASISResult<bool> Import(IEnumerable<IHolon> holons)
        {
            return ImportAsync(holons).Result;
        }

        public override async Task<OASISResult<IEnumerable<IHolon>>> ExportAllDataForAvatarByIdAsync(Guid avatarId, int version = 0)
        {
            var result = new OASISResult<IEnumerable<IHolon>>();
            try
            {
                if(version<0)throw new ArgumentOutOfRangeException(nameof(version));
                if(avatarId==Guid.Empty)throw new ArgumentException("A nonempty export avatar identity is required.",nameof(avatarId));
                if (!IsProviderActivated)
                {
                    var activateResult = ActivateProvider();
                    if (activateResult.IsError)
                    {
                        OASISErrorHandling.HandleError(ref result, $"Failed to activate Ethereum provider: {activateResult.Message}");
                        return result;
                    }
                }

                // Export all holons for avatar from Ethereum
                var holonsResult = await LoadAllHolonsAsync(loadChildrenFromProvider:true,version:version);
                if (holonsResult.IsError)
                {
                    OASISErrorHandling.HandleError(ref result, $"Error loading holons for avatar: {holonsResult.Message}",holonsResult.Exception);
                    result.ErrorCode=holonsResult.ErrorCode;
                    return result;
                }

                result.Result = holonsResult.Result.Where(row=>row.CreatedByAvatarId==avatarId || row.ParentHolonId==avatarId).ToArray();
                result.IsLoaded=true;
                result.IsError = false;
                result.Message = $"Successfully exported {result.Result.Count()} holons for avatar from Ethereum";
            }
            catch (Exception ex)
            {
                OASISErrorHandling.HandleError(ref result, $"Error exporting data for avatar from Ethereum: {ex.Message}", ex);
            }
            return result;
        }

        public override OASISResult<IEnumerable<IHolon>> ExportAllDataForAvatarById(Guid avatarId, int version = 0)
        {
            return ExportAllDataForAvatarByIdAsync(avatarId, version).Result;
        }

        public override async Task<OASISResult<IEnumerable<IHolon>>> ExportAllDataForAvatarByUsernameAsync(string avatarUsername, int version = 0)
        {
            var result = new OASISResult<IEnumerable<IHolon>>();
            try
            {
                if(version<0)throw new ArgumentOutOfRangeException(nameof(version));
                if (!IsProviderActivated)
                {
                    var activateResult = ActivateProvider();
                    if (activateResult.IsError)
                    {
                        OASISErrorHandling.HandleError(ref result, $"Failed to activate Ethereum provider: {activateResult.Message}");
                        return result;
                    }
                }

                // Load avatar by username first
                var avatarResult = await LoadAvatarByUsernameAsync(avatarUsername);
                if (avatarResult.IsError)
                {
                    return OASISResultHelper.CopyOASISResultOnlyWithNoInnerResult<IAvatar,IEnumerable<IHolon>>(avatarResult);
                }

                if (avatarResult.Result != null)
                {
                    // Export all holons for this avatar
                    return await ExportAllDataForAvatarByIdAsync(avatarResult.Result.Id,version);
                }
                else
                {
                    OASISErrorHandling.HandleError(ref result, "Avatar not found by username");
                }
            }
            catch (Exception ex)
            {
                OASISErrorHandling.HandleError(ref result, $"Error exporting data for avatar by username from Ethereum: {ex.Message}", ex);
            }
            return result;
        }

        public override OASISResult<IEnumerable<IHolon>> ExportAllDataForAvatarByUsername(string avatarUsername, int version = 0)
        {
            return ExportAllDataForAvatarByUsernameAsync(avatarUsername, version).Result;
        }

        public override async Task<OASISResult<IEnumerable<IHolon>>> ExportAllDataForAvatarByEmailAsync(string avatarEmailAddress, int version = 0)
        {
            var result = new OASISResult<IEnumerable<IHolon>>();
            try
            {
                if(version<0)throw new ArgumentOutOfRangeException(nameof(version));
                if (!IsProviderActivated)
                {
                    var activateResult = ActivateProvider();
                    if (activateResult.IsError)
                    {
                        OASISErrorHandling.HandleError(ref result, $"Failed to activate Ethereum provider: {activateResult.Message}");
                        return result;
                    }
                }

                // Load avatar by email first
                var avatarResult = await LoadAvatarByEmailAsync(avatarEmailAddress);
                if (avatarResult.IsError)
                {
                    return OASISResultHelper.CopyOASISResultOnlyWithNoInnerResult<IAvatar,IEnumerable<IHolon>>(avatarResult);
                }

                if (avatarResult.Result != null)
                {
                    // Export all holons for this avatar
                    return await ExportAllDataForAvatarByIdAsync(avatarResult.Result.Id,version);
                }
                else
                {
                    OASISErrorHandling.HandleError(ref result, "Avatar not found by email");
                }
            }
            catch (Exception ex)
            {
                OASISErrorHandling.HandleError(ref result, $"Error exporting data for avatar by email from Ethereum: {ex.Message}", ex);
            }
            return result;
        }

        public override OASISResult<IEnumerable<IHolon>> ExportAllDataForAvatarByEmail(string avatarEmailAddress, int version = 0)
        {
            return ExportAllDataForAvatarByEmailAsync(avatarEmailAddress, version).Result;
        }

        public override async Task<OASISResult<IEnumerable<IHolon>>> ExportAllAsync(int version = 0)
        {
            return await LoadAllHolonsAsync(HolonType.All, true, true, 0, 0, true, true, version);
        }

        public override OASISResult<IEnumerable<IHolon>> ExportAll(int version = 0)
        {
            return ExportAllAsync(version).Result;
        }

        public override async Task<OASISResult<ISearchResults>> SearchAsync(ISearchParams searchParams, bool loadChildren = true, bool recursive = true, int maxChildDepth = 0, bool continueOnError = true, int version = 0)
        {
            var result=new OASISResult<ISearchResults>();
            try
            {
                NextGenSoftware.OASIS.Providers.Shared.KeyValueStorage.StoredRecordSearch.Validate(searchParams,version,maxChildDepth,supportsHistory:true);
                searchParams=Core.Serialization.StoredRecordJson.Project<SearchParams>(searchParams);
                NextGenSoftware.OASIS.Providers.Shared.KeyValueStorage.StoredRecordSearch.Validate(searchParams,version,maxChildDepth,supportsHistory:true);
                var groups=searchParams.SearchGroups ?? new List<ISearchGroupBase>();
                var wantsAvatars=groups.Count == 0 || groups.Any(group=>group.SearchAvatars || !group.SearchHolons);
                var wantsHolons=groups.Count == 0 || groups.Any(group=>group.SearchHolons || !group.SearchAvatars);
                var avatars=new List<IAvatar>();
                var holons=new List<IHolon>();
                if(wantsAvatars)
                {
                    var loaded=await LoadAllAvatarsAsync(version);
                    if(loaded.IsError)
                    {
                        OASISErrorHandling.HandleError(ref result,loaded.Message,loaded.Exception);
                        result.ErrorCode=loaded.ErrorCode; return result;
                    }
                    avatars=loaded.Result.ToList();
                }
                if(wantsHolons || searchParams.ParentId != Guid.Empty)
                {
                    var loaded=await LoadAllHolonsAsync(HolonType.All,loadChildren,recursive,maxChildDepth,0,continueOnError,true,version);
                    if(loaded.IsError)
                    {
                        OASISErrorHandling.HandleError(ref result,loaded.Message,loaded.Exception);
                        result.ErrorCode=loaded.ErrorCode; return result;
                    }
                    holons=loaded.Result.ToList();
                }
                var found=new SearchResults();
                found.SearchResultAvatars.AddRange(avatars.Where(row=>SearchRecordMatches(row,true,searchParams,holons)));
                if(wantsHolons) found.SearchResultHolons.AddRange(holons.Where(row=>SearchRecordMatches(row,false,searchParams,holons)));
                found.NumberOfResults=found.SearchResultAvatars.Count+found.SearchResultHolons.Count;
                result.Result=found; result.IsLoaded=true;
            }
            catch(Exception cause)
            {
                OASISErrorHandling.HandleError(ref result,$"Ethereum native search failed: {cause.Message}",cause);
            }
            return result;
        }

        public override OASISResult<ISearchResults> Search(ISearchParams searchParams, bool loadChildren = true, bool recursive = true, int maxChildDepth = 0, bool continueOnError = true, int version = 0)
        {
            return SearchAsync(searchParams, loadChildren, recursive, maxChildDepth, continueOnError, version).Result;
        }


        public OASISResult<ITransactionResponse> SendTransactionById(Guid fromAvatarId, Guid toAvatarId, decimal amount)
        {
            return SendTransactionByIdAsync(fromAvatarId, toAvatarId, amount).Result;
        }

        public Task<OASISResult<ITransactionResponse>> SendTransactionByIdAsync(Guid fromAvatarId, Guid toAvatarId, decimal amount)
            => SendFromCallerDefaultWalletAsync("SendTransactionByIdAsync", null, amount,
                () => WalletManager.LoadCallerSigningDefaultWalletAsync(fromAvatarId, Chain),
                async () => WalletManager.RequireDefaultWallet(await WalletManager.GetAvatarDefaultWalletByIdAsync(toAvatarId, Chain), toAvatarId.ToString(), Chain));

        public Task<OASISResult<ITransactionResponse>> SendTransactionByUsernameAsync(string fromAvatarUsername, string toAvatarUsername, decimal amount)
            => SendTransactionByUsernameInternalAsync(fromAvatarUsername, toAvatarUsername, amount, null);

        public OASISResult<ITransactionResponse> SendTransactionByUsername(string fromAvatarUsername, string toAvatarUsername, decimal amount)
        {
            return SendTransactionByUsernameAsync(fromAvatarUsername, toAvatarUsername, amount).Result;
        }

        public Task<OASISResult<ITransactionResponse>> SendTransactionByEmailAsync(string fromAvatarEmail, string toAvatarEmail, decimal amount)
            => SendTransactionByEmailInternalAsync(fromAvatarEmail, toAvatarEmail, amount, null);

        private static OASISResult<ITransactionResponse> SendRefused(string errorMessage, OASISResult<IProviderWallet> lookup)
        {
            var refused = new OASISResult<ITransactionResponse>();
            OASISErrorHandling.HandleError(ref refused, string.Concat(errorMessage, lookup.Message), lookup.Exception);
            refused.ErrorCode = lookup.ErrorCode;
            return refused;
        }

        public OASISResult<ITransactionResponse> SendTransactionByEmail(string fromAvatarEmail, string toAvatarEmail, decimal amount)
        {
            return SendTransactionByEmailAsync(fromAvatarEmail, toAvatarEmail, amount).Result;
        }

        public OASISResult<ITransactionResponse> SendTransactionByDefaultWallet(Guid fromAvatarId, Guid toAvatarId, decimal amount)
        {
            return SendTransactionByDefaultWalletAsync(fromAvatarId, toAvatarId, amount).Result;
        }

        public Task<OASISResult<ITransactionResponse>> SendTransactionByDefaultWalletAsync(Guid fromAvatarId, Guid toAvatarId, decimal amount)
            => SendFromCallerDefaultWalletAsync("SendTransactionByDefaultWalletAsync", null, amount,
                () => WalletManager.LoadCallerSigningDefaultWalletAsync(fromAvatarId, Chain),
                async () => WalletManager.RequireDefaultWallet(await WalletManager.GetAvatarDefaultWalletByIdAsync(toAvatarId, Chain), toAvatarId.ToString(), Chain));

        private const Core.Enums.ProviderType Chain = Core.Enums.ProviderType.EthereumOASIS;

        // A send by avatar is signed with the sender's own decrypted default Ethereum wallet. The caller check runs before
        // anything is loaded: no wallet is decrypted unless the sender is the authenticated caller. The receiver is paid at
        // its default wallet's address; with a token, that ERC-20 is transferred instead of ETH.
        private async Task<OASISResult<ITransactionResponse>> SendFromCallerDefaultWalletAsync(string operation, string token, decimal amount,
            Func<Task<OASISResult<IProviderWallet>>> loadSender, Func<Task<OASISResult<IProviderWallet>>> loadReceiver)
        {
            string errorMessage = $"Error in {operation} method in EthereumOASIS sending transaction. Reason: ";
            try
            {
                var sender = await loadSender();
                if (sender.IsError)
                    return SendRefused(errorMessage, sender);
                var receiver = await loadReceiver();
                if (receiver.IsError)
                    return SendRefused(errorMessage, receiver);

                var result = string.IsNullOrWhiteSpace(token)
                    ? await SendEthereumTransaction(sender.Result.PrivateKey, receiver.Result.WalletAddress, amount)
                    : await SendEthereumErc20Transaction(sender.Result.PrivateKey, token, receiver.Result.WalletAddress, amount);
                if (result.IsError)
                    OASISErrorHandling.HandleError(ref result, string.Concat(errorMessage, result.Message), result.Exception);
                return result;
            }
            catch (Exception ex)
            {
                var failed = new OASISResult<ITransactionResponse>();
                OASISErrorHandling.HandleError(ref failed, string.Concat(errorMessage, ex.Message), ex);
                return failed;
            }
        }

        public OASISResult<ITransactionResponse> SendTransaction(string fromWalletAddress, string toWalletAddress, decimal amount, string memoText)
        {
            return SendTransactionAsync(fromWalletAddress, toWalletAddress, amount, memoText).Result;
        }

        // This overload carries no key for fromWalletAddress, and the configured key never signs on another wallet's behalf,
        // so it cannot send. Use SendTokenAsync with the owner's key, or a send by avatar.
        public Task<OASISResult<ITransactionResponse>> SendTransactionAsync(string fromWalletAddress, string toWalletAddress, decimal amount, string memoText)
        {
            var result = new OASISResult<ITransactionResponse>();
            OASISErrorHandling.HandleError(ref result, $"Error in SendTransactionAsync method in EthereumOASIS sending transaction. Reason: A send from {fromWalletAddress} needs that wallet's own key. Nothing was submitted.");
            result.ErrorCode = OwnerKeyRequiredErrorCode;
            return Task.FromResult(result);
        }

        private async Task<OASISResult<ITransactionResponse>> SendEthereumTransaction(string senderAccountPrivateKey, string receiverAccountAddress, decimal amount)
        {
            var result = new OASISResult<ITransactionResponse>(new NextGenSoftware.OASIS.API.Core.Objects.Wallet.Responses.TransactionResponse());
            string errorMessage = "Error in SendEthereumTransaction method in EthereumOASIS sending transaction. Reason: ";
            try
            {
                if (string.IsNullOrWhiteSpace(senderAccountPrivateKey))
                {
                    OASISErrorHandling.HandleError(ref result, string.Concat(errorMessage, "The sender's key is required. Nothing was submitted."));
                    result.ErrorCode = OwnerKeyRequiredErrorCode;
                    return result;
                }

                // The sender's own account signs, bound to the configured chain.
                var senderEthAccount = new Account(senderAccountPrivateKey, ChainId);
                var web3Client = CreateWeb3WithAccount(senderEthAccount, HostURI);

                var receipt = await web3Client.Eth.GetEtherTransferService()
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

        public OASISResult<ITransactionResponse> SendTransactionById(Guid fromAvatarId, Guid toAvatarId, decimal amount, string token)
        {
            return SendTransactionByIdAsync(fromAvatarId, toAvatarId, amount, token).Result;
        }

        public Task<OASISResult<ITransactionResponse>> SendTransactionByIdAsync(Guid fromAvatarId, Guid toAvatarId, decimal amount, string token)
        {
            return SendTransactionByIdInternalAsync(fromAvatarId, toAvatarId, amount, token);
        }

        public Task<OASISResult<ITransactionResponse>> SendTransactionByUsernameAsync(string fromAvatarUsername, string toAvatarUsername, decimal amount, string token)
        {
            return SendTransactionByUsernameInternalAsync(fromAvatarUsername, toAvatarUsername, amount, token);
        }

        public OASISResult<ITransactionResponse> SendTransactionByUsername(string fromAvatarUsername, string toAvatarUsername, decimal amount, string token)
        {
            return SendTransactionByUsernameAsync(fromAvatarUsername, toAvatarUsername, amount, token).Result;
        }

        public Task<OASISResult<ITransactionResponse>> SendTransactionByEmailAsync(string fromAvatarEmail, string toAvatarEmail, decimal amount, string token)
        {
            return SendTransactionByEmailInternalAsync(fromAvatarEmail, toAvatarEmail, amount, token);
        }

        public OASISResult<ITransactionResponse> SendTransactionByEmail(string fromAvatarEmail, string toAvatarEmail, decimal amount, string token)
        {
            return SendTransactionByEmailAsync(fromAvatarEmail, toAvatarEmail, amount, token).Result;
        }

    }
}
