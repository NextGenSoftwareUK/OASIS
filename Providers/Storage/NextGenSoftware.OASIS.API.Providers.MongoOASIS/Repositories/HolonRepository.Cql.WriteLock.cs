using System;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using MongoDB.Bson;
using MongoDB.Driver;

namespace NextGenSoftware.OASIS.API.Providers.MongoDBOASIS.Repositories;

public partial class HolonRepository
{
    internal async Task<bool> AcquireHeldWriteLockAsync(Guid id,Guid revision,Guid actor,
        IClientSessionHandle session,Func<TimeSpan> remaining,CancellationToken token)
    {
        if(id==Guid.Empty||revision==Guid.Empty||actor==Guid.Empty||session==null||!session.IsInTransaction)
            throw new ArgumentException("A write lock requires its existing native transaction, identity, revision and creator.");
        const string marker="__cosmicNativeWriteLock";
        var filter=Builders<Entities.Holon>.Filter;
        var update=Builders<Entities.Holon>.Update;
        var selected=filter.And(filter.Eq(row=>row.HolonId,id),filter.Eq(row=>row.ProviderRevisionId,revision),
            filter.Eq(row=>row.CreatedByAvatarId,actor.ToString("D")));
        var nonce=Guid.NewGuid().ToString("D");
        FindOneAndUpdateOptions<Entities.Holon,BsonDocument> Options()
        {
            var available=remaining();
            if(available<=TimeSpan.Zero)throw new OperationCanceledException("The native write-lock deadline expired.",token);
            return new(){IsUpsert=false,ReturnDocument=ReturnDocument.After,
                Projection=Builders<Entities.Holon>.Projection.Include("_id"),
                MaxTime=TimeSpan.FromMilliseconds(Math.Max(1,Math.Ceiling(available.TotalMilliseconds)))};
        }
        // An actual document change, not a no-op update, acquires the WiredTiger write lock.
        // Project only _id: the private marker never enters a canonical entity decoder.
        var acquired=await _dbContext.Holon.FindOneAndUpdateAsync<BsonDocument>(session,
            filter.And(selected,filter.Exists(marker,false)),update.Set(marker,nonce),Options(),token).ConfigureAwait(false);
        if(acquired==null)return false;
        var cleaned=await _dbContext.Holon.FindOneAndUpdateAsync<BsonDocument>(session,
            filter.And(selected,filter.Eq(marker,nonce)),update.Unset(marker),Options(),token).ConfigureAwait(false);
        if(cleaned==null)throw new InvalidDataException("The native write-lock marker could not be removed under its captured owner.");
        token.ThrowIfCancellationRequested();
        // MongoDB retains transaction write locks until native commit or abort, despite cleanup.
        return true;
    }
}
