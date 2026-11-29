using System;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using MongoDB.Bson;
using MongoDB.Bson.Serialization;
using MongoDB.Driver;
using NextGenSoftware.OASIS.API.Core.Helpers;
using NextGenSoftware.OASIS.API.Core.Interfaces;
using NextGenSoftware.OASIS.API.Core.Queries;
using NextGenSoftware.OASIS.Common;

namespace NextGenSoftware.OASIS.API.Providers.MongoDBOASIS.Repositories;

public partial class HolonRepository
{
    private async Task<OASISResult<IHolon>> DeleteCapturedConcreteHolonAsync(
        FilterDefinition<Entities.Holon> lookup, CosmicConcreteTypeRoute observedRoute)
    {
        var result=new OASISResult<IHolon>();IClientSessionHandle session=null;var commitAttempted=false;var committed=false;
        string sessionId=null;long transactionNumber=0;
        using var deadline=new CancellationTokenSource(TimeSpan.FromSeconds(30));var clock=System.Diagnostics.Stopwatch.StartNew();
        AggregateOptions Options()
        {
            deadline.Token.ThrowIfCancellationRequested();var remaining=TimeSpan.FromSeconds(30)-clock.Elapsed;
            if(remaining<=TimeSpan.Zero)throw new MongoCqlGraphTimeoutException();
            return new AggregateOptions{Collation=Collation.Simple,MaxTime=TimeSpan.FromMilliseconds(Math.Ceiling(remaining.TotalMilliseconds)),BatchSize=2,AllowDiskUse=false};
        }
        try
        {
            session=await OpenHeldTransactionAsync(deadline.Token).ConfigureAwait(false);
            var source=await CaptureConcreteReadOwnerAsync(session,Options,deadline.Token).ConfigureAwait(false);
            var database=NativeTransactionDatabase;
            var typed=database.GetCollection<Entities.Holon>(MongoDbContext.HolonCollectionName);
            var raw=database.GetCollection<BsonDocument>(MongoDbContext.HolonCollectionName,typed.Settings);
            var rendered=lookup.Render(new RenderArgs<Entities.Holon>(typed.DocumentSerializer,typed.Settings.SerializerRegistry));
            using var cursor=await raw.AggregateAsync<BsonDocument>(session,source.Pipeline(new[]{
                new BsonDocument("$match",rendered),new BsonDocument("$limit",2)}),Options(),deadline.Token).ConfigureAwait(false);
            var complete=await cursor.ToListAsync(deadline.Token).ConfigureAwait(false);
            if(complete.Count>1)throw new StorageIdentityAmbiguousException();
            if(complete.Count==0)
            {
                result.IsError=true;result.ErrorCode=OASISResultErrorCodes.RecordNotFound;result.Message="Holon not found.";
                return result;
            }
            var full=complete[0];var entity=BsonSerializer.Deserialize<Entities.Holon>(full);
            var marker=CosmicConcreteTypeRoute.ReadFrom(new Core.Holons.Holon{Id=entity.HolonId,MetaData=entity.MetaData});
            if(marker.IsError)throw new InvalidDataException(marker.Message,marker.Exception);
            if(marker.Result==null || !Newtonsoft.Json.Linq.JToken.DeepEquals(marker.Result.ToMetadataValue(),observedRoute.ToMetadataValue()))
                throw new StorageLifecycleConflictException("The observed concrete route changed before deletion.");
            var route=source.Catalog.Resolve(marker.Result);
            var capture=new CosmicConcreteTypeWriteCapture(source.Catalog,new System.Collections.Generic.Dictionary<Guid,CosmicConcreteTypeRoute>{{entity.HolonId,route}});
            var canonical=await raw.Find(session,new BsonDocument("_id",full["_id"])).Limit(2).ToListAsync(deadline.Token).ConfigureAwait(false);
            if(canonical.Count!=1)throw new StorageLifecycleConflictException("The concrete global identity changed during deletion.");
            var expected=new BsonDocument(canonical[0].Select(field=>new BsonElement(field.Name,new BsonDocument("$eq",field.Value))));
            await source.Storage.DeletePayloadAsync(capture,entity.HolonId,full["_id"]).ConfigureAwait(false);
            var removed=await raw.FindOneAndDeleteAsync(session,expected,cancellationToken:deadline.Token).ConfigureAwait(false);
            if(removed==null)throw new StorageLifecycleConflictException("The concrete locator changed; deletion was not committed.");
            await database.GetCollection<BsonDocument>("CosmicUniqueKey").DeleteManyAsync(session,
                new BsonDocument("HolonId",entity.HolonId.ToString("D")),cancellationToken:deadline.Token).ConfigureAwait(false);
            var acknowledgement=Helpers.DataHelper.ConvertMongoEntityToOASISHolon(entity,false);
            sessionId=session.ServerSession.Id.ToJson();transactionNumber=session.WrappedCoreSession.CurrentTransaction.TransactionNumber;
            commitAttempted=true;await session.CommitTransactionAsync(deadline.Token).ConfigureAwait(false);committed=true;
            result.Result=acknowledgement;result.IsDeleted=true;result.DeletedCount=1;
        }
        catch(Exception cause)
        {
            result.IsError=true;result.ErrorCount=Math.Max(1,result.ErrorCount);result.Result=null;result.IsDeleted=false;result.DeletedCount=0;
            result.Exception=commitAttempted?new MongoTransactionReconciliationException(sessionId,transactionNumber,cause):cause;
            result.ErrorCode=commitAttempted?"COSMIC_WRITE_RECONCILIATION_REQUIRED"
                :cause is StorageIdentityAmbiguousException?OASISResultErrorCodes.AmbiguousIdentity
                :cause is StorageLifecycleConflictException||MongoTransactionFailure.IsWriteConflict(cause)?StorageLifecycleConflictException.ErrorCode
                :"COSMIC_CONCRETE_DELETE_FAILED";
            result.Message="The native concrete deletion did not return a committed acknowledgement.";
        }
        finally
        {
            if(session!=null)
            {
                if(!commitAttempted)
                    try{if(session.IsInTransaction)await session.AbortTransactionAsync(CancellationToken.None).ConfigureAwait(false);}
                    catch(Exception cleanup){RecordCleanup(cleanup);}
                try{session.Dispose();}catch(Exception cleanup){RecordCleanup(cleanup);}
            }
        }
        return result;

        void RecordCleanup(Exception cleanup)
        {
            result.Exception=result.Exception==null?cleanup:new AggregateException(result.Exception,cleanup);
            if(committed){result.IsWarning=true;result.WarningCount++;}
            else{result.IsError=true;result.ErrorCount=Math.Max(1,result.ErrorCount);result.ErrorCode="COSMIC_WRITE_RECONCILIATION_REQUIRED";}
        }
    }
}
