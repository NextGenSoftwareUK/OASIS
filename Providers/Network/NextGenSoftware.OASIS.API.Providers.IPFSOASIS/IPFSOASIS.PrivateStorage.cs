using System;
using System.Security.Cryptography;
using System.Collections.Generic;
using System.Linq;
using System.IO;
using System.Threading.Tasks;
using System.Threading;
using Newtonsoft.Json;
using NextGenSoftware.OASIS.API.Core.Interfaces;
using NextGenSoftware.OASIS.Common;
using NextGenSoftware.OASIS.Providers.Shared.KeyValueStorage;

namespace NextGenSoftware.OASIS.API.Providers.IPFSOASIS;

public partial class IPFSOASIS
{
    private static async Task<OASISResult<T>> SavePrivateResultAsync<T>(Func<Task<T>> publish) where T:class,IHolonBase
    {
        var result=new OASISResult<T>();
        try
        {
            // The publication owner returns only after blob, private catalogue
            // and durable DNA pointer acknowledgement. Never acknowledge earlier.
            var saved=await publish();
            if(saved==null)throw new InvalidDataException("IPFS record publication returned no entity.");
            result.Result=saved;result.IsSaved=true;result.SavedCount=1;
        }
        catch(Exception cause){OASISErrorHandling.HandleError(ref result,"IPFS private record save failed.",cause);}
        return result;
    }

    private static void MarkIpfsLoaded<T>(OASISResult<T> result,int returnedRoots=1)
    {
        result.IsLoaded=true;
        result.LoadedCount=returnedRoots;
    }

    private const string PrivateIndexContext="oasis/ipfs/private-index/v1";
    private Func<byte[]> _storageKeyResolver=null;

    private EncryptedRecordCodec OpenPrivateCodec()
    {
        var key=_storageKeyResolver != null ? _storageKeyResolver()
            :PersistedPrivateKeyValueBackend.ResolveEnvironmentKey("OASIS_IPFS_STORAGE_ENCRYPTION_KEY");
        try {return new EncryptedRecordCodec(key,compress:true);}
        finally {if(key != null) CryptographicOperations.ZeroMemory(key);}
    }

    private string ProtectIndex(string json)
    {
        using var codec=OpenPrivateCodec();
        return codec.Encrypt(PrivateIndexContext,json);
    }

    private string UnprotectIndex(string envelope, CancellationToken cancellationToken = default)
    {
        using var codec=OpenPrivateCodec();
        return DecryptStoredPayload(codec,PrivateIndexContext,envelope,cancellationToken);
    }

    private static string RecordContext(string kind,Guid id)
    {
        if(id==Guid.Empty || kind is not ("avatar" or "avatar-detail" or "holon"))
            throw new ArgumentException("A canonical IPFS record kind and nonempty identity are required.");
        return "oasis/ipfs/private-record/v1/"+kind+"/"+id.ToString("D");
    }

    private string ProtectRecord(string kind,Guid id,string json)
    {
        var context=RecordContext(kind,id);
        // Refused here rather than stored and then found unreadable by query and replica reads.
        const string tooLarge="The IPFS record exceeds the native query and replica read limit and was not saved.";
        if(System.Text.Encoding.UTF8.GetByteCount(json)>CqlMaximumEnvelopeBytes)throw new InvalidDataException(tooLarge);
        using var codec=OpenPrivateCodec();
        var envelope=codec.Encrypt(context,json);
        return envelope.Length>CqlMaximumEnvelopeBytes?throw new InvalidDataException(tooLarge):envelope;
    }

    private string UnprotectRecord(string kind,Guid id,string envelope,CancellationToken cancellationToken = default)
    {
        var context=RecordContext(kind,id);
        using var codec=OpenPrivateCodec();
        return DecryptStoredPayload(codec,context,envelope,cancellationToken);
    }

    private static string DecryptStoredPayload(EncryptedRecordCodec codec,string context,string envelope,CancellationToken cancellationToken = default)
    {
        try { return codec.Decrypt(context,envelope,cancellationToken); }
        catch(Exception cause) when(cause is CryptographicException or FormatException or System.Text.DecoderFallbackException)
        {
            throw new InvalidDataException("IPFS stored private payload is invalid or cannot be authenticated.",cause);
        }
    }

    private async Task<T> ReadPrivateRecordAsync<T>(string cid,string kind,Guid id) where T:class,IHolonBase
    {
        var envelope=await LoadStringToJson(cid);
        return DecodePrivateRecord<T>(cid,kind,id,envelope);
    }

    private T DecodePrivateRecord<T>(string cid,string kind,Guid id,string envelope,CancellationToken cancellationToken = default) where T:class,IHolonBase
    {
        var json=UnprotectRecord(kind,id,envelope,cancellationToken);
        var record=OasisJson.DeserializeStored<T>(json) ?? throw new InvalidDataException("IPFS private blob has no entity content.");
        if(record.Id!=id) throw new InvalidDataException("IPFS private blob identity disagrees with its authenticated index.");
        record.ProviderUniqueStorageKey ??= new Dictionary<Core.Enums.ProviderType,string>();
        record.ProviderUniqueStorageKey[Core.Enums.ProviderType.IPFSOASIS]=cid;
        return record;
    }

    private async Task<T> ReadPrivateVersionAsync<T>(string cid,string kind,Guid id,int version,Action<T> validateCurrent=null) where T:class,IHolonBase
    {
        var first=true;
        return await TraversePrivateVersionsAsync(cid,version,async key=>
        {
            try { _=(Ipfs.Cid)key; }
            catch(Exception cause) { throw new InvalidDataException("IPFS version chain contains an invalid CID.",cause); }
            var record=await ReadPrivateRecordAsync<T>(key,kind,id);
            if(first){validateCurrent?.Invoke(record);first=false;}
            return record;
        });
    }

    private static async Task<T> TraversePrivateVersionsAsync<T>(string cid,int version,Func<string,Task<T>> read) where T:class,IHolonBase
    {
        if(version<0) throw new ArgumentOutOfRangeException(nameof(version));
        var visited=new HashSet<string>(StringComparer.Ordinal);
        T newer=null;
        while(!string.IsNullOrWhiteSpace(cid))
        {
            if(!visited.Add(cid)) throw new InvalidDataException("IPFS version chain contains a CID cycle.");
            var record=await read(cid) ?? throw new InvalidDataException("IPFS version chain contains an empty record.");
            if(record.Version<0 || newer!=null && (record.Id!=newer.Id || record.Version>newer.Version))
                throw new InvalidDataException("IPFS version chain identity or version ordering is invalid.");
            if(version==0 || record.Version==version) return record;
            if(record.Version<version) return null;
            newer=record;
            if(record.PreviousVersionProviderUniqueStorageKey==null
                || !record.PreviousVersionProviderUniqueStorageKey.TryGetValue(Core.Enums.ProviderType.IPFSOASIS,out cid)) return null;
            if(string.IsNullOrWhiteSpace(cid)) throw new InvalidDataException("IPFS version chain has an empty previous CID.");
        }
        return null;
    }

    private async Task<List<T>> ReadIndexedCollectionAsync<T>(string kind,Func<HolonResume,bool> predicate,int version=0) where T:class,IHolonBase
    {
        if(version<0) throw new ArgumentOutOfRangeException(nameof(version));
        var lookup=await LoadLookupToJson();
        return await ReadIndexSnapshotAsync<T>(lookup,kind,predicate,version);
    }

    private async Task<(List<NextGenSoftware.OASIS.API.Core.Holons.Holon> Roots,List<NextGenSoftware.OASIS.API.Core.Holons.Holon> Graph)>
        ReadHolonProjectionSnapshotAsync(int version,bool loadChildren,bool fromProvider)
    {
        if(version<0) throw new ArgumentOutOfRangeException(nameof(version));
        var lookup=await LoadLookupToJson();
        var roots=await ReadIndexSnapshotAsync<NextGenSoftware.OASIS.API.Core.Holons.Holon>(lookup,"holon",row=>true,version);
        var graph=version!=0 && loadChildren && fromProvider
            ? await ReadIndexSnapshotAsync<NextGenSoftware.OASIS.API.Core.Holons.Holon>(lookup,"holon",row=>true,0):roots;
        return (roots,graph);
    }

    private async Task<OASISResult<IEnumerable<T>>> ReadPrivateCollectionResultAsync<T>(string kind,int version) where T:class,IHolonBase
    {
        var result=new OASISResult<IEnumerable<T>>();
        try {result.Result=await ReadIndexedCollectionAsync<T>(kind,row=>true,version);MarkIpfsLoaded(result,result.Result.Count());}
        catch(Exception cause)
        {
            OASISErrorHandling.HandleError(ref result,"IPFS collection read failed: "+cause.Message,cause);
            if(cause is StorageIdentityAmbiguousException) result.ErrorCode=OASISResultErrorCodes.AmbiguousIdentity;
        }
        return result;
    }

    private async Task<List<T>> ReadIndexSnapshotAsync<T>(IReadOnlyDictionary<string,HolonResume> lookup,
        string kind,Func<HolonResume,bool> predicate,int version=0) where T:class,IHolonBase
    {
        if(version<0) throw new ArgumentOutOfRangeException(nameof(version));
        var selected=lookup.Where(entry=>entry.Value?.RecordKind==kind && predicate(entry.Value)).ToList();
        if(selected.GroupBy(entry=>entry.Value.Id).Any(group=>group.Count()>1)) throw new StorageIdentityAmbiguousException();
        var records=new List<T>();
        foreach(var entry in selected)
        {
            var record=await ReadPrivateVersionAsync<T>(entry.Key,kind,entry.Value.Id,version);
            if(record!=null) records.Add(record);
        }
        return records;
    }
}
