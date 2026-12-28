using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using MongoDB.Bson;
using MongoDB.Driver;
using NextGenSoftware.OASIS.API.Core.Configuration;
using NextGenSoftware.OASIS.API.Core.Enums;
using NextGenSoftware.OASIS.API.Core.Interfaces;
using NextGenSoftware.OASIS.Common;
using NextGenSoftware.OASIS.Providers.Shared.KeyValueStorage;

namespace NextGenSoftware.OASIS.API.Providers.MongoDBOASIS;

public sealed partial class MongoHolonReplicationOutbox : IHolonReplicationUnfinishedRecords
{
    private const string CaughtUpCollection = "CosmicReplicaCaughtUp";

    public Task<OASISResult<HolonReplicationUnfinished>> ReadUnfinishedRecordsAsync(CosmicStorageIdentity target,
        int maximumObligations, CancellationToken cancellationToken = default)
        => Observe(async session => {
            ArgumentNullException.ThrowIfNull(target);
            if (maximumObligations < 1) throw new ArgumentOutOfRangeException(nameof(maximumObligations));
            var prefix = "hyperdrive-target-v2:" + target.Authority + ":";
            var unbound = HolonReplicationRoutes.TargetId(target.Authority);
            var filter = new BsonDocument { { "DeliveryState", new BsonDocument("$ne", "Completed") },
                { "$or", new BsonArray { new BsonDocument("TargetId", unbound), new BsonDocument("TargetId",
                    new BsonDocument("$regex", "^" + System.Text.RegularExpressions.Regex.Escape(prefix))) } } };
            var query = session == null ? _rows.Find(filter) : _rows.Find(session, filter);
            var records = new HashSet<Guid>();
            var complete = true;
            var mine = 0;
            // Obligations for other hosts' files are passed over, one route at a time, without using up the limit.
            var others = new HashSet<string>(StringComparer.Ordinal);
            using var cursor = await query.Sort(new BsonDocument("Sequence", 1)).ToCursorAsync(cancellationToken).ConfigureAwait(false);
            while (complete && await cursor.MoveNextAsync(cancellationToken).ConfigureAwait(false))
            foreach (var row in cursor.Current)
            {
                var targetId = row["TargetId"].AsString;
                if (others.Contains(targetId)) continue;
                try
                {
                    var route = ValidatePayload(row, ValidateRow(row).Operation);
                    if (route == null) { complete = false; break; }
                    if (route.TargetStorage.BindingFingerprint != target.BindingFingerprint) { others.Add(targetId); continue; }
                    if (++mine > maximumObligations) { complete = false; break; }
                    records.UnionWith(HolonDeliveryOrdering.Records(row["PayloadJson"].AsString, targetId));
                }
                catch (InvalidDataException) { complete = false; break; }
            }
            // A change received from another store and not queued onward may be missing from that replica.
            if (complete)
            {
                var elsewhere = new BsonDocument {
                    { "SourceId", new BsonDocument("$ne", HolonReplicationRouteBinding.NativeSourceId(target)) },
                    { "Forwarded", new BsonDocument("$ne", true) } };
                var heads = _database.GetCollection<BsonDocument>("CosmicReplicaHead");
                var found = session == null ? heads.Find(elsewhere) : heads.Find(session, elsewhere);
                var received = await found.Project<BsonDocument>(new BsonDocument("_id", 1)).Limit(maximumObligations + 1)
                    .ToListAsync(cancellationToken).ConfigureAwait(false);
                if (received.Count > maximumObligations) complete = false;
                else records.UnionWith(received.Select(head => Guid.Parse(head["_id"].AsString)));
            }
            return new OASISResult<HolonReplicationUnfinished>(new HolonReplicationUnfinished(records, complete));
        }, cancellationToken);

    /// <summary>This instance must be bound to the replica store: the binding check shares the write's transaction.</summary>
    internal Task<OASISResult<bool>> ConfirmCaughtUpAsync(HolonReplicationRouteBinding route, DateTime confirmedAtUtc,
        HolonReplicationUnfinished unfinished, CancellationToken cancellationToken)
        => Mutate(async session => {
            var marks = _database.GetCollection<BsonDocument>(CaughtUpCollection);
            var filter = new BsonDocument("_id", route.SourceStorage.Authority.ToString());
            var existing = await marks.Find(session, filter).SingleOrDefaultAsync(cancellationToken).ConfigureAwait(false);
            if (existing != null && Ticks(existing, "ConfirmedAtUtcTicks") > confirmedAtUtc.Ticks)
                return (new OASISResult<bool>(true), false);
            await marks.ReplaceOneAsync(session, filter, new BsonDocument {
                    { "_id", route.SourceStorage.Authority.ToString() },
                    { "SourceBinding", route.SourceStorage.BindingFingerprint },
                    { "TargetBinding", route.TargetStorage.BindingFingerprint },
                    { "ConfirmedAtUtcTicks", confirmedAtUtc.Ticks },
                    { "IsComplete", unfinished.IsComplete },
                    { "Records", new BsonArray(unfinished.Records.Select(id => id.ToString("D"))) } },
                new ReplaceOptions { IsUpsert = true }, cancellationToken).ConfigureAwait(false);
            return (new OASISResult<bool>(true), true);
        }, cancellationToken, () => {
            ArgumentNullException.ThrowIfNull(unfinished);
            if (_expectedSource == null || route.TargetStorage.BindingFingerprint != _expectedSource.BindingFingerprint)
                throw new ArgumentException("This store is not the route's target.", nameof(route));
            if (confirmedAtUtc.Kind != DateTimeKind.Utc)
                throw new ArgumentException("A UTC confirmation time is required.", nameof(confirmedAtUtc));
        });

    internal Task<OASISResult<HolonReplicaCaughtUpMark>> ReadCaughtUpMarkAsync(ProviderType sourceAuthority,
        CancellationToken cancellationToken)
        => Observe(async session => {
            var marks = _database.GetCollection<BsonDocument>(CaughtUpCollection);
            var filter = new BsonDocument("_id", sourceAuthority.ToString());
            var query = session == null ? marks.Find(filter) : marks.Find(session, filter);
            var row = await query.SingleOrDefaultAsync(cancellationToken).ConfigureAwait(false);
            if (row == null) return new OASISResult<HolonReplicaCaughtUpMark> { Message = "This store has no caught-up mark for that source." };
            if (!row.TryGetValue("SourceBinding", out var source) || !source.IsString
                || !row.TryGetValue("TargetBinding", out var target) || !target.IsString
                || !row.TryGetValue("IsComplete", out var complete) || !complete.IsBoolean
                || !row.TryGetValue("Records", out var records) || !records.IsBsonArray)
                throw new InvalidDataException("Invalid caught-up mark.");
            return new OASISResult<HolonReplicaCaughtUpMark>(new HolonReplicaCaughtUpMark(sourceAuthority, source.AsString,
                target.AsString, new DateTime(Ticks(row, "ConfirmedAtUtcTicks"), DateTimeKind.Utc),
                new HolonReplicationUnfinished(records.AsBsonArray.Select(id => Guid.Parse(id.AsString)), complete.AsBoolean)));
        }, cancellationToken);
}
