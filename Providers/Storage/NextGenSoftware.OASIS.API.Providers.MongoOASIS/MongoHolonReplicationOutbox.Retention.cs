using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using MongoDB.Bson;
using MongoDB.Driver;
using NextGenSoftware.OASIS.API.Core.Interfaces;
using NextGenSoftware.OASIS.Common;

namespace NextGenSoftware.OASIS.API.Providers.MongoDBOASIS;

public sealed partial class MongoHolonReplicationOutbox : IHolonReplicationOutboxRetention
{
    public Task<OASISResult<int>> PurgeConfirmedAsync(DateTime completedBeforeUtc, int maximumOperations,
        CancellationToken cancellationToken = default)
        => Mutate(async session =>
        {
            var confirmed = await _rows.Aggregate(session)
                .Group(new BsonDocument {
                    { "_id", "$OperationId" },
                    { "Unfinished", new BsonDocument("$sum", new BsonDocument("$cond", new BsonArray {
                        new BsonDocument("$eq", new BsonArray { "$DeliveryState", "Completed" }), 0, 1 })) },
                    { "First", new BsonDocument("$min", "$CompletedAtUtcTicks") },
                    { "Last", new BsonDocument("$max", "$CompletedAtUtcTicks") } })
                .Match(new BsonDocument {
                    { "Unfinished", 0 }, { "First", new BsonDocument("$gt", 0L) },
                    { "Last", new BsonDocument("$lt", completedBeforeUtc.Ticks) } })
                .Limit(maximumOperations).ToListAsync(cancellationToken).ConfigureAwait(false);
            var operations = confirmed.Select(row => row["_id"].AsString).ToList();
            if (operations.Count == 0) return (new OASISResult<int>(0), false);
            var receipts = _database.GetCollection<BsonDocument>("CosmicWriteReceipt");
            var removable = new List<string>();
            foreach (var operation in operations)
            {
                // A unit-of-work replay counts its part receipts, so a part named by a parent receipt stays.
                var parent = new BsonDocument("ResultJson", new BsonRegularExpression(
                    "\"(save|delete)\"\\s*:\\s*\"" + Regex.Escape(operation) + "\""));
                if (await receipts.CountDocumentsAsync(session, parent, new CountOptions { Limit = 1 }, cancellationToken).ConfigureAwait(false) == 0)
                    removable.Add(operation);
            }
            await _rows.DeleteManyAsync(session, Builders<BsonDocument>.Filter.In("OperationId", operations), null, cancellationToken).ConfigureAwait(false);
            if (removable.Count > 0)
                await receipts.DeleteManyAsync(session, Builders<BsonDocument>.Filter.In("_id", removable), null, cancellationToken).ConfigureAwait(false);
            return (new OASISResult<int>(operations.Count), true);
        }, cancellationToken, () =>
        {
            if (completedBeforeUtc.Kind != DateTimeKind.Utc) throw new ArgumentException("A UTC cutoff is required.", nameof(completedBeforeUtc));
            if (maximumOperations <= 0) throw new ArgumentOutOfRangeException(nameof(maximumOperations));
        });
}
