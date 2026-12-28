using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using MongoDB.Bson;
using MongoDB.Driver;
using NextGenSoftware.OASIS.API.Core.Configuration;
using NextGenSoftware.OASIS.API.Core.Interfaces;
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
                    false, cancellationToken).ConfigureAwait(false))
                return null;
            row = await Approvals.Find(id).SingleOrDefaultAsync(cancellationToken).ConfigureAwait(false);
            if (row == null || !row.Contains("RefillId")) return null;
        }
        // Kept across restarted runs, so the time deliveries have waited adds up until the file is complete.
        await Approvals.UpdateOneAsync(new BsonDocument { { "_id", id["_id"] },
                { "RefillWaitingSinceUtcTicks", new BsonDocument("$exists", false) } },
            new BsonDocument("$set", new BsonDocument("RefillWaitingSinceUtcTicks", DateTime.UtcNow.Ticks)),
            cancellationToken: cancellationToken).ConfigureAwait(false);
        // A registration check may own the run; it starts from the beginning.
        return new HolonReplicaRefillState(Guid.Parse(row["RefillId"].AsString),
            row.GetValue("RefillCopyPhase", false).ToBoolean(),
            Guid.Parse(row.GetValue("RefillAfter", Guid.Empty.ToString("D")).AsString),
            row.GetValue("RefillFailed", 0).ToInt32(),
            new DateTime(row.GetValue("RefillNotBeforeUtcTicks", 0L).ToInt64(), DateTimeKind.Utc),
            Ids(row, "RefillCopyOnly"), Ids(row, "RefillNotVerified"));
    }

    private static List<Guid> Ids(BsonDocument row, string key)
        => row.GetValue(key, new BsonArray()).AsBsonArray.Select(value => Guid.Parse(value.AsString)).ToList();

    public async Task<IReadOnlyList<HolonReplicaRefillDelivery>> ReadRefillDeliveriesAsync(string targetId,
        IReadOnlyCollection<Guid> records, CancellationToken cancellationToken = default)
    {
        if (records.Count == 0) return Array.Empty<HolonReplicaRefillDelivery>();
        var wanted = records.ToHashSet();
        var filter = Unfinished(targetId);
        filter.Add("Records.Id", new BsonDocument("$in", new BsonArray(wanted.Select(value => value.ToString("D")))));
        var found = await ReadListedAsync(filter, targetId, cancellationToken).ConfigureAwait(false);
        return found.Concat((await ReadUnlistedAsync(targetId, cancellationToken).ConfigureAwait(false))
            .Where(row => row.Delivery.Records.Any(record => wanted.Contains(record.Id))))
            .OrderBy(row => row.Sequence).Select(row => row.Delivery).ToList();
    }

    public async Task<IReadOnlyList<HolonReplicaRefillDelivery>> ReadRefillDeletesAsync(string targetId,
        CancellationToken cancellationToken = default)
    {
        var filter = Unfinished(targetId);
        filter.Add("Records.Id", new BsonDocument("$exists", true));
        filter.Add("IsDelete", true);
        var found = await ReadListedAsync(filter, targetId, cancellationToken).ConfigureAwait(false);
        return found.Concat((await ReadUnlistedAsync(targetId, cancellationToken).ConfigureAwait(false))
            .Where(row => row.Delivery.IsDelete))
            .OrderBy(row => row.Sequence).Select(row => row.Delivery).ToList();
    }

    public async Task<HolonReplicaRefillWait> ReadRefillWaitAsync(CosmicStorageIdentity source, CosmicStorageIdentity file,
        string targetId, int maximum, CancellationToken cancellationToken = default)
    {
        var row = await Approvals.Find(new BsonDocument("_id", MongoDestinationBindings.FileId(source, file)))
            .SingleOrDefaultAsync(cancellationToken).ConfigureAwait(false);
        var waiting = await Deliveries.CountDocumentsAsync(Unfinished(targetId), new CountOptions { Limit = maximum },
            cancellationToken).ConfigureAwait(false);
        return new HolonReplicaRefillWait(row != null && row.TryGetValue("RefillWaitingSinceUtcTicks", out var since)
            ? new DateTime(since.ToInt64(), DateTimeKind.Utc) : null, waiting);
    }

    private static BsonDocument Unfinished(string targetId) => new() { { "TargetId", targetId },
        { "DeliveryState", new BsonDocument("$ne", "Completed") } };

    private static bool IsFresh(BsonDocument row) => row["DeliveryState"] == "Pending" && row["AttemptCount"].ToInt32() == 0;

    // Rows list their records, so their payloads are not read.
    private async Task<List<(long Sequence, HolonReplicaRefillDelivery Delivery)>> ReadListedAsync(BsonDocument filter,
        string targetId, CancellationToken cancellationToken)
    {
        var rows = await Deliveries.Find(filter).Project<BsonDocument>(new BsonDocument { { "Sequence", 1 },
                { "DeliveryState", 1 }, { "AttemptCount", 1 }, { "IsDelete", 1 }, { "Records", 1 } })
            .Limit(MaximumRefillDeliveries + 1).ToListAsync(cancellationToken).ConfigureAwait(false);
        Bound(rows.Count);
        return rows.Select(row => (row["Sequence"].AsInt64, new HolonReplicaRefillDelivery(row["_id"].AsString, IsFresh(row),
            row["IsDelete"].AsBoolean, row["Records"].AsBsonArray.Select(record => new HolonReplicaRefillRecord(
                Guid.Parse(record["Id"].AsString), record["Version"].AsInt32, Guid.Parse(record["VersionId"].AsString)))
                .ToList()))).ToList();
    }

    // Rows queued before records were listed on them can only be read from their payloads.
    private async Task<List<(long Sequence, HolonReplicaRefillDelivery Delivery)>> ReadUnlistedAsync(string targetId,
        CancellationToken cancellationToken)
    {
        var filter = Unfinished(targetId);
        filter.Add("Records", new BsonDocument("$exists", false));
        var rows = await Deliveries.Find(filter).Limit(MaximumRefillDeliveries + 1)
            .ToListAsync(cancellationToken).ConfigureAwait(false);
        Bound(rows.Count);
        return rows.Select(row =>
        {
            MongoHolonReplicationOutbox.ValidatePayload(row, Guid.ParseExact(row["OperationId"].AsString, "D"));
            var delivery = CommittedHolonReplicaPayload.ReadForTarget(row["PayloadJson"].AsString, targetId);
            var records = HolonGraphWritePlan.Create(delivery.Roots, delivery.SaveChildren, delivery.Recursive,
                    delivery.MaxChildDepth, 0).Nodes
                .Select(node => new HolonReplicaRefillRecord(node.Snapshot.Id, node.Snapshot.Version, node.Snapshot.VersionId))
                .ToList();
            return (row["Sequence"].AsInt64, new HolonReplicaRefillDelivery(row["_id"].AsString, IsFresh(row),
                delivery.Operation != Core.Interfaces.ConditionalHolonOperation.Save, records));
        }).ToList();
    }

    private static void Bound(int rows)
    {
        if (rows > MaximumRefillDeliveries)
            throw new InvalidOperationException("Too many unfinished deliveries to refill safely; the copy stays incomplete.");
    }

    public async Task<bool> SaveRefillAsync(CosmicStorageIdentity source, CosmicStorageIdentity file, HolonReplicaRefillState state,
        IReadOnlyCollection<string> coveredRowIds, bool filled, CancellationToken cancellationToken = default)
    {
        var run = state.RunId.ToString("D");
        var set = new BsonDocument {
            { "RefillAfter", state.After.ToString("D") }, { "RefillCopyPhase", state.CopyOnlyPhase },
            { "RefillFailed", state.Failed }, { "RefillNotBeforeUtcTicks", state.NotBeforeUtc.Ticks },
            { "RefillCopyOnly", new BsonArray(state.CopyOnly.Select(value => value.ToString("D"))) },
            { "RefillNotVerified", new BsonArray(state.NotVerified.Select(value => value.ToString("D"))) } };
        var update = new BsonDocument("$set", set);
        if (filled)
        {
            set["Filled"] = true;
            update["$unset"] = new BsonDocument { { "RefillId", "" }, { "Unchecked", "" }, { "RefillWaitingSinceUtcTicks", "" } };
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

    public async Task<IReadOnlyList<Guid>> ReadUnservedRecordsAsync(CosmicStorageIdentity source, CosmicStorageIdentity file,
        CancellationToken cancellationToken = default)
    {
        var row = await Approvals.Find(new BsonDocument("_id", MongoDestinationBindings.FileId(source, file)))
            .SingleOrDefaultAsync(cancellationToken).ConfigureAwait(false);
        return row == null ? new List<Guid>() : Ids(row, "RefillCopyOnly").Union(Ids(row, "RefillNotVerified")).ToList();
    }
}
