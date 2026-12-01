using System;
using System.Threading;
using System.Threading.Tasks;
using MongoDB.Bson;
using MongoDB.Driver;
using NextGenSoftware.OASIS.API.Core.Interfaces;
using NextGenSoftware.OASIS.Common;

namespace NextGenSoftware.OASIS.API.Providers.MongoDBOASIS;

public partial class MongoDBOASIS : ICosmicUniqueKeyStorageProvider
{
    public Task<OASISResult<Guid>> FindUniqueKeyHolderAsync(string scope, string value, CancellationToken cancellationToken = default)
        =>ReadUniqueKeyAsync(scope,value,cancellationToken);

    private async Task<OASISResult<Guid>> ReadUniqueKeyAsync(string scope,string value,CancellationToken cancellationToken,MongoHeldTransactionCommands owner=null)
    {
        try
        {
            var key = new CosmicUniqueKeyClaim(Guid.NewGuid(), scope, value).NativeKey;
            if(owner!=null&&(!IsProviderActivated||!ReferenceEquals(_holonRepository,owner.Repository)))
                return new(){IsError=true,ErrorCode="COSMIC_TRANSACTION_SOURCE_CHANGED",Message="The captured MongoDB repository changed."};
            var database=owner?.Repository.NativeTransactionDatabase??Database.MongoDB;
            var collection=database.GetCollection<BsonDocument>("CosmicUniqueKey");
            if(owner==null)collection=collection.WithReadConcern(ReadConcern.Majority);
            var options=new FindOptions<BsonDocument>{Limit=2,BatchSize=2,MaxTime=owner?.Remaining()};
            using var cursor=owner==null
                ?await collection.FindAsync(new BsonDocument("_id",key),options,cancellationToken).ConfigureAwait(false)
                :await collection.FindAsync(owner.Session,new BsonDocument("_id",key),options,cancellationToken).ConfigureAwait(false);
            var rows=await cursor.ToListAsync(cancellationToken).ConfigureAwait(false);
            if(rows.Count>1)throw new System.IO.InvalidDataException("A native unique key has multiple holders.");
            var held=rows.Count==0?null:rows[0];
            return new OASISResult<Guid>(held == null ? Guid.Empty : Guid.Parse(held["HolonId"].AsString)) { IsLoaded = true };
        }
        catch (Exception cause)
        {
            return new OASISResult<Guid> { IsError = true, ErrorCount = 1, ErrorCode = "COSMIC_UNIQUE_KEY_LOOKUP_FAILED", Message = "The MongoDB unique key could not be read.", Exception = cause };
        }
    }
}
