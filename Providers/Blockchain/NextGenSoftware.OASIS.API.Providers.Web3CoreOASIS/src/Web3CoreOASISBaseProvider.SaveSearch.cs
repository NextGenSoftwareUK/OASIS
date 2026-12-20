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

using NextGenSoftware.OASIS.Providers.Shared.KeyValueStorage;
using NextGenSoftware.OASIS.Providers.Shared.Evm;

public partial class Web3CoreOASISBaseProvider
{
    public override OASISResult<IAvatar> SaveAvatar(IAvatar avatar)
        => SaveAvatarAsync(avatar).GetAwaiter().GetResult();

    public override Task<OASISResult<IAvatar>> SaveAvatarAsync(IAvatar avatar)
        => SavePrivateProfileAsync<IAvatar>(avatar,"avatar",row=>OasisJson.Deserialize<Avatar>(OasisJson.Serialize(row)),
            (id,key,payload)=>SavePrivateProfileSnapshotAsync("avatar",id,key,payload));

    public override OASISResult<IAvatarDetail> SaveAvatarDetail(IAvatarDetail avatarDetail)
        => SaveAvatarDetailAsync(avatarDetail).GetAwaiter().GetResult();

    public override Task<OASISResult<IAvatarDetail>> SaveAvatarDetailAsync(IAvatarDetail avatarDetail)
        => SavePrivateProfileAsync<IAvatarDetail>(avatarDetail,"detail",row=>OasisJson.Deserialize<AvatarDetail>(OasisJson.Serialize(row)),
            (id,key,payload)=>SavePrivateProfileSnapshotAsync("detail",id,key,payload));

    private async Task<(TransactionReceipt Receipt,IHolonBase Record)> SavePrivateProfileSnapshotAsync(string kind,uint id,byte[] external,byte[] payload)
    {
        var createHistory=IsVersionControlEnabled;
        var incoming=new EntityOASIS {EntityId=id,ExternalId=external,Info=payload};
        IHolonBase desired=kind=="avatar" ? DecodePrivateEntity<Avatar>(kind,incoming):DecodePrivateEntity<AvatarDetail>(kind,incoming);
        IHolonBase committed=null;
        var receipt=await _web3CoreOASIS.UpsertPreparedAsync(kind,id,external,async previous=>{
            if(!IsPrivateRecordAbsent(previous)){
                IHolonBase stored=kind=="avatar" ? DecodePrivateRecord<Avatar>(kind,desired.Id,previous):DecodePrivateRecord<AvatarDetail>(kind,desired.Id,previous);
                if(!stored.IsActive)throw new StorageLifecycleConflictException("Normal Web3Core saves cannot overwrite a committed inactive profile; use an explicit lifecycle operation.");
            }
            if(kind=="avatar"){
                var staged=await StagePrivateHistoryAsync(kind,(Avatar)desired,previous,createHistory);committed=staged.Record;return staged.Info;
            }
            var detail=await StagePrivateHistoryAsync(kind,(AvatarDetail)desired,previous,createHistory);committed=detail.Record;return detail.Info;
        });
        return (receipt,committed);
    }

    private async Task<OASISResult<T>> SavePrivateProfileAsync<T>(T source,string kind,Func<T,T> clone,
        Func<uint,byte[],byte[],Task<(TransactionReceipt Receipt,IHolonBase Record)>> submit) where T:class,IHolonBase
    {
        var result=new OASISResult<T>();
        Guid acknowledged=Guid.Empty;string transaction=null;
        try
        {
            ArgumentNullException.ThrowIfNull(source);
            var publication=StoredRecordPublicationSnapshot<T>.Capture(source);
            var originalId=source.Id;
            var snapshot=clone(publication.Proposal);
            snapshot.Id=originalId==Guid.Empty ? Guid.NewGuid():originalId;
            snapshot.IsNewHolon=false;
            snapshot.ProviderUniqueStorageKey ??= new Dictionary<ProviderType,string>();
            snapshot.ProviderUniqueStorageKey[ProviderType.Value]=snapshot.Id.ToString();
            var payload=Encoding.UTF8.GetBytes(EncodePrivateRecord(kind,snapshot));
            if(_web3CoreOASIS==null) throw new InvalidOperationException(Web3CoreOASISBaseProviderHelper.ProviderNotActivatedError);
            publication.ValidateUnchanged();
            var committed=await submit((uint)HashUtility.GetNumericHash(snapshot.Id.ToString()),PrivateExternalId(snapshot.Id),payload);
            acknowledged=snapshot.Id;transaction=committed.Receipt.TransactionHash;
            publication.ValidateUnchanged();
            source.Id=snapshot.Id;
            source.ProviderUniqueStorageKey ??= new Dictionary<ProviderType,string>();
            source.ProviderUniqueStorageKey[ProviderType.Value]=snapshot.Id.ToString();source.IsNewHolon=false;
            source.Version=committed.Record.Version;source.VersionId=committed.Record.VersionId;source.PreviousVersionId=committed.Record.PreviousVersionId;
            result.Result=source;result.IsSaved=true;result.SavedCount=1;
        }
        catch(Exception cause)
        {
            var error=acknowledged==Guid.Empty ? cause:new Web3PartialMutationException(new[] {acknowledged},new[] {transaction},cause);
            OASISErrorHandling.HandleError(ref result,error.Message,error);
            if(cause is StorageLifecycleConflictException) result.ErrorCode=StorageLifecycleConflictException.ErrorCode;
        }
        return result;
    }

    public override OASISResult<IHolon> SaveHolon(IHolon holon,bool saveChildren=true,bool recursive=true,int maxChildDepth=0,bool continueOnError=true,bool saveChildrenOnProvider=false)
        =>SaveHolonAsync(holon,saveChildren,recursive,maxChildDepth,continueOnError,saveChildrenOnProvider).GetAwaiter().GetResult();

    protected virtual async Task<(TransactionReceipt Receipt,Holon Record)> SavePlannedPrivateHolonAsync(PlannedHolonWrite write,bool createHistory)
    {
        Holon committed=null;
        var receipt=await _web3CoreOASIS.UpsertPreparedAsync("holon",(uint)HashUtility.GetNumericHash(write.Snapshot.Id.ToString()),PrivateExternalId(write.Snapshot.Id),async previous=>{
            var staged=await StagePrivateHistoryAsync("holon",write.Snapshot,previous,createHistory,write);committed=staged.Record;return staged.Info;
        });
        return(receipt,committed);
    }

    public override async Task<OASISResult<IHolon>> SaveHolonAsync(IHolon holon,bool saveChildren=true,bool recursive=true,int maxChildDepth=0,bool continueOnError=true,bool saveChildrenOnProvider=false)
    {
        var batch=await SaveHolonsAsync(new[] {holon},saveChildren,recursive,maxChildDepth,0,continueOnError,saveChildrenOnProvider);
        var result=OASISResultHelper.CopyOASISResultOnlyWithNoInnerResult<IEnumerable<IHolon>,IHolon>(batch);
        if(!batch.IsError) result.Result=holon;
        return result;
    }

    public override OASISResult<IEnumerable<IHolon>> SaveHolons(IEnumerable<IHolon> holons,bool saveChildren=true,bool recursive=true,int maxChildDepth=0,int curentChildDepth=0,bool continueOnError=true,bool saveChildrenOnProvider=false)
        =>SaveHolonsAsync(holons,saveChildren,recursive,maxChildDepth,curentChildDepth,continueOnError,saveChildrenOnProvider).GetAwaiter().GetResult();

    public override async Task<OASISResult<IEnumerable<IHolon>>> SaveHolonsAsync(IEnumerable<IHolon> holons,bool saveChildren=true,bool recursive=true,int maxChildDepth=0,int curentChildDepth=0,bool continueOnError=true,bool saveChildrenOnProvider=false)
    {
        var result=new OASISResult<IEnumerable<IHolon>>();
        var acknowledged=new List<IHolon>();var transactions=new List<string>();
        try
        {
            var plan=PlanWeb3Graph(holons,saveChildren,recursive,maxChildDepth,curentChildDepth);
            var createHistory=IsVersionControlEnabled;
            // Freeze and encrypt the entire selected graph before any native write.
            var writes=plan.Nodes.Select(node=>
            {
                node.Snapshot.IsNewHolon=false;
                node.Snapshot.ProviderUniqueStorageKey ??= new Dictionary<ProviderType,string>();
                node.Snapshot.ProviderUniqueStorageKey[ProviderType.Value]=node.Snapshot.Id.ToString();
                _=EncodePrivateRecord("holon",node.Snapshot);
                return node;
            }).ToList();
            if(_web3CoreOASIS==null) throw new InvalidOperationException(Web3CoreOASISBaseProviderHelper.ProviderNotActivatedError);
            foreach(var node in writes)
            {
                node.Publication.ValidateUnchanged();
                var (receipt,committed)=await SavePlannedPrivateHolonAsync(node.Write,createHistory);
                acknowledged.Add(committed);transactions.Add(receipt.TransactionHash);
                node.Publication.ValidateUnchanged();
                node.Source.Id=node.Snapshot.Id;node.Source.ParentHolonId=node.Snapshot.ParentHolonId;
                node.Source.ProviderUniqueStorageKey ??= new Dictionary<ProviderType,string>();
                node.Source.ProviderUniqueStorageKey[ProviderType.Value]=node.Snapshot.Id.ToString();node.Source.IsNewHolon=false;
                node.Source.Version=committed.Version;node.Source.VersionId=committed.VersionId;node.Source.PreviousVersionId=committed.PreviousVersionId;
                if(node.Source is Holon source)source.ChildRoleManifestJson=committed.ChildRoleManifestJson;
            }
            result.Result=plan.Roots;result.IsSaved=true;result.SavedCount=acknowledged.Count;
        }
        catch(Exception cause)
        {
            var error=acknowledged.Count>0 ? new Web3PartialMutationException(acknowledged.Select(row=>row.Id),transactions,cause):cause;
            result.Result=acknowledged;result.IsSaved=false;OASISErrorHandling.HandleError(ref result,error.Message,error);
        }
        return result;
    }

    public override OASISResult<ISearchResults> Search(ISearchParams searchParams, bool loadChildren = true, bool recursive = true, int maxChildDepth = 0, bool continueOnError = true, int version = 0)
    {
        return SearchAsync(searchParams, loadChildren, recursive, maxChildDepth, continueOnError, version).GetAwaiter().GetResult();
    }

        public override async Task<OASISResult<ISearchResults>> SearchAsync(ISearchParams searchParams, bool loadChildren = true, bool recursive = true, int maxChildDepth = 0, bool continueOnError = true, int version = 0)
    {
        var search=searchParams;
        var children=loadChildren;
        var maxDepth=maxChildDepth;
        var result=new OASISResult<ISearchResults>();
        try {
            StoredRecordSearch.Validate(search,version,maxDepth,supportsHistory:true);
            search=NextGenSoftware.OASIS.API.Core.Serialization.StoredRecordJson.Project<SearchParams>(search);
            StoredRecordSearch.Validate(search,version,maxDepth,supportsHistory:true);
            var groups=search.SearchGroups ?? new List<ISearchGroupBase>();
            var wantsAvatars=groups.Count==0 || groups.Any(group=>group.SearchAvatars || !group.SearchHolons);
            var wantsHolons=groups.Count==0 || groups.Any(group=>group.SearchHolons || !group.SearchAvatars);
            var avatars=new List<IAvatar>();var holons=new List<IHolon>();
            if(wantsAvatars) {
                var loaded=await LoadAllAvatarsAsync(version);
                if(loaded.IsError) return OASISResultHelper.CopyOASISResultOnlyWithNoInnerResult<IEnumerable<IAvatar>,ISearchResults>(loaded);
                avatars=loaded.Result.ToList();
            }
            if(wantsHolons || search.ParentId!=Guid.Empty) {
                var loaded=await LoadAllHolonsAsync(HolonType.All,children,recursive,maxDepth,0,continueOnError,true,version);
                if(loaded.IsError) return OASISResultHelper.CopyOASISResultOnlyWithNoInnerResult<IEnumerable<IHolon>,ISearchResults>(loaded);
                holons=loaded.Result.ToList();
            }
            var found=new SearchResults();
            found.SearchResultAvatars.AddRange(avatars.Where(row=>StoredRecordSearch.Matches(row,true,search,holons)));
            if(wantsHolons) found.SearchResultHolons.AddRange(holons.Where(row=>StoredRecordSearch.Matches(row,false,search,holons)));
            found.NumberOfResults=found.SearchResultAvatars.Count+found.SearchResultHolons.Count;
            result.Result=found;result.IsLoaded=true;result.LoadedCount=found.NumberOfResults;
        }
        catch(Exception cause) {OASISErrorHandling.HandleError(ref result,cause.Message,cause);}
        return result;
    }

    public OASISResult<ITransactionResponse> SendTransaction(string fromWalletAddress, string toWalletAddress, decimal amount, string memoText)
    {
        return SendTransactionAsync(fromWalletAddress, toWalletAddress, amount, memoText).Result;
    }

    public async Task<OASISResult<ITransactionResponse>> SendTransactionAsync(string fromWalletAddress, string toWalletAddress, decimal amount, string memoText)
    {
        OASISResult<ITransactionResponse> result = new();
        string errorMessage = "Error in SendTransactionAsync method in Web3CoreOASIS sending transaction. Reason: ";

        // This overload carries no key for fromWalletAddress, and the configured key never signs on another wallet's
        // behalf, so it cannot send. Use SendTokenAsync with the owner's key, or a send by avatar.
        OASISErrorHandling.HandleError(ref result, string.Concat(errorMessage,
            $"A send from {fromWalletAddress} needs that wallet's own key. Nothing was submitted."));
        result.ErrorCode = Web3CoreOASISBaseProviderHelper.OwnerKeyRequiredErrorCode;
        return await Task.FromResult(result);
    }

    public OASISResult<ITransactionResponse> SendTransactionByDefaultWallet(Guid fromAvatarId, Guid toAvatarId, decimal amount)
        => SendTransactionByDefaultWalletAsync(fromAvatarId, toAvatarId, amount).Result;

    public Task<OASISResult<ITransactionResponse>> SendTransactionByDefaultWalletAsync(Guid fromAvatarId, Guid toAvatarId, decimal amount)
        => SendFromCallerDefaultWalletAsync("SendTransactionByDefaultWalletAsync", null, amount,
            chain => WalletManager.Instance.LoadCallerSigningDefaultWalletAsync(fromAvatarId, chain),
            async chain => WalletManager.RequireDefaultWallet(await WalletManager.Instance.GetAvatarDefaultWalletByIdAsync(toAvatarId, chain), toAvatarId.ToString(), chain));

    public OASISResult<ITransactionResponse> SendTransactionByEmail(string fromAvatarEmail, string toAvatarEmail, decimal amount)
        => SendTransactionByEmailAsync(fromAvatarEmail, toAvatarEmail, amount).Result;

    public OASISResult<ITransactionResponse> SendTransactionByEmail(string fromAvatarEmail, string toAvatarEmail, decimal amount, string token)
        => SendTransactionByEmailAsync(fromAvatarEmail, toAvatarEmail, amount, token).Result;

    public Task<OASISResult<ITransactionResponse>> SendTransactionByEmailAsync(string fromAvatarEmail, string toAvatarEmail, decimal amount)
        => SendTransactionByEmailAsync(fromAvatarEmail, toAvatarEmail, amount, null);

    public Task<OASISResult<ITransactionResponse>> SendTransactionByEmailAsync(string fromAvatarEmail, string toAvatarEmail, decimal amount, string token)
        => SendFromCallerDefaultWalletAsync("SendTransactionByEmailAsync", token, amount,
            chain => WalletManager.Instance.LoadCallerSigningDefaultWalletByEmailAsync(fromAvatarEmail, chain),
            async chain => WalletManager.RequireDefaultWallet(await WalletManager.Instance.GetAvatarDefaultWalletByEmailAsync(toAvatarEmail, chain), toAvatarEmail, chain));

    public OASISResult<ITransactionResponse> SendTransactionById(Guid fromAvatarId, Guid toAvatarId, decimal amount)
        => SendTransactionByIdAsync(fromAvatarId, toAvatarId, amount).Result;

    public OASISResult<ITransactionResponse> SendTransactionById(Guid fromAvatarId, Guid toAvatarId, decimal amount, string token)
        => SendTransactionByIdAsync(fromAvatarId, toAvatarId, amount, token).Result;

    public Task<OASISResult<ITransactionResponse>> SendTransactionByIdAsync(Guid fromAvatarId, Guid toAvatarId, decimal amount)
        => SendTransactionByIdAsync(fromAvatarId, toAvatarId, amount, null);

    public Task<OASISResult<ITransactionResponse>> SendTransactionByIdAsync(Guid fromAvatarId, Guid toAvatarId, decimal amount, string token)
        => SendFromCallerDefaultWalletAsync("SendTransactionByIdAsync", token, amount,
            chain => WalletManager.Instance.LoadCallerSigningDefaultWalletAsync(fromAvatarId, chain),
            async chain => WalletManager.RequireDefaultWallet(await WalletManager.Instance.GetAvatarDefaultWalletByIdAsync(toAvatarId, chain), toAvatarId.ToString(), chain));

    public OASISResult<ITransactionResponse> SendTransactionByUsername(string fromAvatarUsername, string toAvatarUsername, decimal amount)
        => SendTransactionByUsernameAsync(fromAvatarUsername, toAvatarUsername, amount).Result;

    public OASISResult<ITransactionResponse> SendTransactionByUsername(string fromAvatarUsername, string toAvatarUsername, decimal amount, string token)
        => SendTransactionByUsernameAsync(fromAvatarUsername, toAvatarUsername, amount, token).Result;

    public Task<OASISResult<ITransactionResponse>> SendTransactionByUsernameAsync(string fromAvatarUsername, string toAvatarUsername, decimal amount)
        => SendTransactionByUsernameAsync(fromAvatarUsername, toAvatarUsername, amount, null);

    public Task<OASISResult<ITransactionResponse>> SendTransactionByUsernameAsync(string fromAvatarUsername, string toAvatarUsername, decimal amount, string token)
        => SendFromCallerDefaultWalletAsync("SendTransactionByUsernameAsync", token, amount,
            chain => WalletManager.Instance.LoadCallerSigningDefaultWalletByUsernameAsync(fromAvatarUsername, chain),
            async chain => WalletManager.RequireDefaultWallet(await WalletManager.Instance.GetAvatarDefaultWalletByUsernameAsync(toAvatarUsername, false, false, false, chain), toAvatarUsername, chain));

    // A send by avatar is signed with the sender's own decrypted default wallet on this chain. The caller check runs
    // before anything is loaded: no wallet is decrypted unless the sender is the authenticated caller. The receiver is
    // paid at its default wallet's address. Without a token the native coin is sent; with one, that ERC-20 is transferred
    // from the sender's wallet address, which must match the signing key.
    private async Task<OASISResult<ITransactionResponse>> SendFromCallerDefaultWalletAsync(string operation, string token, decimal amount,
        Func<Core.Enums.ProviderType, Task<OASISResult<IProviderWallet>>> loadSender,
        Func<Core.Enums.ProviderType, Task<OASISResult<IProviderWallet>>> loadReceiver)
    {
        OASISResult<ITransactionResponse> result = new();
        string errorMessage = $"Error in {operation} method in Web3CoreOASIS sending transaction. Reason: ";

        if (amount <= 0)
        {
            OASISErrorHandling.HandleError(ref result, Web3CoreOASISBaseProviderHelper.InvalidAmountError);
            return result;
        }

        if (_web3CoreOASIS is null)
        {
            OASISErrorHandling.HandleError(ref result, Web3CoreOASISBaseProviderHelper.ProviderNotActivatedError);
            return result;
        }

        var chain = this.ProviderType.Value;
        var sender = await loadSender(chain);
        if (sender.IsError)
            return SendRefused(errorMessage, sender);
        var receiver = await loadReceiver(chain);
        if (receiver.IsError)
            return SendRefused(errorMessage, receiver);

        result = string.IsNullOrWhiteSpace(token)
            ? await SendTransactionBaseAsync(sender.Result.PrivateKey, receiver.Result.WalletAddress, amount)
            : await SendTokenAsync(new SendWeb3TokenRequest
            {
                FromWalletAddress = sender.Result.WalletAddress,
                FromWalletPrivateKey = sender.Result.PrivateKey,
                ToWalletAddress = receiver.Result.WalletAddress,
                FromTokenAddress = token,
                Amount = amount
            });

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

    private async Task<OASISResult<ITransactionResponse>> SendTransactionBaseAsync(string senderAccountPrivateKey, string receiverAccountAddress, decimal amount)
    {
        OASISResult<ITransactionResponse> result = new();
        string errorMessage = "Error in SendTransactionBaseAsync method in Web3CoreOASIS sending transaction. Reason: ";

        if (amount <= 0)
        {
            OASISErrorHandling.HandleError(
                ref result, Web3CoreOASISBaseProviderHelper.InvalidAmountError);
            return result;
        }

        if (_web3CoreOASIS is null)
        {
            OASISErrorHandling.HandleError(
                ref result, Web3CoreOASISBaseProviderHelper.ProviderNotActivatedError);
            return result;
        }

        if (string.IsNullOrWhiteSpace(senderAccountPrivateKey))
            return EvmOwnerSignedOperations.Refused<ITransactionResponse>(Web3CoreOASISBaseProviderHelper.OwnerKeyRequiredErrorCode,
                string.Concat(errorMessage, "The sender's own key is required to sign this transaction."));

        try
        {
            // The sender's key signs on this provider's chain (its chain id), and the receipt decides the outcome.
            Web3CoreOASIS web3CoreInstance = _web3CoreOASIS.ForContractTransaction(senderAccountPrivateKey, _contractAddress, Web3CoreOASISBaseProviderHelper.Abi);
            TransactionReceipt receipt = await web3CoreInstance.SendTransactionAsync(receiverAccountAddress, amount);
            return EvmOwnerSignedOperations.ReceiptOutcome(receipt, "Transaction sent successfully.", errorMessage);
        }
        catch (Exception ex)
        {
            OASISErrorHandling.HandleError(ref result, string.Concat(errorMessage, ex.Message), ex);
        }

        return result;
    }

}
