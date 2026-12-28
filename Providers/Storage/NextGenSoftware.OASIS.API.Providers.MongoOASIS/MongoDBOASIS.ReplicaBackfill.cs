using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using MongoDB.Bson;
using MongoDB.Driver;
using System.Linq;
using NextGenSoftware.OASIS.Providers.Shared.KeyValueStorage;

namespace NextGenSoftware.OASIS.API.Providers.MongoDBOASIS
{
    public partial class MongoDBOASIS
    {
        /// <summary>Records named by unfinished delivery obligations. Refused records have a write the target held as a
        /// lineage conflict, which the backfill may enrol; awaiting records are left to the dispatcher.</summary>
        public async Task<(IReadOnlyCollection<Guid> Awaiting, IReadOnlyCollection<Guid> Refused)> ReadUndeliveredRecordsAsync(
            CancellationToken cancellationToken = default)
        {
            var rows = await ReadUnfinishedAsync(new BsonDocument(), cancellationToken).ConfigureAwait(false);
            var awaiting = new HashSet<Guid>();
            var refused = new HashSet<Guid>();
            foreach (var row in rows)
            {
                var records = HolonDeliveryOrdering.Records(row["PayloadJson"].AsString, row["TargetId"].AsString);
                (IsRefused(row) ? refused : awaiting).UnionWith(records);
            }
            awaiting.ExceptWith(refused);
            return (awaiting, refused);
        }

        /// <summary>After a record is enrolled, completes its unfinished obligations that the copied version already contains,
        /// so later changes carry on. Only obligations naming that record alone, and only while one of them was refused.</summary>
        public async Task<int> RetireEnrolledAsync(Guid recordId, int enrolledVersion, Guid operatorId,
            CancellationToken cancellationToken = default)
        {
            var rows = await ReadUnfinishedAsync(new BsonDocument("DeliveryState", new BsonDocument("$nin",
                new BsonArray { "Completed", "InFlight" })), cancellationToken).ConfigureAwait(false);
            var covered = rows.Where(row =>
            {
                var delivery = CommittedHolonReplicaPayload.ReadForTarget(row["PayloadJson"].AsString, row["TargetId"].AsString);
                var records = HolonDeliveryOrdering.Records(row["PayloadJson"].AsString, row["TargetId"].AsString);
                return records.Count == 1 && records.Contains(recordId) && delivery.Roots[0].Version <= enrolledVersion;
            }).ToList();
            var targets = covered.Where(IsRefused).Select(row => row["TargetId"].AsString).ToHashSet();
            var retired = 0;
            foreach (var row in covered.Where(row => targets.Contains(row["TargetId"].AsString)))
            {
                var changed = await Database.MongoDB.GetCollection<BsonDocument>("CosmicHolonOutbox").UpdateOneAsync(
                    new BsonDocument { { "_id", row["_id"] }, { "DeliveryState", row["DeliveryState"] } },
                    new BsonDocument("$set", new BsonDocument
                    {
                        { "DeliveryState", "Completed" }, { "CompletedAtUtcTicks", DateTime.UtcNow.Ticks },
                        { "LeaseToken", "" }, { "LeaseWorkerId", "" }, { "LeaseUntilUtcTicks", 0L }, { "NextAttemptUtcTicks", 0L },
                        { "LastErrorCode", BsonNull.Value }, { "LastErrorMessage", BsonNull.Value },
                        { "RecoveryEvidenceJson", BsonNull.Value }, { "RecoveryEvidenceDigest", BsonNull.Value },
                        { "SupersededByEnrolment", new BsonDocument { { "OperatorId", operatorId.ToString("D") },
                            { "EnrolledVersion", enrolledVersion }, { "PreviousState", row["DeliveryState"] },
                            { "PreviousErrorCode", row.GetValue("LastErrorCode", BsonNull.Value) } } }
                    }), cancellationToken: cancellationToken).ConfigureAwait(false);
                retired += (int)changed.ModifiedCount;
            }
            return retired;
        }

        private static bool IsRefused(BsonDocument row)
            => row["DeliveryState"] == "ReconciliationRequired" && row.GetValue("LastErrorCode", BsonNull.Value) == "COSMIC_REPLICA_LINEAGE_CONFLICT";

        private async Task<List<BsonDocument>> ReadUnfinishedAsync(BsonDocument also, CancellationToken cancellationToken)
        {
            if (!also.Contains("DeliveryState")) also["DeliveryState"] = new BsonDocument("$ne", "Completed");
            var rows = await Database.MongoDB.GetCollection<BsonDocument>("CosmicHolonOutbox")
                .Find(also)
                .Limit(MaxAwaitingObligations + 1).ToListAsync(cancellationToken).ConfigureAwait(false);
            if (rows.Count > MaxAwaitingObligations)
                throw new InvalidOperationException("Too many unfinished obligations to back fill safely; clear the queue first.");
            return rows;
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
