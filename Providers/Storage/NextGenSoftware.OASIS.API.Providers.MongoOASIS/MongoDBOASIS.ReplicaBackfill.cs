using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using MongoDB.Driver;

namespace NextGenSoftware.OASIS.API.Providers.MongoDBOASIS
{
    public partial class MongoDBOASIS
    {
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
