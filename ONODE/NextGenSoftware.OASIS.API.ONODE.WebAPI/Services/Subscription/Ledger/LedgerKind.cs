using System;
using System.Collections.Generic;
using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using NextGenSoftware.OASIS.API.Core.Holons;
using NextGenSoftware.OASIS.API.ONODE.WebAPI.Services.OurWorld;

namespace NextGenSoftware.OASIS.API.ONODE.WebAPI.Services.Subscription.Ledger;

/// <summary>Non-generic view of a <see cref="LedgerKind{T}"/>.</summary>
public interface ILedgerKind
{
    /// <summary>The former collection name, e.g. <c>subscription_usage_events</c>. Part of every record identity.</summary>
    string Name { get; }
    /// <summary>The value of the holon's <c>kind</c> metadata key; every query is filtered by it.</summary>
    string HolonKind { get; }
    internal Guid IdOf(string naturalKey);
}

/// <summary>An alternate unique key of a kind (a former unique index that is not the primary key).
/// A record whose selector returns null claims nothing.</summary>
public sealed record LedgerUniqueKey<T>(string Scope, Func<T, string> Value) where T : class;

/// <summary>Which kinds keep only their current version. Every other kind keeps every version, so a new kind is never marked
/// by accident. Only highly transient state belongs here; money facts and audit never do.</summary>
public static class LedgerHistory
{
    public static readonly IReadOnlySet<string> CurrentOnlyKinds = new HashSet<string>(StringComparer.Ordinal)
    {
        "subscription_usage_buckets",       // counters and the block leases held on them
        "subscription_usage_grant_buckets", // counters
        "AvatarMfaChallenges",              // short-lived sign-in challenges
        "AvatarMfa"                         // old versions would keep old secrets; every change is recorded in AvatarMfaEvents
    };
}

/// <summary>
/// Describes one former document type. Every record is one ordinary holon:
/// identity = first 16 bytes of SHA-256("name:key") (so create-only means "unique key"), the full document is one
/// System.Text.Json string in <see cref="DocumentKey"/> (decimals stay exact), and the fields the code filters or orders on
/// are projected as scalar metadata keys by <see cref="LedgerFields"/>. Declare each kind once, as a static readonly field.
/// </summary>
public sealed class LedgerKind<T> : ILedgerKind where T : class
{
    public const string DocumentKey = "ledger_document";
    public const string HolonKindPrefix = "subscription-ledger:";
    internal static readonly JsonSerializerOptions Json = new() { PropertyNameCaseInsensitive = false };

    private readonly Func<T, string> key;
    private readonly Action<LedgerFields, T> project;
    private readonly LedgerUniqueKey<T>[] unique;

    public string Name { get; }
    public string HolonKind { get; }
    public bool KeepsOnlyCurrentVersion => LedgerHistory.CurrentOnlyKinds.Contains(Name);
    public IReadOnlyList<LedgerUniqueKey<T>> UniqueKeys => unique;

    /// <param name="name">The former collection name.</param>
    /// <param name="key">The natural primary key of a record (the old _id or unique index value); never null or empty.</param>
    /// <param name="project">Writes the scalar query fields (see <see cref="LedgerFields"/>); null = nothing is queried by field.</param>
    /// <param name="uniqueKeys">Former unique indexes other than the primary key.</param>
    public LedgerKind(string name, Func<T, string> key, Action<LedgerFields, T> project = null, params LedgerUniqueKey<T>[] uniqueKeys)
    {
        if (string.IsNullOrWhiteSpace(name)) throw new ArgumentException("A kind name is required.", nameof(name));
        Name = name;
        HolonKind = HolonKindPrefix + name;
        this.key = key ?? throw new ArgumentNullException(nameof(key));
        this.project = project;
        unique = uniqueKeys ?? Array.Empty<LedgerUniqueKey<T>>();
    }

    public string KeyOf(T value)
    {
        ArgumentNullException.ThrowIfNull(value);
        var natural = key(value);
        if (string.IsNullOrEmpty(natural)) throw new ArgumentException("The " + Name + " record has no key.", nameof(value));
        return natural;
    }

    /// <summary>The stable identity every replica derives for one record.</summary>
    public Guid IdOf(string naturalKey)
    {
        if (string.IsNullOrEmpty(naturalKey)) throw new ArgumentException("A key is required.", nameof(naturalKey));
        var hash = SHA256.HashData(Encoding.UTF8.GetBytes(Name + ":" + naturalKey));
        var bytes = new byte[16];
        Array.Copy(hash, bytes, 16);
        return new Guid(bytes);
    }

    internal Holon NewHolon(OurWorldHolonStore store, string naturalKey) => store.NewRecord(HolonKind, IdOf(naturalKey));

    /// <summary>Rewrites the document and every projection of <paramref name="holon"/> from <paramref name="value"/>.</summary>
    internal void Write(Holon holon, T value)
    {
        holon.MetaData ??= new Dictionary<string, object>();
        if (KeepsOnlyCurrentVersion) holon.MetaData[HolonRevisionHistory.MetadataKey] = HolonRevisionHistory.CurrentOnly;
        else holon.MetaData.Remove(HolonRevisionHistory.MetadataKey); // a record marked before the list existed keeps history from now
        project?.Invoke(new LedgerFields(holon), value);
        holon.MetaData[DocumentKey] = JsonSerializer.Serialize(value, Json);
    }

    internal T Read(Holon holon)
    {
        if (holon?.MetaData == null || !holon.MetaData.TryGetValue(DocumentKey, out var raw) || AsText(raw) is not { Length: > 0 } text)
            throw new InvalidOperationException("The " + Name + " holon " + holon?.Id + " has no ledger document.");
        return JsonSerializer.Deserialize<T>(text, Json)
            ?? throw new InvalidOperationException("The " + Name + " holon " + holon.Id + " holds an empty ledger document.");
    }

    internal string UniqueValue(string scope, T value)
    {
        foreach (var rule in unique) if (rule.Scope == scope) return rule.Value(value);
        return null;
    }

    private static string AsText(object value) => value switch
    {
        null => null,
        string text => text,
        JsonElement element when element.ValueKind == JsonValueKind.String => element.GetString(),
        _ => Convert.ToString(value, CultureInfo.InvariantCulture)
    };
}

/// <summary>Writes the scalar projections of a record. Query them with
/// <c>CosmicQueryMetadata.Value&lt;string|long|bool&gt;(row, "ledger_Name")</c>; <see cref="Key"/> builds the key name.</summary>
public readonly struct LedgerFields
{
    private readonly Holon holon;
    internal LedgerFields(Holon holon) { this.holon = holon; }

    /// <summary>The metadata key a projected field is stored under (use it as a const in the kind's file).</summary>
    public static string Key(string field) => "ledger_" + field;

    /// <summary>Stores a string; null is stored as the empty string so every record carries the key.</summary>
    public LedgerFields Text(string field, string value) { holon.MetaData[Key(field)] = value ?? string.Empty; return this; }
    public LedgerFields Number(string field, long value) { holon.MetaData[Key(field)] = value; return this; }
    public LedgerFields Flag(string field, bool value) { holon.MetaData[Key(field)] = value; return this; }
    /// <summary>Stores a time as UTC ticks (orderable and comparable as a long).</summary>
    public LedgerFields Time(string field, DateTime value) { holon.MetaData[Key(field)] = Ticks(value); return this; }
    public LedgerFields Time(string field, DateTime? value) { holon.MetaData[Key(field)] = value.HasValue ? Ticks(value.Value) : 0L; return this; }
    /// <summary>A list of strings as one delimited string ("|a|b|") so membership is <c>Contains("|a|")</c>.</summary>
    public LedgerFields List(string field, IEnumerable<string> values)
    {
        holon.MetaData[Key(field)] = values == null ? string.Empty : "|" + string.Join("|", values) + "|";
        return this;
    }

    public static long Ticks(DateTime value) => value.Kind == DateTimeKind.Local ? value.ToUniversalTime().Ticks : value.Ticks;
}
