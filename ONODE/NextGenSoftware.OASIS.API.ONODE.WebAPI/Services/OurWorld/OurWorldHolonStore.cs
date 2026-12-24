using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Linq.Expressions;
using System.Reflection;
using System.Text;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using NextGenSoftware.OASIS.API.Core.Helpers;
using NextGenSoftware.OASIS.API.Core.Holons;
using NextGenSoftware.OASIS.API.Core.Interfaces;
using NextGenSoftware.OASIS.API.Core.Managers;
using NextGenSoftware.OASIS.API.Core.Queries;
using NextGenSoftware.OASIS.API.DNA;
using NextGenSoftware.OASIS.Common;

namespace NextGenSoftware.OASIS.API.ONODE.WebAPI.Services.OurWorld;

/// <summary>An alternate key a kind of record claims inside the unit of work that saves it (null value = no claim; deleting the record releases it).</summary>
public sealed record UniqueKeyRule(string Scope, string Kind, Func<Holon, string> Selector);

/// <summary>A commit lost an optimistic race (a revision moved or a unique key is held). The caller re-reads and decides again.</summary>
public sealed class HolonConflictException : InvalidOperationException
{
    public string Code { get; }
    public HolonConflictException(string code, string message) : base(message) { Code = code; }
}

/// <summary>The holon store refused or could not complete an operation for a reason other than an optimistic conflict.</summary>
public sealed class HolonStoreException : InvalidOperationException
{
    public string Code { get; }
    public HolonStoreException(string code, string message, Exception cause = null) : base(message, cause) { Code = code; }
}

/// <summary>A lazy value that keeps only a successful creation: a failure reaches the caller and the next use tries again.</summary>
public sealed class SuccessOnlyLazy<T> where T : class
{
    private readonly Func<T> create;
    private readonly object gate = new();
    private volatile T value;
    public SuccessOnlyLazy(Func<T> create) { this.create = create ?? throw new ArgumentNullException(nameof(create)); }
    public T Value
    {
        get
        {
            if (value != null) return value;
            lock (gate) return value ??= create();
        }
    }
}

/// <summary>
/// The one door Our World features (gardens, places, OLAND) use to keep their data. Every aggregate is a holon saved through
/// the Core COSMIC session, so a unit of work is one native transaction with per-holon revision conditions, unique key
/// claims and replication, in the environment's single configured database. Nothing here names a database or collection.
/// All shared records are owned by the host's OASIS system account, so any request can update them without ownership gaps.
/// </summary>
public sealed class OurWorldHolonStore
{
    public const string KindKey = "kind";
    public const int DefaultAttempts = 16;
    /// <summary>The entity type Core protects: only an owning manager can save or delete such a record.</summary>
    public const string EntityType = "ourWorldRecord";
    private readonly SuccessOnlyLazy<Context> context;

    private sealed record Context(HolonManager Manager, ICosmicQueryStorageProvider Provider, Guid Actor, CosmicQueryReadAccess Access, string RecordIdKey);

    private Context Current => context.Value;

    /// <summary>Explicit wiring (tests and any host that owns its own manager and provider).</summary>
    public OurWorldHolonStore(HolonManager manager, ICosmicQueryStorageProvider provider, Guid actor, string recordIdKey)
    {
        if (manager == null) throw new ArgumentNullException(nameof(manager));
        if (provider == null) throw new ArgumentNullException(nameof(provider));
        if (actor == Guid.Empty) throw new ArgumentException("A system account identity is required.", nameof(actor));
        var access = CosmicQueryReadAccess.OwnerOrPublic(actor);
        if (access.IsError) throw new InvalidOperationException(access.Message);
        RequireKey(recordIdKey);
        context = new SuccessOnlyLazy<Context>(() => new Context(manager, provider, actor, access.Result, recordIdKey));
    }

    private static void RequireKey(string recordIdKey)
    {
        if (string.IsNullOrWhiteSpace(recordIdKey))
            throw new HolonStoreException("OURWORLD_RECORD_ID_KEY_REQUIRED", "Gardens, places and OLAND cannot start: " + SystemRecordIds.KeyMissingMessage);
    }

    /// <summary>The running host: HyperDrive V2 manager over the registry's current storage provider, owned by the OASIS system account.
    /// Resolved on first use so a mis-configured host fails the feature call with a clear error, not application start-up.</summary>
    public static OurWorldHolonStore ForHost() => new(() =>
    {
        var dna = NextGenSoftware.OASIS.OASISBootLoader.OASISBootLoader.OASISDNA;
        if (dna?.OASIS?.HyperDriveMode != HyperDriveModes.V2)
            throw new HolonStoreException("OURWORLD_HYPERDRIVE_V2_REQUIRED", "Our World data is held as holons and needs HyperDrive V2 (OASIS.HyperDriveMode).");
        if (!Guid.TryParse(dna.OASIS.OASISSystemAccountId, out var actor) || actor == Guid.Empty)
            throw new HolonStoreException("OURWORLD_SYSTEM_ACCOUNT_REQUIRED", "Our World data is owned by the OASIS system account (OASIS.OASISSystemAccountId).");
        var recordIdKey = dna.OASIS.Security?.RecordIdKey;
        RequireKey(recordIdKey);
        var registry = ProviderManager.Instance;
        if (registry.CurrentStorageProvider is not ICosmicQueryStorageProvider provider)
            throw new HolonStoreException("OURWORLD_PROVIDER_UNSUPPORTED", "The current storage provider cannot run native holon units of work.");
        var access = CosmicQueryReadAccess.OwnerOrPublic(actor);
        if (access.IsError) throw new HolonStoreException(access.ErrorCode, access.Message, access.Exception);
        return new Context(new HolonManager(null, dna, registry), provider, actor, access.Result, recordIdKey);
    });

    private OurWorldHolonStore(Func<Context> create) { context = new SuccessOnlyLazy<Context>(create); }

    public Guid Actor => Current.Actor;
    public HolonManager Manager => Current.Manager;
    /// <summary>The pinned native authority every read and write of this store addresses.</summary>
    public NextGenSoftware.OASIS.API.Core.Enums.ProviderType Authority => Current.Provider.QueryProviderType;

    /// <summary>A stable holon identity for a natural key, so every replica addresses the same record.</summary>
    public Guid IdFor(string kind, string key)
    {
        if (string.IsNullOrWhiteSpace(kind) || key == null) throw new ArgumentException("A kind and key are required.");
        return SystemRecordIds.Derive(Current.RecordIdKey, "our-world", kind + ":" + key);
    }

    public Holon NewRecord(string kind, Guid id)
        => new() { Id = id, Name = kind + ":" + id.ToString("D"), CreatedByAvatarId = Actor, IsActive = true, IsPublic = false, IsNewHolon = true,
            CreatedDate = DateTime.UtcNow, MetaData = new Dictionary<string, object> { [KindKey] = kind, ["oasisEntityType"] = EntityType } };

    public HolonUnit Begin(IEnumerable<UniqueKeyRule> uniqueKeys = null)
    {
        var c = Current;
        var created = CosmicSession.Create(c.Manager, c.Provider, c.Access);
        if (created.IsError) throw new HolonStoreException(created.ErrorCode, created.Message, created.Exception);
        var unit = new HolonUnit(this, created.Result);
        if (uniqueKeys != null)
            foreach (var rule in uniqueKeys)
            {
                // The selector runs for every holon the unit saves; only records of this rule's kind claim a key.
                var declared = created.Result.HasUniqueKey<Holon>(rule.Scope, holon => holon.IsLoadedKind(rule.Kind) ? rule.Selector(holon) : null);
                if (declared.IsError) { unit.Dispose(); throw new HolonStoreException(declared.ErrorCode, declared.Message, declared.Exception); }
            }
        return unit;
    }

    /// <summary>Runs one unit of work, retrying the whole read-decide-write cycle when it loses an optimistic race.
    /// The operation must re-read everything it decides on; domain exceptions pass straight through.</summary>
    public async Task<T> Run<T>(Func<HolonUnit, Task<T>> operation, CancellationToken token,
        IEnumerable<UniqueKeyRule> uniqueKeys = null, int attempts = DefaultAttempts)
    {
        for (int attempt = 1; ; attempt++)
        {
            token.ThrowIfCancellationRequested();
            using var unit = Begin(uniqueKeys);
            try { return await operation(unit); }
            catch (HolonConflictException) when (attempt < attempts)
            {
                // Randomised back-off so replicas that collided do not collide again in lock-step.
                await Task.Delay(TimeSpan.FromMilliseconds(Random.Shared.Next(5, 15 * attempt + 10)), token);
            }
        }
    }

    internal Task<OASISResult<IEnumerable<IHolon>>> Save(CosmicSession session, IReadOnlyDictionary<Guid, Guid?> creates, CancellationToken token)
        => Manager.SaveSystemUnitOfWorkAsync(session, new CosmicWriteOptions(Guid.NewGuid(), creates.Count == 0 ? null : creates), token);

    /// <summary>One native unit of work. Everything added, changed or removed commits together or not at all.</summary>
    public sealed class HolonUnit : IDisposable
    {
        private readonly OurWorldHolonStore owner;
        private readonly Dictionary<Guid, Guid?> creates = new();
        internal CosmicSession Session { get; }
        public bool HasChanges { get; private set; }
        internal HolonUnit(OurWorldHolonStore owner, CosmicSession session) { this.owner = owner; Session = session; }

        public CosmicSession Raw => Session;
        public Holon New(string kind, Guid id) => owner.NewRecord(kind, id);

        /// <summary>Loads and tracks one record, or null when it does not exist or is another kind.</summary>
        public async Task<Holon> Find(Guid id, string kind, CancellationToken token = default)
        {
            var found = await Session.FindAsync<Holon>(id, token);
            if (found.IsError)
                throw new HolonStoreException(found.ErrorCode, found.Message, found.Exception);
            var record = found.Result;
            return record != null && record.CreatedByAvatarId == owner.Actor && record.IsLoadedKind(kind) ? record : null;
        }

        /// <summary>Stages a new record. The commit is create-only: an existing record with this identity is a conflict, never an overwrite.</summary>
        public Holon Add(Holon record)
        {
            var added = Session.Add(record);
            if (added.IsError) throw new HolonStoreException(added.ErrorCode, added.Message, added.Exception);
            creates[record.Id] = null;
            HasChanges = true;
            return record;
        }

        /// <summary>Stages a change to a record loaded by this unit; the commit checks the revision it was loaded at.</summary>
        public void Update(Holon record)
        {
            var queued = Session.Update(record);
            if (queued.IsError) throw new HolonStoreException(queued.ErrorCode, queued.Message, queued.Exception);
            HasChanges = true;
        }

        /// <summary>Stages a permanent deletion (releases the record's unique keys).</summary>
        public void Remove(Holon record)
        {
            var removed = Session.Remove(record, softDelete: false);
            if (removed.IsError) throw new HolonStoreException(removed.ErrorCode, removed.Message, removed.Exception);
            HasChanges = true;
        }

        public async Task<IReadOnlyList<Holon>> Query(Expression<Func<Holon, bool>> filter, CancellationToken token = default, int maximum = 10000, bool track = false)
        {
            var root = Session.Linq<Holon>(track ? CosmicQueryTrackingMode.Tracking : CosmicQueryTrackingMode.NoTracking, maximum);
            if (root.IsError) throw new HolonStoreException(root.ErrorCode, root.Message, root.Exception);
            // The session also admits other people's public holons, so every query is limited to the system account's records.
            var actor = owner.Actor;
            var rows = await root.Result.Where(row => row.CreatedByAvatarId == actor).Where(filter).ToCosmicListAsync(token);
            if (rows.IsError) throw new HolonStoreException(rows.ErrorCode, rows.Message, rows.Exception);
            return rows.Result;
        }

        /// <summary>The oldest matching records created after a point, filtered, ordered and limited by the store itself.</summary>
        public async Task<IReadOnlyList<Holon>> Oldest(Expression<Func<Holon, bool>> filter, DateTime after, int take, CancellationToken token = default)
        {
            var root = Session.Linq<Holon>(CosmicQueryTrackingMode.NoTracking, 10000);
            if (root.IsError) throw new HolonStoreException(root.ErrorCode, root.Message, root.Exception);
            var actor = owner.Actor;
            var since = after;
            var rows = await root.Result.Where(row => row.CreatedByAvatarId == actor && row.CreatedDate > since).Where(filter)
                .OrderBy(row => row.CreatedDate).Take(take).ToCosmicListAsync(token);
            if (rows.IsError) throw new HolonStoreException(rows.ErrorCode, rows.Message, rows.Exception);
            return rows.Result;
        }

        public async Task Commit(CancellationToken token = default)
        {
            if (!HasChanges) return;
            var written = await owner.Save(Session, creates, token);
            if (written.IsError)
            {
                if (written.ErrorCode is CosmicConcurrencyException.Code or "COSMIC_UNIQUE_KEY_CONFLICT" or "COSMIC_CONCURRENT_WRITE")
                    throw new HolonConflictException(written.ErrorCode, written.Message);
                throw new HolonStoreException(written.ErrorCode ?? "OURWORLD_COMMIT_FAILED", written.Message, written.Exception);
            }
            creates.Clear();
            HasChanges = false;
        }

        public void Dispose() => Session.Dispose();
    }
}

/// <summary>Typed reads and writes over a holon's metadata. Stores hand numbers back in whichever width they keep, so every read converts.</summary>
public static class HolonRecord
{
    public static bool IsLoadedKind(this Holon holon, string kind) => holon.Str(OurWorldHolonStore.KindKey) == kind;

    public static string Str(this Holon holon, string key)
        => holon.MetaData != null && holon.MetaData.TryGetValue(key, out var value) && value != null ? Convert.ToString(value, CultureInfo.InvariantCulture) : null;
    public static int Int(this Holon holon, string key)
        => holon.MetaData != null && holon.MetaData.TryGetValue(key, out var value) && value != null ? Convert.ToInt32(value, CultureInfo.InvariantCulture) : 0;
    public static long Long(this Holon holon, string key)
        => holon.MetaData != null && holon.MetaData.TryGetValue(key, out var value) && value != null ? Convert.ToInt64(value, CultureInfo.InvariantCulture) : 0;
    public static double Dbl(this Holon holon, string key)
        => holon.MetaData != null && holon.MetaData.TryGetValue(key, out var value) && value != null ? Convert.ToDouble(value, CultureInfo.InvariantCulture) : 0;
    public static bool Bool(this Holon holon, string key)
        => holon.MetaData != null && holon.MetaData.TryGetValue(key, out var value) && value != null && Convert.ToBoolean(value, CultureInfo.InvariantCulture);
    public static DateTime Utc(this Holon holon, string key)
        => holon.MetaData != null && holon.MetaData.TryGetValue(key, out var value) && value is not null ? ToUtc(value) : DateTime.MinValue;

    public static DateTime ToUtc(object value) => value switch
    {
        DateTime d => d.Kind == DateTimeKind.Unspecified ? DateTime.SpecifyKind(d, DateTimeKind.Utc) : d.ToUniversalTime(),
        DateTimeOffset o => o.UtcDateTime,
        string s => DateTime.Parse(s, CultureInfo.InvariantCulture, DateTimeStyles.AdjustToUniversal | DateTimeStyles.AssumeUniversal),
        _ => throw new InvalidCastException("The stored value is not a date and time.")
    };

    public static void Set(this Holon holon, string key, object value)
    {
        holon.MetaData ??= new Dictionary<string, object>();
        if (value == null) holon.MetaData.Remove(key);
        else holon.MetaData[key] = value is DateTime d ? d.ToUniversalTime() : value;
    }

    private static readonly Dictionary<Type, PropertyInfo[]> Mapped = new();

    private static PropertyInfo[] PropertiesOf(Type type)
    {
        lock (Mapped)
        {
            if (!Mapped.TryGetValue(type, out var properties))
                Mapped[type] = properties = type.GetProperties(BindingFlags.Public | BindingFlags.Instance)
                    .Where(p => p.CanRead && p.CanWrite && p.GetIndexParameters().Length == 0).ToArray();
            return properties;
        }
    }

    /// <summary>Writes every public settable property of a plain order/claim class as one metadata key (name = property name).
    /// Decimals are kept as invariant text so no precision is lost; string lists as a JSON array; null removes the key.</summary>
    public static void WriteFrom(this Holon holon, object source)
    {
        foreach (var property in PropertiesOf(source.GetType()))
        {
            var value = property.GetValue(source);
            holon.Set(property.Name, value switch
            {
                null => null,
                decimal m => m.ToString(CultureInfo.InvariantCulture),
                System.Collections.Generic.List<string> list => JsonSerializer.Serialize(list),
                System.Collections.Generic.List<OLand.OLandParcelMint> mints => JsonSerializer.Serialize(mints),
                _ => value
            });
        }
    }

    /// <summary>Reads a plain order/claim class back from metadata written by <see cref="WriteFrom"/>.</summary>
    public static T ReadAs<T>(this Holon holon) where T : new()
    {
        var target = new T();
        foreach (var property in PropertiesOf(typeof(T)))
        {
            if (holon.MetaData == null || !holon.MetaData.TryGetValue(property.Name, out var raw) || raw == null) continue;
            var type = Nullable.GetUnderlyingType(property.PropertyType) ?? property.PropertyType;
            object value;
            if (type == typeof(string)) value = Convert.ToString(raw, CultureInfo.InvariantCulture);
            else if (type == typeof(bool)) value = Convert.ToBoolean(raw, CultureInfo.InvariantCulture);
            else if (type == typeof(int)) value = Convert.ToInt32(raw, CultureInfo.InvariantCulture);
            else if (type == typeof(long)) value = Convert.ToInt64(raw, CultureInfo.InvariantCulture);
            else if (type == typeof(double)) value = Convert.ToDouble(raw, CultureInfo.InvariantCulture);
            else if (type == typeof(decimal)) value = decimal.Parse(Convert.ToString(raw, CultureInfo.InvariantCulture), CultureInfo.InvariantCulture);
            else if (type == typeof(DateTime)) value = ToUtc(raw);
            else if (type == typeof(System.Collections.Generic.List<string>)) value = JsonSerializer.Deserialize<System.Collections.Generic.List<string>>(Convert.ToString(raw, CultureInfo.InvariantCulture));
            else if (type == typeof(System.Collections.Generic.List<OLand.OLandParcelMint>)) value = JsonSerializer.Deserialize<System.Collections.Generic.List<OLand.OLandParcelMint>>(Convert.ToString(raw, CultureInfo.InvariantCulture));
            else throw new NotSupportedException("The property " + property.Name + " has a type holons do not map.");
            property.SetValue(target, value);
        }
        return target;
    }
}
