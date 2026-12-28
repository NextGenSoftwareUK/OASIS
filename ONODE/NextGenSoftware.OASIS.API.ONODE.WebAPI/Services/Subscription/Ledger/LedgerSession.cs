using System;
using System.Collections.Generic;
using System.Linq;
using System.Linq.Expressions;
using System.Threading;
using System.Threading.Tasks;
using NextGenSoftware.OASIS.API.Core.Holons;
using NextGenSoftware.OASIS.API.Core.Queries;
using NextGenSoftware.OASIS.API.ONODE.WebAPI.Services.OurWorld;

namespace NextGenSoftware.OASIS.API.ONODE.WebAPI.Services.Subscription.Ledger;

/// <summary>
/// One attempt of a ledger unit of work (the replacement for the old <c>IClientSessionHandle</c>). Every record is a typed
/// document <c>T</c> described by a <see cref="LedgerKind{T}"/>. Reads by key return one canonical instance per record
/// (so later reads in the same attempt see this attempt's own writes); queries read committed data only. Nothing is written
/// until <see cref="LedgerStore.RunAsync{T}"/> commits, and only documents passed to Insert, Replace or Delete are written,
/// exactly like the Mongo operations they replace. Sessions are single-threaded.
/// </summary>
public sealed class LedgerSession
{
    public const int DefaultMaximumRows = 10000;
    private readonly OurWorldHolonStore store;
    private readonly OurWorldHolonStore.HolonUnit unit;
    private readonly Dictionary<Guid, Entry> byId = new();
    private readonly Dictionary<object, Entry> byValue = new(ReferenceEqualityComparer.Instance);
    private readonly HashSet<(string Kind, string Scope)> declared = new();
    private const int MembershipValues = 128;
    private readonly HashSet<Guid> absent = new();
    private readonly Dictionary<Guid, Holon> preloaded = new();

    private sealed class Entry
    {
        public ILedgerKind Kind;
        public Holon Holon;
        public object Value;
        public bool Deleted;
    }

    internal LedgerSession(OurWorldHolonStore store, OurWorldHolonStore.HolonUnit unit) { this.store = store; this.unit = unit; }

    /// <summary>True when something was inserted, replaced or deleted in this attempt.</summary>
    public bool HasChanges => unit.HasChanges;

    // ---------------------------------------------------------------- reads

    /// <summary>The record with this natural key, tracked so it can be replaced or deleted, or null when it does not exist
    /// (or was deleted in this attempt).</summary>
    public async Task<T> GetAsync<T>(LedgerKind<T> kind, string key, CancellationToken token = default) where T : class
    {
        var id = kind.IdOf(key);
        if (byId.TryGetValue(id, out var known)) return known.Deleted ? null : (T)known.Value;
        if (absent.Contains(id)) return null;
        if (!preloaded.TryGetValue(id, out var holon)) holon = await unit.Find(id, kind.HolonKind, token);
        return holon == null ? null : Track(kind, holon).Value as T;
    }

    /// <summary>
    /// Reads the records a unit of work is about to use in one query, instead of one query each. It changes nothing:
    /// each record is still asked for with <see cref="GetAsync{T}"/>, which then needs no further read.
    /// </summary>
    public async Task PreloadAsync(CancellationToken token, params (ILedgerKind Kind, string Key)[] records)
    {
        var wanted = records.Select(r => (r.Kind.HolonKind, Id: r.Kind.IdOf(r.Key)))
            .Where(r => !byId.ContainsKey(r.Id) && !absent.Contains(r.Id) && !preloaded.ContainsKey(r.Id))
            .GroupBy(r => r.Id).ToDictionary(g => g.Key, g => g.First().HolonKind);
        if (wanted.Count == 0) return;
        var ids = wanted.Keys.ToArray();
        // CQL matches against an array of at most this many values.
        foreach (var batch in ids.Chunk(MembershipValues))
        {
            var root = unit.Raw.Linq<Holon>(CosmicQueryTrackingMode.Tracking, batch.Length);
            if (root.IsError) throw new HolonStoreException(root.ErrorCode, root.Message, root.Exception);
            foreach (var holon in await ToHolonsAsync(root.Result.Where(row => batch.Contains(row.Id)), token))
                if (unit.Holds(holon, wanted[holon.Id])) preloaded[holon.Id] = holon;
        }
        foreach (var id in ids)
            if (!preloaded.ContainsKey(id)) absent.Add(id);
    }

    /// <summary>The record with this key, or a new one from <paramref name="create"/> that is inserted (create-only) when the
    /// unit of work commits. Use for upsert-style records such as usage buckets.</summary>
    public async Task<T> GetOrCreateAsync<T>(LedgerKind<T> kind, string key, Func<T> create, CancellationToken token = default) where T : class
    {
        var existing = await GetAsync(kind, key, token);
        if (existing != null) return existing;
        var created = create();
        if (!string.Equals(kind.KeyOf(created), key, StringComparison.Ordinal))
            throw new InvalidOperationException("The created " + kind.Name + " record does not have the requested key.");
        return Insert(kind, created);
    }

    /// <summary>
    /// Committed records of one kind matching <paramref name="filter"/> (a CQL expression over the holon row: use
    /// <c>CosmicQueryMetadata.Value&lt;T&gt;(row, LedgerFields.Key("Field"))</c>). <paramref name="shape"/> adds ordering and
    /// paging (<c>q =&gt; q.OrderByDescending(...).Skip(n).Take(m)</c>). At most <paramref name="maximum"/> (10000) rows are read.
    /// Tracked rows can be replaced or deleted; untracked rows (<paramref name="track"/> false) are read-only snapshots.
    /// </summary>
    public async Task<List<T>> FindAsync<T>(LedgerKind<T> kind, Expression<Func<Holon, bool>> filter = null,
        Func<IQueryable<Holon>, IQueryable<Holon>> shape = null, int maximum = DefaultMaximumRows, bool track = true,
        CancellationToken token = default) where T : class
    {
        var rows = await ToHolonsAsync(Source(kind, filter, shape, track, maximum), token);
        var found = new List<T>(rows.Count);
        foreach (var holon in rows)
        {
            if (byId.TryGetValue(holon.Id, out var known))
            {
                if (!known.Deleted && known.Value is T cached) found.Add(cached);
                continue;
            }
            found.Add(track ? (T)Track(kind, holon).Value : kind.Read(holon));
        }
        return found;
    }

    public async Task<T> FirstOrDefaultAsync<T>(LedgerKind<T> kind, Expression<Func<Holon, bool>> filter = null,
        Func<IQueryable<Holon>, IQueryable<Holon>> shape = null, bool track = true, CancellationToken token = default) where T : class
    {
        Func<IQueryable<Holon>, IQueryable<Holon>> one = q => (shape == null ? q : shape(q)).Take(1);
        return (await FindAsync(kind, filter, one, 1, track, token)).FirstOrDefault();
    }

    public async Task<bool> AnyAsync(ILedgerKind kind, Expression<Func<Holon, bool>> filter = null, CancellationToken token = default)
    {
        var any = await Source(kind, filter, null, false, 1).ToCosmicAnyAsync(token);
        if (any.IsError) throw new HolonStoreException(any.ErrorCode, any.Message, any.Exception);
        return any.Result;
    }

    public async Task<int> CountAsync(ILedgerKind kind, Expression<Func<Holon, bool>> filter = null, CancellationToken token = default)
    {
        var count = await Source(kind, filter, null, false, 1).ToCosmicCountAsync(token);
        if (count.IsError) throw new HolonStoreException(count.ErrorCode, count.Message, count.Exception);
        return count.Result;
    }

    /// <summary>Streams every matching record in pages of <paramref name="pageSize"/> ordered by <paramref name="order"/>
    /// (it must be a TOTAL order, e.g. ThenBy a unique key field, or pages can repeat or skip rows),
    /// so the caller can fold totals in memory with exact decimals without materialising the whole set.
    /// Records are untracked snapshots. Rows inserted while streaming may or may not be seen.</summary>
    public async IAsyncEnumerable<T> StreamAsync<T>(LedgerKind<T> kind, Expression<Func<Holon, bool>> filter,
        Func<IQueryable<Holon>, IOrderedQueryable<Holon>> order, int pageSize = 500,
        [System.Runtime.CompilerServices.EnumeratorCancellation] CancellationToken token = default) where T : class
    {
        if (pageSize < 1 || pageSize > DefaultMaximumRows) throw new ArgumentOutOfRangeException(nameof(pageSize));
        for (int skip = 0; ; skip += pageSize)
        {
            int offset = skip;
            var page = await FindAsync(kind, filter, q => order(q).Skip(offset).Take(pageSize), pageSize, false, token);
            foreach (var row in page) yield return row;
            if (page.Count < pageSize) yield break;
        }
    }

    // --------------------------------------------------------------- writes

    /// <summary>Stages a new record (create-only: if the key already exists the commit fails as a conflict and the
    /// whole unit of work re-runs). Returns the same instance, now tracked.</summary>
    public T Insert<T>(LedgerKind<T> kind, T value) where T : class
    {
        var key = kind.KeyOf(value);
        var id = kind.IdOf(key);
        if (byId.TryGetValue(id, out var known))
            throw new SubscriptionUsageConflictException("The " + kind.Name + " record " + key + " is already part of this unit of work.");
        DeclareUniqueKeys(kind);
        var holon = kind.NewHolon(store, key);
        kind.Write(holon, value);
        unit.Add(holon);
        Remember(new Entry { Kind = kind, Holon = holon, Value = value });
        return value;
    }

    /// <summary>Stages the new state of a record read in this attempt (via GetAsync, GetOrCreateAsync or a tracked
    /// FindAsync). The commit is checked against the revision it was read at. Replacing a record that was just inserted
    /// rewrites its pending document.</summary>
    public void Replace<T>(LedgerKind<T> kind, T value) where T : class
    {
        var entry = Require(kind, value);
        var holon = entry.Holon;
        kind.Write(holon, value);
        if (!holon.IsNewHolon) unit.Update(holon);
    }

    /// <summary>The replacement for <c>ReplaceOne(..., IsUpsert = true)</c> with a freshly built document: stores
    /// <paramref name="value"/> as the new state of the record with its key. If the record exists (or was inserted in this
    /// attempt) it is replaced, checked against the revision it was read at; otherwise it is inserted create-only.
    /// <paramref name="value"/> becomes the tracked instance.</summary>
    public async Task<T> PutAsync<T>(LedgerKind<T> kind, T value, CancellationToken token = default) where T : class
    {
        var existing = await GetAsync(kind, kind.KeyOf(value), token);
        if (existing == null) return Insert(kind, value);
        if (!ReferenceEquals(existing, value))
        {
            var entry = byValue[existing];
            byValue.Remove(existing);
            entry.Value = value;
            byValue[value] = entry;
        }
        Replace(kind, value);
        return value;
    }

    /// <summary>Stages the permanent deletion of a tracked record (releases its unique keys).</summary>
    public void Delete<T>(LedgerKind<T> kind, T value) where T : class
    {
        var entry = Require(kind, value);
        if (entry.Holon.IsNewHolon) throw new InvalidOperationException("A record inserted in this unit of work cannot also be deleted in it.");
        unit.Remove(entry.Holon);
        entry.Deleted = true;
    }

    internal async Task CommitAsync(CancellationToken token)
    {
        if (unit.HasChanges) await unit.Commit(token);
    }

    // ------------------------------------------------------------- internals

    private Entry Require<T>(LedgerKind<T> kind, T value) where T : class
    {
        ArgumentNullException.ThrowIfNull(value);
        if (!byValue.TryGetValue(value, out var entry) || entry.Deleted || !ReferenceEquals(entry.Kind, kind))
            throw new InvalidOperationException("The " + kind.Name + " record was not read or inserted in this unit of work; load it with GetAsync/FindAsync (tracked) first.");
        return entry;
    }

    private Entry Track<T>(LedgerKind<T> kind, Holon holon) where T : class
    {
        DeclareUniqueKeys(kind);
        var entry = new Entry { Kind = kind, Holon = holon, Value = kind.Read(holon) };
        Remember(entry);
        return entry;
    }

    private void Remember(Entry entry)
    {
        byId[entry.Holon.Id] = entry;
        byValue[entry.Value] = entry;
    }

    private IQueryable<Holon> Source(ILedgerKind kind, Expression<Func<Holon, bool>> filter,
        Func<IQueryable<Holon>, IQueryable<Holon>> shape, bool track, int maximum)
    {
        if (maximum < 1 || maximum > DefaultMaximumRows) throw new ArgumentOutOfRangeException(nameof(maximum));
        var root = unit.Raw.Linq<Holon>(track ? CosmicQueryTrackingMode.Tracking : CosmicQueryTrackingMode.NoTracking, maximum);
        if (root.IsError) throw new HolonStoreException(root.ErrorCode, root.Message, root.Exception);
        var holonKind = kind.HolonKind;
        var query = root.Result.Where(row => CosmicQueryMetadata.Value<string>(row, OurWorldHolonStore.KindKey) == holonKind);
        if (filter != null) query = query.Where(filter);
        return shape == null ? query : shape(query);
    }

    private static async Task<IReadOnlyList<Holon>> ToHolonsAsync(IQueryable<Holon> query, CancellationToken token)
    {
        var rows = await query.ToCosmicListAsync(token);
        if (rows.IsError) throw new HolonStoreException(rows.ErrorCode, rows.Message, rows.Exception);
        return rows.Result;
    }

    /// <summary>Declares the kind's alternate unique keys for this attempt (once per kind), before the first write of it.</summary>
    private void DeclareUniqueKeys<T>(LedgerKind<T> kind) where T : class
    {
        foreach (var rule in kind.UniqueKeys)
        {
            if (!declared.Add((kind.Name, rule.Scope))) continue;
            var scope = "ledger:" + kind.Name + ":" + rule.Scope;
            var holonKind = kind.HolonKind;
            var result = unit.Raw.HasUniqueKey<Holon>(scope, holon =>
                holon.IsLoadedKind(holonKind) ? kind.UniqueValue(rule.Scope, kind.Read(holon)) : null);
            if (result.IsError) throw new HolonStoreException(result.ErrorCode, result.Message, result.Exception);
        }
    }
}
