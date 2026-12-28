using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using MongoDB.Bson;
using MongoDB.Driver;
using NextGenSoftware.OASIS.Providers.Shared.KeyValueStorage;

namespace NextGenSoftware.OASIS.API.Providers.MongoDBOASIS
{
    public partial class MongoDBOASIS
    {
        /// <summary>Records named by any unfinished delivery obligation; the backfill leaves them to the dispatcher.</summary>
        public async Task<IReadOnlyCollection<Guid>> ReadRecordsAwaitingDeliveryAsync(CancellationToken cancellationToken = default)
        {
            var rows = await Database.MongoDB.GetCollection<BsonDocument>("CosmicHolonOutbox")
                .Find(new BsonDocument("DeliveryState", new BsonDocument("$ne", "Completed")))
                .Limit(MaxAwaitingObligations + 1).ToListAsync(cancellationToken).ConfigureAwait(false);
            if (rows.Count > MaxAwaitingObligations)
                throw new InvalidOperationException("Too many unfinished obligations to back fill safely; clear the queue first.");
            var records = new HashSet<Guid>();
            foreach (var row in rows)
                records.UnionWith(HolonDeliveryOrdering.Records(row["PayloadJson"].AsString, row["TargetId"].AsString));
            return records;
        }

        private const int MaxAwaitingObligations = 10000;

        /// <summary>One page of record ids in id order, after the cursor, for the replica backfill.</summary>
        public async Task<IReadOnlyList<Guid>> ReadHolonIdsAfterAsync(Guid after, int take, CancellationToken cancellationToken = default)
        {
            var filter = after == Guid.Empty
                ? Builders<Entities.Holon>.Filter.Empty
                : Builders<Entities.Holon>.Filter.Gt(holon => holon.HolonId, after);
            return await Database.Holon.Find(filter).SortBy(holon => holon.HolonId).Limit(take)
                .Project(holon => holon.HolonId).ToListAsync(cancellationToken).ConfigureAwait(false);
        }
    }
}
