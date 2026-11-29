using System;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using MongoDB.Bson;
using MongoDB.Driver;
using NextGenSoftware.OASIS.API.Core.Enums;
using NextGenSoftware.OASIS.API.Core.Queries;
using NextGenSoftware.OASIS.API.Providers.MongoDBOASIS.Repositories;
using NextGenSoftware.OASIS.Common;
namespace NextGenSoftware.OASIS.API.Providers.MongoDBOASIS;
public partial class MongoDBOASIS : ICosmicNativeIndexSchemaProvider
{
    private readonly SemaphoreSlim _modelIndexGate=new(1,1);
    public ProviderType NativeIndexProviderType=>API.Core.Enums.ProviderType.MongoDBOASIS;
    public async Task<OASISResult<CosmicNativeIndexReceipt>> ExecuteNativeModelIndexAsync(CosmicNativeIndexSpecification specification,
        CosmicNativeIndexOperation operation,CancellationToken cancellationToken=default)
    {
        OASISResult<CosmicNativeIndexReceipt> Error(string code,string message,Exception cause=null)=>new(){IsError=true,ErrorCount=1,ErrorCode=code,Message=message,Exception=cause};
        if(specification==null||specification.Provider!=NativeIndexProviderType||!Enum.IsDefined(typeof(CosmicNativeIndexOperation),operation))
            return Error("COSMIC_MODEL_INDEX_INVALID","A matching native model index specification is required.");
        var entered=false;
        try
        {
            await _modelIndexGate.WaitAsync(cancellationToken).ConfigureAwait(false);entered=true;
            if(!IsProviderActivated||Database?.MongoDB==null)return Error("COSMIC_MODEL_INDEX_UNAVAILABLE","The MongoDB provider must be activated.");
            var collection=Database.MongoDB.GetCollection<BsonDocument>(MongoDbContext.HolonCollectionName);
            BsonDocument Partial()
            {
                if(!specification.HasMetadata&&!specification.IsUnique)return null;
                var filter=specification.HasMetadata?new BsonDocument("MetaData",new BsonDocument("$type","object")):new BsonDocument();
                foreach(var binding in specification.Bindings.Where(binding=>specification.IsUnique||binding.IsMetadata))
                {
                    var domain=Nullable.GetUnderlyingType(binding.ValueType)??binding.ValueType;
                    BsonValue type=domain==typeof(string)||(!binding.IsMetadata&&domain==typeof(Guid))?new BsonString("string"):
                        domain==typeof(bool)?new BsonString("bool"):new BsonArray{"int","long"};
                    filter.Add((binding.IsMetadata?"MetaData.":"")+binding.StorageName,new BsonDocument("$type",type));
                }
                return filter;
            }
            var partial=Partial();
            async Task<BsonDocument> Read()
            {
                using var cursor=await collection.Indexes.ListAsync(cancellationToken).ConfigureAwait(false);
                BsonDocument found=null;var count=0;
                while(await cursor.MoveNextAsync(cancellationToken).ConfigureAwait(false))
                    foreach(var index in cursor.Current)
                    {
                        if(++count>4096)throw new InvalidOperationException("The native index catalog exceeds its admitted bound.");
                        if(index.GetValue("name","").AsString==specification.NativeName)
                        {if(found!=null)throw new InvalidOperationException("The native index name is not unique.");found=index;}
                    }
                if(found==null)return null;
                var expected=new BsonDocument(specification.Fields.Select(field=>new BsonElement(field,1)));
                if(!found.GetValue("key",BsonNull.Value).Equals(expected)
                    ||found.GetValue("unique",false).ToBoolean()!=specification.IsUnique||found.GetValue("sparse",false).ToBoolean()
                    ||(partial==null?found.Contains("partialFilterExpression"):!found.GetValue("partialFilterExpression",BsonNull.Value).Equals(partial))
                    ||found.Contains("expireAfterSeconds")||found.Contains("wildcardProjection")
                    ||found.GetValue("hidden",false).ToBoolean()
                    ||found.TryGetValue("collation",out var collation)&&(!collation.IsBsonDocument||collation.AsBsonDocument.GetValue("locale","").AsString!="simple"))
                    throw new InvalidOperationException("The reserved index name belongs to a different native index specification.");
                return found;
            }
            var existing=await Read().ConfigureAwait(false);var changed=false;
            if(operation==CosmicNativeIndexOperation.Create&&existing==null)
            {
                var keys=new BsonDocument(specification.Fields.Select(field=>new BsonElement(field,1)));
                await collection.Indexes.CreateOneAsync(new CreateIndexModel<BsonDocument>(keys,
                    new CreateIndexOptions<BsonDocument>{Name=specification.NativeName,Unique=specification.IsUnique,Collation=Collation.Simple,PartialFilterExpression=partial}),cancellationToken:cancellationToken).ConfigureAwait(false);
                changed=true;existing=await Read().ConfigureAwait(false);
                if(existing==null)throw new InvalidOperationException("MongoDB did not publish the exact created index.");
            }
            else if(operation==CosmicNativeIndexOperation.Drop)
            {
                if(existing==null)return Error("COSMIC_MODEL_INDEX_NOT_FOUND","The exact owned native index does not exist.");
                await collection.Indexes.DropOneAsync(specification.NativeName,cancellationToken).ConfigureAwait(false);changed=true;
                existing=await Read().ConfigureAwait(false);
                if(existing!=null)throw new InvalidOperationException("MongoDB did not acknowledge index removal.");
            }
            return new OASISResult<CosmicNativeIndexReceipt>(new(specification,existing!=null,existing==null?"Absent":"Present",changed));
        }
        catch(Exception cause){return Error("COSMIC_MODEL_INDEX_FAILED","MongoDB model index operation failed; inspect the native catalog before another operation.",cause);}
        finally{if(entered)_modelIndexGate.Release();}
    }
}
