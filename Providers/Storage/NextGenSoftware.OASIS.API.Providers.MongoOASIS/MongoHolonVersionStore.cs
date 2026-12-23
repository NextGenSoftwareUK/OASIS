using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Linq;
using System.Security.Cryptography;
using System.Threading;
using System.Threading.Tasks;
using MongoDB.Bson;
using MongoDB.Driver;

namespace NextGenSoftware.OASIS.API.Providers.MongoDBOASIS;

/// <summary>
/// Revision history of one native record family, kept OUTSIDE the record so the record stays bounded
/// (a document is limited to 16 MB; an embedded archive grew by a full snapshot per save).
/// One document per archived revision lives in a sibling collection of the same database, named
/// "&lt;family&gt;_versions": <c>_id</c> = "&lt;native _id&gt;:&lt;sha256 of the snapshot&gt;", <c>Key</c> = the native _id of the
/// record, <c>Version</c> = its logical version, <c>sha256</c> and <c>bson</c> = the exact snapshot. The _id makes a
/// write idempotent: the same observed revision always maps to the same version record.
/// </summary>
internal static class MongoHolonVersionStore
{
    internal const string Suffix = "_versions";
    /// <summary>Carries the pending version record on a replacement document from Stage to the writer.
    /// A top-level "$" field is rejected by MongoDB, so a writer that forgets to flush fails loudly instead of losing history.</summary>
    internal const string PendingField = "$oasisPendingVersion";
    private static readonly ConcurrentDictionary<string, bool> Indexed = new(StringComparer.Ordinal);

    // Per database, from OASIS DNA (RevisionHistoryVersionsToKeep). Absent or 0 keeps every version.
    private static readonly ConcurrentDictionary<string, int> Retention = new(StringComparer.Ordinal);

    internal static void SetRetention(string databaseName, int versionsToKeep)
    {
        if (versionsToKeep < 0) throw new ArgumentOutOfRangeException(nameof(versionsToKeep), "RevisionHistoryVersionsToKeep cannot be negative.");
        Retention[databaseName] = versionsToKeep;
    }

    /// <summary>The filter for version records that fall outside the retention of this write, or null when nothing may be removed.</summary>
    internal static BsonDocument Expired(string databaseName, BsonDocument entry)
    {
        if (!Retention.TryGetValue(databaseName, out var keep) || keep == 0) return null;
        // A sealed chain is verified from its first version, so none of it may be removed.
        if (entry["bson"].AsBsonDocument.Contains(MongoHolonSeal.SealField)) return null;
        var newestExpired = entry["Version"].AsInt32 - keep;
        return newestExpired < 0 ? null
            : new BsonDocument { { "Key", entry["Key"] }, { "Version", new BsonDocument("$lte", newestExpired) } };
    }

    internal static string VersionsName(string familyCollection) => familyCollection + Suffix;

    internal static IMongoCollection<BsonDocument> For(IMongoCollection<BsonDocument> family)
        => family.Database.GetCollection<BsonDocument>(VersionsName(family.CollectionNamespace.CollectionName))
            .WithWriteConcern(WriteConcern.WMajority.With(journal: true));

    internal static string Sha(BsonDocument snapshot) => Convert.ToHexString(SHA256.HashData(snapshot.ToBson()));

    internal static BsonDocument NewEntry(BsonDocument snapshot, BsonValue key, int version)
    {
        var digest = Sha(snapshot);
        return new BsonDocument
        {
            { "_id", key.ToString() + ":" + digest }, { "Key", key }, { "Version", version },
            { "sha256", digest }, { "bson", snapshot }
        };
    }

    internal static void Attach(BsonDocument replacement, BsonDocument entry) => replacement[PendingField] = entry;

    /// <summary>The pending version record of a replacement (not removed), for validation before the write.</summary>
    internal static IEnumerable<BsonDocument> PeekPending(BsonDocument replacement)
        => replacement.TryGetValue(PendingField, out var pending) ? new[] { pending.AsBsonDocument } : Array.Empty<BsonDocument>();

    internal static BsonDocument TakePending(BsonDocument replacement)
    {
        if (!replacement.TryGetValue(PendingField, out var pending)) return null;
        replacement.Remove(PendingField);
        return pending.AsBsonDocument;
    }

    /// <summary>Creates the version collections before any transaction writes them: a collection first created while a
    /// transaction is open (by the lazy index below, outside its session) makes that transaction's commit fail.</summary>
    internal static void EnsureFamilies(IMongoDatabase database)
    {
        foreach (var family in Families)
            EnsureIndex(For(database.GetCollection<BsonDocument>(family)));
    }

    private static readonly string[] Families = { "Holon", "Avatar", "AvatarDetail" };

    private static void EnsureIndex(IMongoCollection<BsonDocument> versions)
    {
        var name = versions.Database.DatabaseNamespace.DatabaseName + "." + versions.CollectionNamespace.CollectionName;
        if (Indexed.ContainsKey(name)) return;
        versions.Indexes.CreateOne(new CreateIndexModel<BsonDocument>(
            new BsonDocumentIndexKeysDefinition<BsonDocument>(new BsonDocument { { "Key", 1 }, { "Version", 1 } })));
        Indexed[name] = true;
    }

    /// <summary>Writes the pending version record (if any) and removes it from the replacement. Idempotent upsert by _id; call BEFORE the record's own replace.</summary>
    internal static async Task FlushAsync(IMongoCollection<BsonDocument> family, BsonDocument replacement, IClientSessionHandle session = null, CancellationToken token = default)
    {
        var entry = TakePending(replacement);
        if (entry == null) return;
        var versions = For(family);
        EnsureIndex(versions);
        var filter = new BsonDocument("_id", entry["_id"]);
        var options = new ReplaceOptions { IsUpsert = true };
        var written = session != null ? await versions.ReplaceOneAsync(session, filter, entry, options, token).ConfigureAwait(false)
            : await versions.ReplaceOneAsync(filter, entry, options, token).ConfigureAwait(false);
        if (!written.IsAcknowledged) throw new System.IO.InvalidDataException("Mongo version record was not acknowledged.");
        var expired = Expired(family.Database.DatabaseNamespace.DatabaseName, entry);
        if (expired == null) return;
        if (session != null) await versions.DeleteManyAsync(session, expired, cancellationToken: token).ConfigureAwait(false);
        else await versions.DeleteManyAsync(expired, token).ConfigureAwait(false);
    }

    /// <summary>Writes already-taken pending version records (bulk import transactions), idempotent by _id.</summary>
    internal static async Task FlushEntriesAsync(IMongoCollection<BsonDocument> family, IEnumerable<BsonDocument> entries, IClientSessionHandle session, CancellationToken token = default)
    {
        var list = entries.ToList();
        if (list.Count == 0) return;
        var versions = For(family);
        EnsureIndex(versions);
        foreach (var entry in list)
        {
            var filter = new BsonDocument("_id", entry["_id"]);
            var written = await versions.ReplaceOneAsync(session, filter, entry, new ReplaceOptions { IsUpsert = true }, token).ConfigureAwait(false);
            if (!written.IsAcknowledged) throw new System.IO.InvalidDataException("Mongo version record was not acknowledged.");
            var expired = Expired(family.Database.DatabaseNamespace.DatabaseName, entry);
            if (expired != null) await versions.DeleteManyAsync(session, expired, cancellationToken: token).ConfigureAwait(false);
        }
    }

    internal static void Flush(IMongoCollection<BsonDocument> family, BsonDocument replacement, IClientSessionHandle session = null, CancellationToken token = default)
    {
        var entry = TakePending(replacement);
        if (entry == null) return;
        var versions = For(family);
        EnsureIndex(versions);
        var filter = new BsonDocument("_id", entry["_id"]);
        var options = new ReplaceOptions { IsUpsert = true };
        var written = session != null ? versions.ReplaceOne(session, filter, entry, options, token) : versions.ReplaceOne(filter, entry, options, token);
        if (!written.IsAcknowledged) throw new System.IO.InvalidDataException("Mongo version record was not acknowledged.");
        var expired = Expired(family.Database.DatabaseNamespace.DatabaseName, entry);
        if (expired == null) return;
        if (session != null) versions.DeleteMany(session, expired, cancellationToken: token);
        else versions.DeleteMany(expired, token);
    }

    /// <summary>Every version record of the given native record keys, grouped by key.</summary>
    internal static async Task<ILookup<BsonValue, BsonDocument>> LoadAsync(IMongoCollection<BsonDocument> family, IEnumerable<BsonValue> keys,
        IClientSessionHandle session = null, CancellationToken token = default)
    {
        var list = keys.Distinct().ToList();
        if (list.Count == 0) return Array.Empty<BsonDocument>().ToLookup(row => row["Key"]);
        var versions = For(family);
        var filter = new BsonDocument("Key", new BsonDocument("$in", new BsonArray(list)));
        var rows = session != null ? await versions.Find(session, filter).ToListAsync(token).ConfigureAwait(false)
            : await versions.Find(filter).ToListAsync(token).ConfigureAwait(false);
        return rows.ToLookup(row => row["Key"]);
    }

    internal static ILookup<BsonValue, BsonDocument> Load(IMongoCollection<BsonDocument> family, IEnumerable<BsonValue> keys, IClientSessionHandle session = null)
    {
        var list = keys.Distinct().ToList();
        if (list.Count == 0) return Array.Empty<BsonDocument>().ToLookup(row => row["Key"]);
        var versions = For(family);
        var filter = new BsonDocument("Key", new BsonDocument("$in", new BsonArray(list)));
        var rows = session != null ? versions.Find(session, filter).ToList() : versions.Find(filter).ToList();
        return rows.ToLookup(row => row["Key"]);
    }

    internal static async Task<List<BsonDocument>> LoadOneAsync(IMongoCollection<BsonDocument> family, BsonValue key, CancellationToken token = default)
        => (await LoadAsync(family, new[] { key }, null, token).ConfigureAwait(false))[key].ToList();

    /// <summary>Removes every version record of one native record (purge, hard delete). Returns how many were removed.</summary>
    internal static async Task<long> DeleteAsync(IMongoCollection<BsonDocument> family, BsonValue key, IClientSessionHandle session = null, CancellationToken token = default)
    {
        var versions = For(family);
        var filter = new BsonDocument("Key", key);
        var removed = session != null ? await versions.DeleteManyAsync(session, filter, cancellationToken: token).ConfigureAwait(false)
            : await versions.DeleteManyAsync(filter, cancellationToken: token).ConfigureAwait(false);
        return removed.DeletedCount;
    }
}
