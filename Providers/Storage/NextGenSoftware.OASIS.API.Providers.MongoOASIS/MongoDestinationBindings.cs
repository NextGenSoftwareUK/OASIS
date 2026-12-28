using System;
using System.Collections.Generic;
using System.Linq;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using MongoDB.Bson;
using MongoDB.Driver;
using NextGenSoftware.OASIS.API.Core.Configuration;
using NextGenSoftware.OASIS.API.Core.Enums;
using NextGenSoftware.OASIS.API.Core.Interfaces;
using NextGenSoftware.OASIS.Providers.Shared.KeyValueStorage;

namespace NextGenSoftware.OASIS.API.Providers.MongoDBOASIS;

/// <summary>Reads and approves physical destinations inside the source owner's native transaction.</summary>
internal static class MongoDestinationBindings
{
    private static string Key(CosmicStorageIdentity source, ProviderType target)
        => source.BindingFingerprint + ":" + target;

    internal static async Task<(HolonReplicationDestinationBinding Binding, bool Recorded)> ReadAsync(
        IMongoDatabase database, IClientSessionHandle session, CosmicStorageIdentity source,
        ProviderType target, CancellationToken token)
    {
        var all = await ReadAllAsync(database, session, source, target, token).ConfigureAwait(false);
        return (all.Bindings.FirstOrDefault(), all.Recorded && all.Bindings.Count > 0);
    }

    /// <summary>One approval for a server store; one per approved file for a per-host store.</summary>
    internal static async Task<(IReadOnlyList<HolonReplicationDestinationBinding> Bindings, bool Recorded)> ReadAllAsync(
        IMongoDatabase database, IClientSessionHandle session, CosmicStorageIdentity source,
        ProviderType target, CancellationToken token)
    {
        var approvals = database.GetCollection<BsonDocument>("CosmicDestinationBinding");
        var key = Key(source, target);
        var keys = new BsonDocument("_id", HolonReplicationRoutes.IsPerHostStore(target)
            ? new BsonDocument("$regex", "^" + System.Text.RegularExpressions.Regex.Escape(key) + "(:|$)")
            : (BsonValue)key);
        var rows = await approvals.Find(session, keys).Sort(new BsonDocument("_id", 1)).Limit(257)
            .ToListAsync(token).ConfigureAwait(false);
        if (rows.Count > 256) throw new InvalidDataException("Too many approved destinations; retire unused files.");
        if (rows.Count > 0)
            return (rows.Select(row =>
            {
                if (!row.TryGetValue("RecordJson", out var json) || !json.IsString
                    || !row.TryGetValue("RecordDigest", out var digest) || !digest.IsString)
                    throw new InvalidDataException("Invalid native destination approval record.");
                return HolonDestinationBindingRecord.Read(json.AsString, digest.AsString, source, target);
            }).ToArray(), true);

        // Upgrade bootstrap reads committed immutable route meaning, never live
        // target metadata. A missing approval is not permission to ignore history.
        var prefix = "hyperdrive-target-v2:" + target + ":";
        var filter = new BsonDocument {
            { "SourceId", HolonReplicationRouteBinding.NativeSourceId(source) },
            { "TargetId", new BsonDocument("$regex", "^" + System.Text.RegularExpressions.Regex.Escape(prefix)) }
        };
        using var cursor = await database.GetCollection<BsonDocument>("CosmicHolonOutbox")
            .Find(session, filter).Sort(new BsonDocument("Sequence", -1)).Limit(257)
            .ToCursorAsync(token).ConfigureAwait(false);
        var count = 0;
        long bytes = 0;
        while (await cursor.MoveNextAsync(token).ConfigureAwait(false))
        foreach (var historical in cursor.Current)
        {
            if (++count > 256 || (bytes += historical.ToBson().LongLength) > 16L * 1024 * 1024)
                throw new InvalidDataException("Destination history exceeds the bootstrap budget; explicit migration is required.");
            if (!historical.TryGetValue("OperationId", out var operationText) || !operationText.IsString
                || !Guid.TryParseExact(operationText.AsString, "D", out var operation) || operation == Guid.Empty)
                throw new InvalidDataException("Invalid historical destination operation identity.");
            var route = MongoHolonReplicationOutbox.ValidatePayload(historical, operation);
            if (route == null) continue; // Older transport contains no native identity proof.
            if (route.SourceStorage.BindingFingerprint != source.BindingFingerprint || route.TargetStorage.Authority != target)
                throw new InvalidDataException("Historical destination descriptor is outside the native source scope.");
            return (new[] { new HolonReplicationDestinationBinding(route, operation, operation) }, false);
        }
        return (Array.Empty<HolonReplicationDestinationBinding>(), false);
    }

    internal static async Task<int> ApproveAsync(IMongoDatabase database, IClientSessionHandle session,
        HolonReplicationEnrollment enrollment, Guid operation, CancellationToken token)
    {
        var added = 0;
        foreach (var proposed in enrollment.NativeRoutes)
        {
            var source = proposed.SourceStorage;
            var target = proposed.TargetStorage.Authority;
            var perHost = HolonReplicationRoutes.IsPerHostStore(target);
            var known = await ReadAllAsync(database, session, source, target, token).ConfigureAwait(false);
            var same = known.Bindings.FirstOrDefault(value =>
                value.Route.TargetStorage.BindingFingerprint == proposed.TargetStorage.BindingFingerprint);
            if (!perHost && same == null && known.Bindings.Count > 0) throw new HolonDestinationRebindRequiredException();
            if (known.Recorded && same != null) continue;
            var records = new List<HolonReplicationDestinationBinding>();
            // A destination known only from history keeps its approval when another file is added.
            if (!known.Recorded) records.AddRange(known.Bindings);
            if (same == null) records.Add(new HolonReplicationDestinationBinding(proposed, operation, operation));
            foreach (var binding in records)
            {
                var json = HolonDestinationBindingRecord.Capture(binding);
                var id = perHost ? Key(source, target) + ":" + binding.Route.TargetStorage.BindingFingerprint : Key(source, target);
                // The unique native _id serializes concurrent first approvals. A losing
                // transaction must fail, never silently replace the winning identity.
                await database.GetCollection<BsonDocument>("CosmicDestinationBinding").InsertOneAsync(session,
                    new BsonDocument { { "_id", id }, { "RecordJson", json },
                        { "RecordDigest", HolonDestinationBindingRecord.Digest(json) } },
                    cancellationToken: token).ConfigureAwait(false);
                added++;
            }
        }
        return added;
    }
}
