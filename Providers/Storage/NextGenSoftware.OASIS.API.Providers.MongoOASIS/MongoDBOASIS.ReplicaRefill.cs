using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using MongoDB.Bson;
using MongoDB.Driver;
using NextGenSoftware.OASIS.API.Core.Configuration;
using NextGenSoftware.OASIS.Providers.Shared.KeyValueStorage;

namespace NextGenSoftware.OASIS.API.Providers.MongoDBOASIS;

public partial class MongoDBOASIS : IHolonReplicaRefillSource
{
    private const int MaximumRefillDeliveries = 10000;

    private IMongoCollection<BsonDocument> Approvals => Database.MongoDB.GetCollection<BsonDocument>("CosmicDestinationBinding");
    private IMongoCollection<BsonDocument> Deliveries => Database.MongoDB.GetCollection<BsonDocument>("CosmicHolonOutbox");

    public async Task<IReadOnlyList<Guid>> ReadHolonIdsAfterAsync(Guid after, int take, CancellationToken cancellationToken = default)
    {
        var filter = after == Guid.Empty
            ? Builders<Entities.Holon>.Filter.Empty
            : Builders<Entities.Holon>.Filter.Gt(holon => holon.HolonId, after);
        return await Database.Holon.Find(filter).SortBy(holon => holon.HolonId).Limit(take)
            .Project(holon => holon.HolonId).ToListAsync(cancellationToken).ConfigureAwait(false);
    }

    public async Task<HolonReplicaRefillState> BeginOrResumeRefillAsync(CosmicStorageIdentity source, CosmicStorageIdentity file,
        CancellationToken cancellationToken = default)
    {
        var id = new BsonDocument("_id", MongoDestinationBindings.FileId(source, file));
        var row = await Approvals.Find(id).SingleOrDefaultAsync(cancellationToken).ConfigureAwait(false);
        if (row == null || row.GetValue("Retired", false).ToBoolean() || row.GetValue("Filled", false).ToBoolean()) return null;
        if (!row.Contains("RefillId"))
        {
            var run = Guid.NewGuid().ToString("D");
            if (!await MongoDestinationBindings.BeginFillingAsync(Database.MongoDB, id["_id"].AsString, run,
                    new BsonDocument { { "RefillAfter", Guid.Empty.ToString("D") }, { "RefillCopyPhase", false },
                        { "RefillFailed", 0 }, { "RefillCopyOnly", new BsonArray() } }, cancellationToken).ConfigureAwait(false))
                return null;
            row = await Approvals.Find(id).SingleOrDefaultAsync(cancellationToken).ConfigureAwait(false);
            if (row == null || !row.Contains("RefillId")) return null;
        }
        // A registration check may own the run; it has no progress of its own.
        return new HolonReplicaRefillState(Guid.Parse(row["RefillId"].AsString),
            row.GetValue("RefillCopyPhase", false).ToBoolean(),
            Guid.Parse(row.GetValue("RefillAfter", Guid.Empty.ToString("D")).AsString),
            row.GetValue("RefillFailed", 0).ToInt32(),
            new DateTime(row.GetValue("RefillNotBeforeUtcTicks", 0L).ToInt64(), DateTimeKind.Utc),
            row.GetValue("RefillCopyOnly", new BsonArray()).AsBsonArray.Select(value => Guid.Parse(value.AsString)).ToList());
    }

    public async Task<IReadOnlyList<HolonReplicaRefillDelivery>> ReadRefillDeliveriesAsync(string targetId,
        CancellationToken cancellationToken = default)
    {
        var rows = await Deliveries.Find(new BsonDocument { { "TargetId", targetId },
                { "DeliveryState", new BsonDocument("$ne", "Completed") } })
            .Sort(new BsonDocument("Sequence", 1)).Limit(MaximumRefillDeliveries + 1)
            .ToListAsync(cancellationToken).ConfigureAwait(false);
        if (rows.Count > MaximumRefillDeliveries)
            throw new InvalidOperationException("Too many unfinished deliveries to refill safely; the copy stays incomplete.");
        return rows.Select(row =>
        {
            MongoHolonReplicationOutbox.ValidatePayload(row, Guid.ParseExact(row["OperationId"].AsString, "D"));
            var delivery = CommittedHolonReplicaPayload.ReadForTarget(row["PayloadJson"].AsString, targetId);
            var records = HolonGraphWritePlan.Create(delivery.Roots, delivery.SaveChildren, delivery.Recursive,
                    delivery.MaxChildDepth, 0).Nodes
                .Select(node => new HolonReplicaRefillRecord(node.Snapshot.Id, node.Snapshot.Version, node.Snapshot.VersionId))
                .ToList();
            return new HolonReplicaRefillDelivery(row["_id"].AsString,
                row["DeliveryState"] == "Pending" && row["AttemptCount"].ToInt32() == 0,
                delivery.Operation != Core.Interfaces.ConditionalHolonOperation.Save, records);
        }).ToList();
    }

    public async Task<bool> SaveRefillAsync(CosmicStorageIdentity source, CosmicStorageIdentity file, HolonReplicaRefillState state,
        IReadOnlyCollection<string> coveredRowIds, bool filled, CancellationToken cancellationToken = default)
    {
        var run = state.RunId.ToString("D");
        var set = new BsonDocument {
            { "RefillAfter", state.After.ToString("D") }, { "RefillCopyPhase", state.CopyOnlyPhase },
            { "RefillFailed", state.Failed }, { "RefillNotBeforeUtcTicks", state.NotBeforeUtc.Ticks },
            { "RefillCopyOnly", new BsonArray(state.CopyOnly.Select(value => value.ToString("D"))) } };
        var update = new BsonDocument("$set", set);
        if (filled)
        {
            set["Filled"] = true;
            update["$unset"] = new BsonDocument { { "RefillId", "" }, { "Unchecked", "" } };
        }
        using var session = await Database.MongoDB.Client.StartSessionAsync(cancellationToken: cancellationToken).ConfigureAwait(false);
        session.StartTransaction(new TransactionOptions(readConcern: ReadConcern.Snapshot,
            writeConcern: WriteConcern.WMajority.With(journal: true)));
        var saved = await Approvals.UpdateOneAsync(session, new BsonDocument {
                { "_id", MongoDestinationBindings.FileId(source, file) }, { "RefillId", run },
                { "Retired", new BsonDocument("$ne", true) } }, update, cancellationToken: cancellationToken).ConfigureAwait(false);
        if (saved.MatchedCount != 1)
        {
            await session.AbortTransactionAsync(cancellationToken).ConfigureAwait(false);
            return false;
        }
        if (coveredRowIds.Count > 0)
            // Only deliveries never attempted; payload and history are kept.
            await Deliveries.UpdateManyAsync(session, new BsonDocument {
                    { "_id", new BsonDocument("$in", new BsonArray(coveredRowIds)) },
                    { "DeliveryState", "Pending" }, { "AttemptCount", 0 } },
                new BsonDocument("$set", new BsonDocument { { "DeliveryState", "Completed" },
                    { "CompletedAtUtcTicks", DateTime.UtcNow.Ticks }, { "CoveredByRefill", run } }),
                cancellationToken: cancellationToken).ConfigureAwait(false);
        await session.CommitTransactionAsync(cancellationToken).ConfigureAwait(false);
        return true;
    }

    public async Task<IReadOnlyList<Guid>> ReadCopyOnlyRecordsAsync(CosmicStorageIdentity source, CosmicStorageIdentity file,
        CancellationToken cancellationToken = default)
    {
        var row = await Approvals.Find(new BsonDocument("_id", MongoDestinationBindings.FileId(source, file)))
            .SingleOrDefaultAsync(cancellationToken).ConfigureAwait(false);
        return row?.GetValue("RefillCopyOnly", new BsonArray()).AsBsonArray.Select(value => Guid.Parse(value.AsString)).ToList()
            ?? new List<Guid>();
    }
}
