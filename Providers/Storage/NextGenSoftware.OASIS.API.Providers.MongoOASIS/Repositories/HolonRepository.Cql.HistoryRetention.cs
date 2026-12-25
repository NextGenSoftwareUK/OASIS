using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using MongoDB.Bson;
using MongoDB.Bson.Serialization;
using MongoDB.Driver;
using NextGenSoftware.OASIS.API.Core.Interfaces;
using NextGenSoftware.OASIS.API.Core.Queries;
using NextGenSoftware.OASIS.Common;
namespace NextGenSoftware.OASIS.API.Providers.MongoDBOASIS.Repositories;
public partial class HolonRepository
{
    /// <summary>X08 retention: the archive is embedded in the record, so one conditional single-document update
    /// replaces it. The filter binds the observed document identity, current version and exact archive; any
    /// concurrent change refuses the prune instead of losing it.</summary>
    internal async Task<OASISResult<CosmicHistoricalVersionPrune>> PruneHistoricalVersionsAsync(IHolon current,IReadOnlyCollection<int> versions,CancellationToken cancellationToken)
    {
        using var deadline=CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);deadline.CancelAfter(TimeSpan.FromSeconds(30));
        var typed=_dbContext.Holon;
        var raw=typed.Database.GetCollection<BsonDocument>(typed.CollectionNamespace.CollectionName,typed.Settings);
        var rendered=Builders<Entities.Holon>.Filter.Eq(row=>row.HolonId,current.Id).Render(new RenderArgs<Entities.Holon>(typed.DocumentSerializer,typed.Settings.SerializerRegistry));
        var matches=await raw.Find(rendered,new FindOptions{MaxTime=TimeSpan.FromSeconds(30)}).Limit(2).ToListAsync(deadline.Token).ConfigureAwait(false);
        if(matches.Count>1)throw new InvalidDataException("A native historical identity is not unique.");
        if(matches.Count==0||!matches[0].TryGetValue("Version",out var stored)||stored.ToInt64()<current.Version)
            return new(){IsError=true,ErrorCount=1,ErrorCode="COSMIC_HISTORY_PRUNE_CONFLICT",Message="The native current record changed or no longer exists; re-read before pruning."};
        var native=BsonSerializer.Deserialize<Entities.Holon>(matches[0]);
        var route=CosmicConcreteTypeRoute.ReadFrom(new Core.Holons.Holon{Id=native.HolonId,MetaData=native.MetaData});
        if(route.IsError||route.Result!=null)
            return new(){IsError=true,ErrorCount=1,ErrorCode="COSMIC_HISTORY_PRUNE_UNSUPPORTED",Message="History retention of a concrete-type routed record is not supported."};
        // History lives in version records (legacy records may still hold an embedded archive). Validate all of it first.
        var versionRows=await MongoHolonVersionStore.LoadOneAsync(raw,matches[0]["_id"],deadline.Token).ConfigureAwait(false);
        MongoNativeHolonHistory.Read(matches[0],requireUniqueLogicalVersions:false,versions:versionRows);
        var wanted=new HashSet<int>(versions);
        var doomed=versionRows.Where(row=>row["Version"].ToInt32()<current.Version&&wanted.Contains(row["Version"].ToInt32())).ToList();
        var plan=MongoNativeHolonHistory.Prune(matches[0],wanted);
        if(plan==null&&doomed.Count==0)return new OASISResult<CosmicHistoricalVersionPrune>(new CosmicHistoricalVersionPrune(Array.Empty<int>(),0)){IsSaved=true};
        if(plan!=null)
        {
            var filter=new BsonDocument{{"_id",matches[0]["_id"]},{"Version",stored},{MongoNativeHolonHistory.Field,matches[0][MongoNativeHolonHistory.Field]}};
            var update=new BsonDocument("$set",new BsonDocument(MongoNativeHolonHistory.Field,plan.Value.Archive));
            var written=await raw.UpdateOneAsync(filter,update,cancellationToken:deadline.Token).ConfigureAwait(false);
            if(!written.IsAcknowledged||written.MatchedCount!=1||written.ModifiedCount!=1)
                return new(){IsError=true,ErrorCount=1,ErrorCode="COSMIC_HISTORY_PRUNE_CONFLICT",Message="The record changed during the prune; nothing was removed. Re-read before pruning."};
        }
        // Archived revisions are immutable and strictly below the current version, so a concurrent save can only add
        // newer version records; deleting these exact records by _id cannot lose a concurrent write.
        if(doomed.Count>0)
        {
            var removed=await MongoHolonVersionStore.For(raw).DeleteManyAsync(
                new BsonDocument("_id",new BsonDocument("$in",new BsonArray(doomed.Select(row=>row["_id"])))),deadline.Token).ConfigureAwait(false);
            if(!removed.IsAcknowledged||removed.DeletedCount!=doomed.Count)
                return new(){IsError=true,ErrorCount=1,ErrorCode="COSMIC_HISTORY_PRUNE_CONFLICT",Message="A version record changed during the prune. Re-read before pruning."};
        }
        var prunedVersions=(plan?.Pruned??Array.Empty<int>()).Concat(doomed.Select(row=>row["Version"].ToInt32())).Distinct().OrderBy(version=>version).ToArray();
        var prunedBytes=(plan?.Bytes??0)+doomed.Sum(row=>(long)row.ToBson().Length);
        return new OASISResult<CosmicHistoricalVersionPrune>(new CosmicHistoricalVersionPrune(prunedVersions,prunedBytes)){IsSaved=true};
    }
}
