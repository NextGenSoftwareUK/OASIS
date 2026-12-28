using System;
using System.Collections.Generic;
using System.Linq;
using System.IO;
using System.Threading.Tasks;
using MongoDB.Bson;
using MongoDB.Bson.Serialization;
using MongoDB.Driver;
using NextGenSoftware.OASIS.API.Core.Interfaces;
using NextGenSoftware.OASIS.API.Core.Queries;
using NextGenSoftware.OASIS.API.Providers.MongoDBOASIS.Repositories;
using NextGenSoftware.OASIS.Common;
using NextGenSoftware.OASIS.Providers.Shared.KeyValueStorage;
using NativeHolon=NextGenSoftware.OASIS.API.Providers.MongoDBOASIS.Entities.Holon;
using Holon=NextGenSoftware.OASIS.API.Core.Holons.Holon;
using DataHelper=NextGenSoftware.OASIS.API.Providers.MongoDBOASIS.Helpers.DataHelper;

namespace NextGenSoftware.OASIS.API.Providers.MongoDBOASIS;

public partial class MongoDBOASIS
{
    private async Task<OASISResult<IHolon>> ReadHolonGraphAsync(Guid? id,string key,bool children,bool recursive,int depth,bool fromProvider,int version,bool synchronous)
    {
        var result=new OASISResult<IHolon>();
        try
        {
            if(id.HasValue ? id.Value==Guid.Empty : !ObjectId.TryParse(key,out _)) throw new ArgumentException("Valid Mongo holon identity is required.");
            if(depth<0 || version<0) throw new ArgumentOutOfRangeException(nameof(depth),"Depth and version cannot be negative.");
            IHolon root;List<IHolon> records;
            CosmicStorageIdentity concreteSource=null;
            if(_holonRepository is not HolonRepository concreteRepository)throw new InvalidOperationException("The captured native holon repository is unavailable.");
            if(version>0||children&&fromProvider)
            {
                var nativeFilter=id.HasValue?Builders<NativeHolon>.Filter.Eq(row=>row.HolonId,id.Value):Builders<NativeHolon>.Filter.Eq(row=>row.Id,key);
                List<BsonDocument> documents;
                if(children&&fromProvider)documents=await ReadHolonSubtreeAsync(concreteRepository,nativeFilter,recursive,depth,
                    identity=>concreteSource=identity).ConfigureAwait(false);
                else
                {
                    var document=await concreteRepository.ReadCapturedPointHolonDocumentAsync(nativeFilter,
                        concreteSource:identity=>concreteSource=identity).ConfigureAwait(false);
                    documents=document==null?new List<BsonDocument>():new List<BsonDocument>{document};
                }
                var observations=documents.Select(document=>(Document:document,Native:BsonSerializer.Deserialize<NativeHolon>(document))).ToList();
                if(observations.GroupBy(row=>row.Native.HolonId).Any(group=>group.Count()>1))throw new StorageIdentityAmbiguousException();
                var selected=observations.SingleOrDefault(row=>id.HasValue?row.Native.HolonId==id.Value:row.Native.Id==key);
                root=selected.Document==null?null:version>0
                    ?MongoNativeHolonHistory.Read(selected.Document,selectedVersion:version).SingleOrDefault()
                    :DataHelper.ConvertMongoEntityToOASISHolon(selected.Native,false);
                records=children&&fromProvider?observations.Select(row=>DataHelper.ConvertMongoEntityToOASISHolon(row.Native,false)).ToList():new List<IHolon>();
                if(root!=null){records.RemoveAll(row=>row.Id==root.Id);records.Add(root);}
            }
            else
            {
                var filter=id.HasValue?Builders<NativeHolon>.Filter.Eq(row=>row.HolonId,id.Value):Builders<NativeHolon>.Filter.Eq(row=>row.Id,key);
                var document=await concreteRepository.ReadCapturedPointHolonDocumentAsync(filter,concreteSource:identity=>concreteSource=identity).ConfigureAwait(false);
                var row=document==null?null:BsonSerializer.Deserialize<NativeHolon>(document);
                root=row==null || version!=0 && row.Version!=version ? null:DataHelper.ConvertMongoEntityToOASISHolon(row,children);
                records=root==null ? new List<IHolon>():new List<IHolon> {root};
            }
            if(root==null) return new OASISResult<IHolon> {IsError=true,ErrorCount=1,ErrorCode=OASISResultErrorCodes.RecordNotFound,Message="Holon not found."};
            var project=HolonGraphProjection.Create(records,children,recursive,depth,0,fromProvider,
                row=>OasisJson.Deserialize<Holon>(OasisJson.Serialize(row)));
            result.Result=project(root);result.IsLoaded=true;result.LoadedCount=1;
            if(concreteSource!=null)
            {
                result.MetaData??=new Dictionary<string,string>();
                result.MetaData[CosmicConcreteTypeRoute.StorageBindingResultKey]=concreteSource.BindingFingerprint;
            }
        }
        catch(Exception cause)
        {
            result.IsError=true;result.Exception=cause;result.Message="Mongo holon graph read failed.";
            if(cause is StorageIdentityAmbiguousException) result.ErrorCode=OASISResultErrorCodes.AmbiguousIdentity;
            else if(cause is InvalidDataException or FormatException) result.ErrorCode=Core.Helpers.StorageLifecycleConflictException.ErrorCode;
            else if(cause is ArgumentException) result.ErrorCode="HYPERDRIVE_PAYLOAD_INVALID";
        }
        return result;
    }

    /// <summary>
    /// The requested holon and its descendants, one query per level (<c>ParentHolonId $in</c>) within one captured
    /// snapshot, so the cost follows the size of the tree and not the size of the collection. The captured owner caps
    /// the whole read at 10,000 rows / 64 MB.
    /// </summary>
    private static Task<List<BsonDocument>> ReadHolonSubtreeAsync(HolonRepository repository,FilterDefinition<NativeHolon> rootFilter,
        bool recursive,int depth,Action<CosmicStorageIdentity> concreteSource)
        =>repository.WithinCapturedHolonReadAsync(async owner=>
        {
            var all=await owner.ReadDocumentsAsync(rootFilter,2).ConfigureAwait(false);
            var seen=new Dictionary<Guid,string>();
            var frontier=all.Select(document=>BsonSerializer.Deserialize<NativeHolon>(document))
                .Where(row=>row.HolonId!=Guid.Empty&&seen.TryAdd(row.HolonId,row.Id)).Select(row=>row.HolonId).ToList();
            var levels=recursive?(depth==0?int.MaxValue:depth):1;
            for(var level=0;level<levels&&frontier.Count>0;level++)
            {
                var found=await owner.ReadDocumentsAsync(
                    Builders<NativeHolon>.Filter.In(row=>row.ParentHolonId,frontier)).ConfigureAwait(false);
                var next=new List<Guid>();
                foreach(var document in found)
                {
                    var native=BsonSerializer.Deserialize<NativeHolon>(document);
                    // A row already read (a cycle back into the tree) is not read or expanded again. Another row with the
                    // same holon id is a second record of that holon, and neither can be trusted.
                    if(!seen.TryAdd(native.HolonId,native.Id))
                    {
                        if(native.HolonId!=Guid.Empty&&seen[native.HolonId]!=native.Id)throw new StorageIdentityAmbiguousException();
                        continue;
                    }
                    all.Add(document);
                    // Looking up the children of an empty id would read every holon that has no parent.
                    if(native.HolonId!=Guid.Empty)next.Add(native.HolonId);
                }
                frontier=next;
            }
            if(owner.ConcreteStorageIdentity!=null)concreteSource(owner.ConcreteStorageIdentity);
            return all;
        });
}
