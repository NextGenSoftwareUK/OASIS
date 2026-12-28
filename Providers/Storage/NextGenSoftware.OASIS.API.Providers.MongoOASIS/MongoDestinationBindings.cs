using System;
using System.Collections.Generic;
using System.Linq;
using System.IO;
using System.Threading;
using System.Threading.Tasks;
using MongoDB.Bson;
using MongoDB.Driver;
using NextGenSoftware.Logging;
using NextGenSoftware.OASIS.Common;
using NextGenSoftware.OASIS.API.Core.Configuration;
using NextGenSoftware.OASIS.API.Core.Enums;
using NextGenSoftware.OASIS.API.Core.Interfaces;
using NextGenSoftware.OASIS.Providers.Shared.KeyValueStorage;

namespace NextGenSoftware.OASIS.API.Providers.MongoDBOASIS;

/// <summary>Reads and approves physical destinations inside the source owner's native transaction.</summary>
internal static class MongoDestinationBindings
{
    private const int MaximumReplicaFiles = 128;
    // A redeployed host's old container may run a little while after the new one starts.
    private static readonly TimeSpan RedeployOverlap = TimeSpan.FromHours(1);
    private static readonly System.Collections.Concurrent.ConcurrentDictionary<string, bool> Warned = new();

    private static string Key(CosmicStorageIdentity source, ProviderType target)
        => source.BindingFingerprint + ":" + target;

    private static IEnumerable<string> FileKeys(CosmicStorageIdentity source, IEnumerable<string> fileBindings)
        => PerHostStores.SelectMany(type => (fileBindings ?? Enumerable.Empty<string>())
            .Select(binding => Key(source, type) + ":" + binding));

    private static IEnumerable<ProviderType> PerHostStores
        => Enum.GetValues<ProviderType>().Where(HolonReplicationRoutes.IsPerHostStore);

    /// <summary>A write that does not queue for a registered file leaves that file incomplete, unless the file is named
    /// in <paramref name="holders"/> as already having the change.</summary>
    internal static async Task UnfillMissedAsync(IMongoDatabase database, IClientSessionHandle session,
        HolonReplicationEnrollment enrollment, CancellationToken token, IReadOnlyCollection<string> holders = null)
    {
        var approvals = database.GetCollection<BsonDocument>("CosmicDestinationBinding");
        foreach (var group in enrollment.NativeRoutes.GroupBy(route => route.SourceStorage.BindingFingerprint))
        {
            var source = group.First().SourceStorage;
            // A tracked server store has one approval. A write that neither queues for it nor knows it already has the
            // change leaves it incomplete.
            foreach (var server in TrackedServers)
            {
                if (group.Any(route => route.TargetStorage.Authority == server)) continue;
                var row = await approvals.Find(session, new BsonDocument("_id", Key(source, server)))
                    .SingleOrDefaultAsync(token).ConfigureAwait(false);
                if (row == null || holders != null && holders.Contains(TargetBinding(row, source, server))) continue;
                await approvals.UpdateOneAsync(session, new BsonDocument { { "_id", Key(source, server) },
                    { "$or", CompleteOrFilling() } }, Unfill(), cancellationToken: token).ConfigureAwait(false);
            }
            foreach (var target in PerHostStores)
            {
                var queued = new BsonArray(FileKeys(source, group.Where(route => route.TargetStorage.Authority == target)
                    .Select(route => route.TargetStorage.BindingFingerprint).Concat(holders ?? Array.Empty<string>())));
                await approvals.UpdateManyAsync(session, new BsonDocument {
                        { "_id", new BsonDocument { { "$regex", "^" + System.Text.RegularExpressions.Regex.Escape(Key(source, target)) + ":" },
                            { "$nin", queued } } },
                        { "$or", CompleteOrFilling() } },
                    Unfill(), cancellationToken: token).ConfigureAwait(false);
            }
        }
    }

    private static IEnumerable<ProviderType> TrackedServers
        => Enum.GetValues<ProviderType>().Where(HolonReplicaRefill.IsTrackedServerStore);

    private static string TargetBinding(BsonDocument row, CosmicStorageIdentity source, ProviderType target)
        => HolonDestinationBindingRecord.Read(row["RecordJson"].AsString, row["RecordDigest"].AsString, source, target)
            .Route.TargetStorage.BindingFingerprint;

    private static BsonDocument SequenceId() => new BsonDocument("_id", "primary-holon-outbox-v1");
    private static BsonDocument UnqueuedIncrement() => new BsonDocument("$inc", new BsonDocument("Unqueued", 1L));
    // A file being filled has a run id; clearing it makes that run start again.
    private static BsonDocument Unfill() => new BsonDocument {
        { "$set", new BsonDocument("Filled", false) }, { "$unset", new BsonDocument("RefillId", "") } };
    private static BsonArray CompleteOrFilling() => new BsonArray {
        new BsonDocument("Filled", true), new BsonDocument("RefillId", new BsonDocument("$exists", true)) };

    /// <summary>Files that are complete or being filled: a write that queues nothing must mark both.</summary>
    private static BsonDocument FilledFiles(IEnumerable<string> except = null) => new BsonDocument {
        { "_id", new BsonDocument { { "$regex", ":(" + string.Join("|", PerHostStores) + "):|:("
                + string.Join("|", TrackedServers) + ")$" },
            { "$nin", new BsonArray(except ?? Enumerable.Empty<string>()) } } },
        { "$or", CompleteOrFilling() } };

    internal static string FileId(CosmicStorageIdentity source, CosmicStorageIdentity file)
        => HolonReplicationRoutes.IsPerHostStore(file.Authority)
            ? Key(source, file.Authority) + ":" + file.BindingFingerprint : Key(source, file.Authority);

    /// <summary>Commits the file as being filled, with a fresh run id, before anything is checked or copied. It updates the
    /// document every enrolled or unqueued write in a transaction updates, so one that overlaps is retried and sees it.</summary>
    internal static async Task<bool> BeginFillingAsync(IMongoDatabase database, string fileId, string run,
        bool takeOver, CancellationToken token)
    {
        using var session = await database.Client.StartSessionAsync(cancellationToken: token).ConfigureAwait(false);
        session.StartTransaction(new TransactionOptions(readConcern: ReadConcern.Snapshot,
            writeConcern: WriteConcern.WMajority.With(journal: true)));
        await database.GetCollection<BsonDocument>("CosmicHolonOutboxSequence").UpdateOneAsync(session, SequenceId(),
            new BsonDocument("$inc", new BsonDocument("Registrations", 1L)), new UpdateOptions { IsUpsert = true }, token)
            .ConfigureAwait(false);
        // Every new run id starts from the beginning, so no run continues from another's position.
        var set = new BsonDocument { { "RefillId", run }, { "RefillAfter", Guid.Empty.ToString("D") },
            { "RefillCopyPhase", false }, { "RefillFailed", 0 }, { "RefillCopyOnly", new BsonArray() },
            { "RefillNotVerified", new BsonArray() } };
        var filter = new BsonDocument { { "_id", fileId },
            { "Filled", new BsonDocument("$ne", true) }, { "Retired", new BsonDocument("$ne", true) } };
        // A refill keeps the run it has. The registration check takes over a run a stopped process left.
        if (!takeOver) filter.Add("RefillId", new BsonDocument("$exists", false));
        var begun = await database.GetCollection<BsonDocument>("CosmicDestinationBinding").UpdateOneAsync(session,
            filter, new BsonDocument("$set", set), cancellationToken: token).ConfigureAwait(false);
        await session.CommitTransactionAsync(token).ConfigureAwait(false);
        return begun.MatchedCount == 1;
    }

    /// <summary>A newly registered file is complete only when the main store is empty. The check is made after the file is
    /// committed as being filled, and counts only if no write cleared that run in the meantime.</summary>
    internal static async Task FillIfEmptyAsync(IMongoDatabase database, string fileId, CancellationToken token)
    {
        var approvals = database.GetCollection<BsonDocument>("CosmicDestinationBinding");
        for (var attempt = 0; attempt < 3; attempt++)
        {
            var run = Guid.NewGuid().ToString("D");
            if (!await approvals.Find(new BsonDocument { { "_id", fileId }, { "Unchecked", true } }).Limit(1)
                    .AnyAsync(token).ConfigureAwait(false)) return;
            if (!await BeginFillingAsync(database, fileId, run, true, token).ConfigureAwait(false)) return;
            var empty = !await database.GetCollection<BsonDocument>(Repositories.MongoDbContext.HolonCollectionName)
                    .Find(new BsonDocument()).Limit(1).AnyAsync(token).ConfigureAwait(false)
                && !await database.GetCollection<BsonDocument>("CosmicWriteReceipt")
                    .Find(new BsonDocument()).Limit(1).AnyAsync(token).ConfigureAwait(false);
            var update = new BsonDocument("$unset", new BsonDocument { { "RefillId", "" }, { "Unchecked", "" } });
            if (empty) update["$set"] = new BsonDocument("Filled", true);
            var done = await approvals.UpdateOneAsync(new BsonDocument { { "_id", fileId }, { "RefillId", run },
                    { "Retired", new BsonDocument("$ne", true) } }, update, cancellationToken: token).ConfigureAwait(false);
            if (done.MatchedCount == 1) return;
        }
    }

    /// <summary>A write that queues nothing leaves every registered file incomplete, except those of
    /// <paramref name="source"/> named in <paramref name="holders"/> as already having the change. It also updates the
    /// document a file registration updates, so of two that overlap one is retried and sees the other.</summary>
    internal static async Task UnfillUnqueuedAsync(IMongoDatabase database, IClientSessionHandle session,
        CancellationToken token, CosmicStorageIdentity source = null, IReadOnlyCollection<string> holders = null)
    {
        await database.GetCollection<BsonDocument>("CosmicHolonOutboxSequence").UpdateOneAsync(session,
            SequenceId(), UnqueuedIncrement(), new UpdateOptions { IsUpsert = true }, token).ConfigureAwait(false);
        await database.GetCollection<BsonDocument>("CosmicDestinationBinding").UpdateManyAsync(session,
            FilledFiles(source == null ? null : FileKeys(source, holders)), Unfill(), cancellationToken: token)
            .ConfigureAwait(false);
    }

    /// <summary>Whether any registered file, other than those named, still counts as complete. Only then has a write
    /// that queues nothing anything to mark.</summary>
    internal static Task<bool> HasFilledFileAsync(IMongoDatabase database, IClientSessionHandle session,
        CancellationToken token)
        => database.GetCollection<BsonDocument>("CosmicDestinationBinding").Find(session, FilledFiles()).Limit(1)
            .AnyAsync(token);

    /// <summary>The same, outside a transaction, for a write that queues nothing and does not mark inside its own. It
    /// writes nothing while no file counts as complete. A save calls it before writing and again after, so a file that
    /// registers in between is still marked. Committed on its own, so a write that then fails only leaves files marked
    /// that did not need to be.</summary>
    internal static async Task MarkUnqueuedWriteAsync(IMongoDatabase database, CancellationToken token = default)
    {
        if (!await database.GetCollection<BsonDocument>("CosmicDestinationBinding").Find(FilledFiles()).Limit(1)
                .AnyAsync(token).ConfigureAwait(false)) return;
        await database.GetCollection<BsonDocument>("CosmicHolonOutboxSequence").UpdateOneAsync(
            SequenceId(), UnqueuedIncrement(), new UpdateOptions { IsUpsert = true }, token).ConfigureAwait(false);
        await database.GetCollection<BsonDocument>("CosmicDestinationBinding").UpdateManyAsync(
            FilledFiles(), Unfill(), cancellationToken: token).ConfigureAwait(false);
    }

    internal static void MarkUnqueuedWrite(IMongoDatabase database)
    {
        if (!database.GetCollection<BsonDocument>("CosmicDestinationBinding").Find(FilledFiles()).Limit(1).Any()) return;
        database.GetCollection<BsonDocument>("CosmicHolonOutboxSequence").UpdateOne(
            SequenceId(), UnqueuedIncrement(), new UpdateOptions { IsUpsert = true });
        database.GetCollection<BsonDocument>("CosmicDestinationBinding").UpdateMany(FilledFiles(), Unfill());
    }

    /// <summary>Every destination approved for this source that has not been retired.</summary>
    internal static async Task<IReadOnlyList<HolonReplicationRouteBinding>> ReadApprovedAsync(IMongoDatabase database,
        IClientSessionHandle session, CosmicStorageIdentity source, CancellationToken token)
    {
        var approvals = database.GetCollection<BsonDocument>("CosmicDestinationBinding");
        var prefix = "^" + System.Text.RegularExpressions.Regex.Escape(source.BindingFingerprint) + ":";
        var files = prefix + "(" + string.Join("|", PerHostStores) + "):";
        var rows = await approvals.Find(session, new BsonDocument {
                { "_id", new BsonDocument("$regex", files) }, { "Retired", new BsonDocument("$ne", true) } })
            .Sort(new BsonDocument { { "LastSeenUtcTicks", -1 }, { "_id", 1 } }).Limit(MaximumReplicaFiles)
            .ToListAsync(token).ConfigureAwait(false);
        // Server stores have no last-seen time and there is one of each, so the limit on files never drops them.
        rows.AddRange(await approvals.Find(session, new BsonDocument("$and", new BsonArray {
                new BsonDocument("_id", new BsonDocument("$regex", prefix)),
                new BsonDocument("_id", new BsonDocument("$not", new BsonRegularExpression(files))) }))
            .ToListAsync(token).ConfigureAwait(false));
        return rows.Select(row =>
        {
            var parts = row["_id"].AsString.Split(':');
            if (parts.Length < 2 || !Enum.TryParse(parts[1], out ProviderType target)
                || !row.TryGetValue("RecordJson", out var json) || !json.IsString
                || !row.TryGetValue("RecordDigest", out var digest) || !digest.IsString)
                throw new InvalidDataException("Invalid native destination approval record.");
            return HolonDestinationBindingRecord.Read(json.AsString, digest.AsString, source, target).Route;
        }).ToList();
    }

    internal static async Task<HolonReplicaFileState> RenewAsync(IMongoDatabase database, IClientSessionHandle session,
        CosmicStorageIdentity source, CosmicStorageIdentity target, TimeSpan retireAfter, string hostInstanceId, DateTime now,
        CancellationToken token)
    {
        var approvals = database.GetCollection<BsonDocument>("CosmicDestinationBinding");
        if (HolonReplicaRefill.IsTrackedServerStore(target.Authority))
        {
            // Never retired: there is one of it, whatever host delivers to it.
            var server = await approvals.Find(session, new BsonDocument("_id", Key(source, target.Authority)))
                .SingleOrDefaultAsync(token).ConfigureAwait(false);
            return server != null && server.GetValue("Filled", false).ToBoolean()
                && TargetBinding(server, source, target.Authority) == target.BindingFingerprint
                ? HolonReplicaFileState.Filled : HolonReplicaFileState.Unfilled;
        }
        var prefix = "^" + System.Text.RegularExpressions.Regex.Escape(Key(source, target.Authority)) + ":";
        var id = Key(source, target.Authority) + ":" + target.BindingFingerprint;
        await TrackLegacyApprovalAsync(approvals, session, source, target.Authority, now, token).ConfigureAwait(false);
        var own = await approvals.Find(session, new BsonDocument("_id", id)).SingleOrDefaultAsync(token).ConfigureAwait(false);
        var host = string.IsNullOrWhiteSpace(hostInstanceId) ? null : hostInstanceId.Trim();
        long? hostSince = null;
        if (own != null && !own.GetValue("Retired", false).ToBoolean())
        {
            var seen = new BsonDocument("LastSeenUtcTicks", now.Ticks);
            if (host != null)
            {
                if (own.GetValue("HostInstanceId", "").AsString == host) hostSince = own["HostSinceUtcTicks"].ToInt64();
                else
                {
                    hostSince = now.Ticks;
                    seen.Add("HostInstanceId", host);
                    seen.Add("HostSinceUtcTicks", now.Ticks);
                }
            }
            await approvals.UpdateOneAsync(session, new BsonDocument("_id", id), new BsonDocument("$set", seen),
                cancellationToken: token).ConfigureAwait(false);
        }
        // Approvals recorded before files were tracked start their grace period now.
        await approvals.UpdateManyAsync(session, new BsonDocument {
                { "_id", new BsonDocument("$regex", prefix) },
                { "LastSeenUtcTicks", new BsonDocument("$exists", false) } },
            new BsonDocument("$set", new BsonDocument("LastSeenUtcTicks", now.Ticks)), cancellationToken: token).ConfigureAwait(false);
        var unused = new BsonDocument {
                { "_id", new BsonDocument { { "$regex", prefix }, { "$ne", id } } },
                { "LastSeenUtcTicks", new BsonDocument("$lt", now.Subtract(retireAfter).Ticks) },
                { "Retired", new BsonDocument("$ne", true) } };
        // Not being seen is not proof that a file is gone: its host may be switched off, unreachable, or cut off from
        // MongoDB, and it must then catch up in full. A file is retired only when the host it belonged to, by its declared
        // id, has since enrolled this other file in its place.
        var retiring = new List<BsonDocument>();
        foreach (var row in await approvals.Find(session, unused).ToListAsync(token).ConfigureAwait(false))
        {
            if (hostSince != null && row.GetValue("HostInstanceId", "").AsString == host
                && row["LastSeenUtcTicks"].ToInt64() < hostSince.Value + RedeployOverlap.Ticks)
                retiring.Add(row);
            else if (Warned.TryAdd(row["_id"].AsString, true))
                LoggingManager.Log($"Replica file approval {row["_id"].AsString} has not been seen since "
                    + $"{new DateTime(row["LastSeenUtcTicks"].ToInt64(), DateTimeKind.Utc):O}. Nothing shows it was replaced, so it "
                    + "is kept and writes still queue for it. If it is gone for good, retire it with --cosmic-retire-replica-file.",
                    LogType.Warning);
        }
        await approvals.UpdateManyAsync(session,
            new BsonDocument("_id", new BsonDocument("$in", new BsonArray(retiring.Select(row => row["_id"])))),
            new BsonDocument { { "$set", new BsonDocument { { "Retired", true }, { "Filled", false } } },
                { "$unset", new BsonDocument("RefillId", "") } },
            cancellationToken: token).ConfigureAwait(false);
        // Nothing waiting for a retired file can ever be used, and each row holds a full copy. Only rows never
        // started are removed; a held delivery is left for its operator.
        var closed = new BsonArray(retiring.Where(row => row.Contains("RecordJson") && row.Contains("RecordDigest")
                && !row.GetValue("KeepsRows", false).ToBoolean())
            .Select(row => HolonDestinationBindingRecord.Read(row["RecordJson"].AsString, row["RecordDigest"].AsString,
                source, target.Authority).Route.TargetId));
        if (closed.Count > 0)
            await database.GetCollection<BsonDocument>("CosmicHolonOutbox").DeleteManyAsync(session, new BsonDocument {
                    { "TargetId", new BsonDocument("$in", closed) }, { "DeliveryState", "Pending" }, { "AttemptCount", 0 } },
                cancellationToken: token).ConfigureAwait(false);
        if (own == null) return HolonReplicaFileState.Unfilled;
        if (own.GetValue("Retired", false).ToBoolean()) return HolonReplicaFileState.Retired;
        return own.GetValue("Filled", false).ToBoolean() ? HolonReplicaFileState.Filled : HolonReplicaFileState.Unfilled;
    }

    /// <summary>An approval recorded before files were tracked has no file in its key, so it is never retired and every
    /// write queues for that file for good. It moves to its file's key, incomplete, with a fresh grace period. Its
    /// deliveries are kept when it is retired.</summary>
    private static async Task TrackLegacyApprovalAsync(IMongoCollection<BsonDocument> approvals, IClientSessionHandle session,
        CosmicStorageIdentity source, ProviderType target, DateTime now, CancellationToken token)
    {
        var legacy = new BsonDocument("_id", Key(source, target));
        var row = await approvals.Find(session, legacy).SingleOrDefaultAsync(token).ConfigureAwait(false);
        if (row == null) return;
        var file = HolonDestinationBindingRecord.Read(row["RecordJson"].AsString, row["RecordDigest"].AsString,
            source, target).Route.TargetStorage;
        await approvals.InsertOneAsync(session, new BsonDocument { { "_id", FileId(source, file) },
                { "RecordJson", row["RecordJson"] }, { "RecordDigest", row["RecordDigest"] }, { "Filled", false },
                { "LastSeenUtcTicks", now.Ticks }, { "KeepsRows", true } }, cancellationToken: token).ConfigureAwait(false);
        await approvals.DeleteOneAsync(session, legacy, cancellationToken: token).ConfigureAwait(false);
    }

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
        var known = new BsonDocument(keys) { { "Retired", new BsonDocument("$ne", true) } };
        // Never a failure: a save uses the most recently seen files, and every file it does not queue for is marked
        // incomplete in the same transaction.
        var rows = await approvals.Find(session, known)
            .Sort(new BsonDocument { { "LastSeenUtcTicks", -1 }, { "_id", 1 } }).Limit(MaximumReplicaFiles)
            .ToListAsync(token).ConfigureAwait(false);
        // Retired files must never come back from the delivery history below.
        if (rows.Count == 0 && await approvals.Find(session, keys).Limit(1).AnyAsync(token).ConfigureAwait(false))
            return (Array.Empty<HolonReplicationDestinationBinding>(), true);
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
            var tracked = HolonReplicaRefill.IsTracked(target);
            var known = await ReadAllAsync(database, session, source, target, token).ConfigureAwait(false);
            var same = known.Bindings.FirstOrDefault(value =>
                value.Route.TargetStorage.BindingFingerprint == proposed.TargetStorage.BindingFingerprint);
            if (!perHost && same == null && known.Bindings.Count > 0) throw new HolonDestinationRebindRequiredException();
            if (known.Recorded && same != null) continue;
            var fileId = FileId(source, proposed.TargetStorage);
            if (perHost && same == null)
            {
                var approvals = database.GetCollection<BsonDocument>("CosmicDestinationBinding");
                if (await approvals.Find(session, new BsonDocument("_id", fileId)).Limit(1).AnyAsync(token).ConfigureAwait(false))
                    continue; // Retired: it is never registered again.
                if (known.Bindings.Count >= MaximumReplicaFiles)
                    throw new InvalidDataException("Too many replica files in use; unused files have not been retired yet.");
            }
            if (tracked && same == null)
            {
                // A new file or tracked store starts incomplete; FillIfEmptyAsync or a refill completes it after this commits.
                // Every enrolled write updates this document, so one planned before this registration is retried after it.
                await database.GetCollection<BsonDocument>("CosmicHolonOutboxSequence").UpdateOneAsync(session,
                    new BsonDocument("_id", "primary-holon-outbox-v1"),
                    new BsonDocument("$inc", new BsonDocument("Registrations", 1L)),
                    new UpdateOptions { IsUpsert = true }, token).ConfigureAwait(false);
            }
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
                var document = new BsonDocument { { "_id", id }, { "RecordJson", json },
                    { "RecordDigest", HolonDestinationBindingRecord.Digest(json) } };
                if (tracked)
                {
                    document.Add("Filled", false);
                    if (same == null && id == fileId) document.Add("Unchecked", true);
                }
                if (perHost) document.Add("LastSeenUtcTicks", DateTime.UtcNow.Ticks);
                await database.GetCollection<BsonDocument>("CosmicDestinationBinding").InsertOneAsync(session,
                    document, cancellationToken: token).ConfigureAwait(false);
                added++;
            }
        }
        return added;
    }
}
