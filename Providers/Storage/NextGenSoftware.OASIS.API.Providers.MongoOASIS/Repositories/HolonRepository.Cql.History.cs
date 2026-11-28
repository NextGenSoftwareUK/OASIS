using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using MongoDB.Bson;
using MongoDB.Driver;
using NextGenSoftware.OASIS.API.Core.Interfaces;
using NextGenSoftware.OASIS.API.Core.Serialization;
using NativeHolon=NextGenSoftware.OASIS.API.Providers.MongoDBOASIS.Entities.Holon;
namespace NextGenSoftware.OASIS.API.Providers.MongoDBOASIS.Repositories;
public partial class HolonRepository
{
    internal Task<IReadOnlyList<IHolon>> ReadHistoricalWindowAsync(IHolon current,int minimumVersion,int maximumPayloadBytes,
        CancellationToken cancellationToken,IClientSessionHandle heldSession=null,TimeSpan? duration=null)
        =>ExecuteSelectedSnapshotOwnerAsync<IReadOnlyList<IHolon>>(async(session,options,token)=>
        {
            var filter=Builders<NativeHolon>.Filter.Eq(row=>row.HolonId,current.Id).Render(
                new RenderArgs<NativeHolon>(_dbContext.Holon.DocumentSerializer,_dbContext.Holon.Settings.SerializerRegistry));
            var pipeline=new[]{new BsonDocument("$match",filter),new BsonDocument("$limit",2)};
            using var cursor=await _dbContext.Holon.Database.GetCollection<BsonDocument>(_dbContext.Holon.CollectionNamespace.CollectionName)
                .AggregateAsync<BsonDocument>(session,pipeline,options(),token).ConfigureAwait(false);
            var documents=await cursor.ToListAsync(token).ConfigureAwait(false);
            if(documents.Count>1)throw new InvalidDataException("A native historical identity is not unique.");
            if(documents.Count==0)return Array.Empty<IHolon>();
            if(documents[0].ToBson().Length>maximumPayloadBytes)throw new MongoCqlLimitException();
            var selected=new List<IHolon>();long bytes=0;
            foreach(var row in MongoNativeHolonHistory.Read(documents[0]))
            {
                token.ThrowIfCancellationRequested();
                if(row.Id!=current.Id)throw new InvalidDataException("The native archive changed its public identity.");
                if(row.Version<minimumVersion||row.Version>=current.Version)continue;
                bytes+=Encoding.UTF8.GetByteCount(StoredRecordJson.Serialize<IHolon>(row));
                if(selected.Count>=1000||bytes>maximumPayloadBytes)throw new MongoCqlLimitException();
                selected.Add(row);
            }
            return selected.OrderByDescending(row=>row.Version).ToArray();
        },cancellationToken,heldSession,duration);
}
