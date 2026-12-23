using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using Azure;
using NextGenSoftware.OASIS.API.Core.Enums;
using NextGenSoftware.OASIS.API.Core.Helpers;
using NextGenSoftware.OASIS.API.Core.Holons;
using NextGenSoftware.OASIS.API.Core.Interfaces;
using NextGenSoftware.OASIS.Common;
using NextGenSoftware.OASIS.Providers.Shared.KeyValueStorage;

namespace NextGenSoftware.OASIS.API.Providers.AzureStorageOASIS;

public partial class AzureStorageOASIS
{
    private static async Task<T> ObserveBlobMutationAsync<T>(Func<Task<T>> operation,Azure.Storage.Blobs.BlobClient blob)
    {
        try {return await operation();}
        catch(RequestFailedException cause) when(cause.Status==412 || cause.Status==409 && cause.ErrorCode=="BlobAlreadyExists") {throw;}
        catch(Exception cause) {throw new AzureBlobMutationReconciliationException(blob.BlobContainerName,blob.Name,cause);}
    }
    private async Task<OASISResult<bool>> DeleteSelectedAvatarAsync(Task<OASISResult<IAvatar>> lookup,bool softDelete,Func<IAvatar,bool> selectedIdentity)
    {
        var loaded=await lookup;
        if(loaded.IsError) return OASISResultHelper.CopyOASISResultOnlyWithNoInnerResult<IAvatar,bool>(loaded);
        if(loaded.Result==null) return new OASISResult<bool> {IsError=true,ErrorCode=OASISResultErrorCodes.RecordNotFound,Message="No avatar matches deletion selector."};
        return await ApplyAvatarLifecycleAsync(loaded.Result.Id,softDelete,selectedIdentity:selectedIdentity);
    }

    private async Task<OASISResult<IAvatar>> ReadSelectedAvatarAsync(string selector,bool email,int version,bool includeDeleted=false)
        => await ReadSelectedAvatarAsync(selector,row=>string.Equals(email ? row.Email:row.Username,selector,StringComparison.OrdinalIgnoreCase),version,includeDeleted);

    private Task<OASISResult<IAvatar>> ReadSelectedAvatarAsync(string selector,Func<IAvatar,bool> predicate,int version,bool includeDeleted=false)
        => ReadSelectedAvatarAsync(selector,avatars=>
        {
            var matches=avatars.Where(predicate).Take(2).ToList();
            if(matches.Count>1) throw new StorageIdentityAmbiguousException();
            return matches.Count==1
                ? new OASISResult<IAvatar> {Result=matches[0],IsLoaded=true,LoadedCount=1}
                : new OASISResult<IAvatar> {IsError=true,ErrorCode=OASISResultErrorCodes.RecordNotFound,Message="No Azure avatar matches selector."};
        },version,includeDeleted);

    private async Task<OASISResult<IAvatar>> ReadSelectedAvatarAsync(string selector,Func<IEnumerable<IAvatar>,OASISResult<IAvatar>> select,int version,bool includeDeleted=false)
    {
        var result=new OASISResult<IAvatar>();
        try {
            ValidateDetailVersion(version);
            if(string.IsNullOrWhiteSpace(selector)) throw new ArgumentException("A nonblank avatar selector is required.");
            var loaded=await ReadAvatarCollectionAsync(version,includeDeleted);
            if(loaded.IsError) return OASISResultHelper.CopyOASISResultOnlyWithNoInnerResult<IEnumerable<IAvatar>,IAvatar>(loaded);
            if(loaded.Result==null) throw new InvalidDataException("Azure avatar selector returned no collection.");
            return select(loaded.Result);
        }
        catch(Exception cause) {
            OASISErrorHandling.HandleError(ref result,cause.Message,cause);
            if(cause is StorageIdentityAmbiguousException) result.ErrorCode=OASISResultErrorCodes.AmbiguousIdentity;
            if(cause is ArgumentException || cause is NotSupportedException) result.ErrorCode="HYPERDRIVE_PAYLOAD_INVALID";
        }
        return result;
    }

    private static void ValidateDetailVersion(int version)
    {
        if(version<0) throw new ArgumentOutOfRangeException(nameof(version),"Version must be zero (latest) or a positive historical version.");
    }

    private static AvatarDetail DecodeDetail(string json,string key)
    {
        var detail=Deserialise<AvatarDetail>(json) ?? throw new InvalidDataException("Azure detail record is null.");
        if(detail.Id==Guid.Empty || detail.Id.ToString()!=key) throw new InvalidDataException("Azure detail identity does not match blob key.");
        detail.ProviderUniqueStorageKey ??= new Dictionary<ProviderType,string>();
        detail.ProviderUniqueStorageKey[Core.Enums.ProviderType.AzureStorageOASIS]=key;
        return detail;
    }

    private async Task<OASISResult<IAvatarDetail>> ReadDetailAsync(Guid id,int version)
    {
        var result=new OASISResult<IAvatarDetail>();
        try {
            ValidateDetailVersion(version);
            if(id==Guid.Empty) throw new ArgumentException("A nonempty avatar identity is required.");
            var key=id.ToString();
            var json=await ReadBlobAsync(_serviceClient.GetBlobContainerClient(_detailContainer).GetBlobClient(key));
            DecodeDetail(json,key);
            var detail=await ReadBlobHistoryAsync<AvatarDetail>(json,version);
            if(detail==null) {result.IsError=true;result.ErrorCode=OASISResultErrorCodes.RecordNotFound;result.Message="Azure detail version not found.";return result;}
            detail=DecodeDetail(Serialise(detail),key);
            if(detail.IsDeleted) {result.IsError=true;result.ErrorCode=OASISResultErrorCodes.RecordNotFound;result.Message="Azure detail is deleted.";}
            else {result.Result=detail;result.IsLoaded=true;result.LoadedCount=1;}
        }
        catch(RequestFailedException cause) when(cause.Status==404 && cause.ErrorCode=="BlobNotFound") {
            result.IsError=true;result.ErrorCode=OASISResultErrorCodes.RecordNotFound;result.Message="Azure detail not found.";
        }
        catch(Exception cause) {OASISErrorHandling.HandleError(ref result,cause.Message,cause);}
        return result;
    }

    private async Task<OASISResult<IEnumerable<IAvatarDetail>>> ReadAllDetailsAsync(int version,bool includeDeleted=false)
    {
        var result=new OASISResult<IEnumerable<IAvatarDetail>>();
        try {
            ValidateDetailVersion(version);
            var details=new List<IAvatarDetail>();
            var container=_serviceClient.GetBlobContainerClient(_detailContainer);
            await foreach(var blob in container.GetBlobsAsync()) {
                var json=await ReadBlobAsync(container.GetBlobClient(blob.Name));
                DecodeDetail(json,blob.Name);
                var detail=await ReadBlobHistoryAsync<AvatarDetail>(json,version);
                if(detail==null) continue;
                detail=DecodeDetail(Serialise(detail),blob.Name);
                if(includeDeleted||!detail.IsDeleted) details.Add(detail);
            }
            result.Result=details;result.IsLoaded=true;result.LoadedCount=details.Count;
        }
        catch(Exception cause) {OASISErrorHandling.HandleError(ref result,cause.Message,cause);}
        return result;
    }

    private async Task<OASISResult<IAvatarDetail>> ReadSelectedDetailAsync(string selector,bool email,int version,bool includeDeleted=false)
    {
        var result=new OASISResult<IAvatarDetail>();
        try {
            ValidateDetailVersion(version);
            if(string.IsNullOrWhiteSpace(selector)) throw new ArgumentException("A nonblank avatar selector is required.");
            var loaded=await ReadAllDetailsAsync(version,includeDeleted);
            if(loaded.IsError) return OASISResultHelper.CopyOASISResultOnlyWithNoInnerResult<IEnumerable<IAvatarDetail>,IAvatarDetail>(loaded);
            var matches=loaded.Result.Where(row=>string.Equals(email ? row.Email:row.Username,selector,StringComparison.OrdinalIgnoreCase)).Take(2).ToList();
            if(matches.Count>1) throw new StorageIdentityAmbiguousException();
            if(matches.Count==0) {result.IsError=true;result.ErrorCode=OASISResultErrorCodes.RecordNotFound;result.Message="No Azure detail matches selector.";}
            else {result.Result=matches[0];result.IsLoaded=true;result.LoadedCount=1;}
        }
        catch(Exception cause) {
            OASISErrorHandling.HandleError(ref result,cause.Message,cause);
            if(cause is StorageIdentityAmbiguousException) result.ErrorCode=OASISResultErrorCodes.AmbiguousIdentity;
        }
        return result;
    }

    private async Task<OASISResult<IAvatarDetail>> WriteDetailAsync(IAvatarDetail detail)
    {
        var result=new OASISResult<IAvatarDetail>();
        try {
            ArgumentNullException.ThrowIfNull(detail);
            var source=detail;
            var publication=StoredRecordPublicationSnapshot<AvatarDetail>.Capture(source);
            detail=publication.Proposal;
            if(detail.Id==Guid.Empty) detail.Id=Guid.NewGuid();
            var key=detail.Id.ToString();
            detail.ProviderUniqueStorageKey ??= new Dictionary<ProviderType,string>();
            detail.ProviderUniqueStorageKey[Core.Enums.ProviderType.AzureStorageOASIS]=key;
            var blob=_serviceClient.GetBlobContainerClient(_detailContainer).GetBlobClient(key);
            var committed=await WriteVersionedBlobAsync(blob,(AvatarDetail)detail,IsVersionControlEnabled,publication.ValidateUnchanged);
            source.Id=detail.Id;
            PublishBlobVersion(source,committed);
            source.ProviderUniqueStorageKey ??= new Dictionary<ProviderType,string>();
            source.ProviderUniqueStorageKey[Core.Enums.ProviderType.AzureStorageOASIS]=key;
            result.Result=source;result.IsSaved=true;result.SavedCount=1;
        }
        catch(Exception cause) {HandleBlobSaveError(ref result,cause);}
        return result;
    }
}
