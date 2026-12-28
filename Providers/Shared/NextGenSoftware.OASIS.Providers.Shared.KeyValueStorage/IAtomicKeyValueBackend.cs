#nullable enable
using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;

namespace NextGenSoftware.OASIS.Providers.Shared.KeyValueStorage;

/// <summary>A store that can change several keys as one: the base for holding records, their write receipts and the
/// queue of changes to deliver, so none of the three can exist without the others.</summary>
public interface IAtomicKeyValueBackend : IConditionalKeyValueBackend
{
    /// <summary>Applies every change or none. A change whose expected revision no longer holds throws
    /// <see cref="NextGenSoftware.OASIS.API.Core.Helpers.StorageLifecycleConflictException"/> and nothing is written.</summary>
    Task CommitAsync(IReadOnlyList<KeyValueChange> changes, CancellationToken cancellationToken = default);

    /// <summary>Whether what this store acknowledges survives its restart, asked of the running store.</summary>
    Task<KeyValueDurability> ReadDurabilityAsync(CancellationToken cancellationToken = default);
}

/// <summary>One key's part of a commit: what must hold for it, and what it becomes.</summary>
public sealed class KeyValueChange
{
    public string Key { get; }
    public string? Value { get; }
    public string? Revision { get; }
    public bool MustBeAbsent { get; }
    public bool Deletes { get; }
    public bool Writes => Deletes || Value != null;

    private KeyValueChange(string key, string? value, string? revision, bool mustBeAbsent, bool deletes)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(key);
        Key = key; Value = value; Revision = revision; MustBeAbsent = mustBeAbsent; Deletes = deletes;
    }

    public static KeyValueChange Create(string key, string value) => new(key, Required(value), null, true, false);
    public static KeyValueChange Replace(string key, string value, string revision) => new(key, Required(value), Held(revision), false, false);
    public static KeyValueChange Put(string key, string value) => new(key, Required(value), null, false, false);
    public static KeyValueChange Delete(string key, string revision) => new(key, null, Held(revision), false, true);
    /// <summary>Writes nothing: the commit goes ahead only if this key is still as observed.</summary>
    public static KeyValueChange Unchanged(string key, string revision) => new(key, null, Held(revision), false, false);
    /// <summary>Writes nothing: the commit goes ahead only if this key still does not exist.</summary>
    public static KeyValueChange StillAbsent(string key) => new(key, null, null, true, false);

    /// <summary>The same condition applied to another physical key and encoding, for layers that hide keys or values.</summary>
    internal KeyValueChange Mapped(string key, Func<string, string> encode)
        => new(key, Value == null ? null : encode(Value), Revision, MustBeAbsent, Deletes);

    private static string Required(string value) => value ?? throw new ArgumentNullException(nameof(value));
    private static string Held(string revision)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(revision);
        return revision;
    }
}

/// <summary>A store that is not lasting may still hold a copy, never the only one.</summary>
public sealed class KeyValueDurability
{
    public bool IsLasting { get; }
    public string Reason { get; }
    public KeyValueDurability(bool isLasting, string reason)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(reason);
        IsLasting = isLasting; Reason = reason;
    }
}
