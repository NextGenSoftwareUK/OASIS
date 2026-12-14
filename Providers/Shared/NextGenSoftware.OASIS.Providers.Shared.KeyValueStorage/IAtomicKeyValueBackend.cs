using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;

namespace NextGenSoftware.OASIS.Providers.Shared.KeyValueStorage;

public enum AtomicKeyValueAction
{
    Check,
    Put,
    Delete
}

/// <summary>An exact observed key revision. A null revision requires the key to be absent.</summary>
public sealed record AtomicKeyValueChange(string Key, string? ExpectedRevision, AtomicKeyValueAction Action,
    string? Value = null);

/// <summary>Compares every observed key and either applies all changes or returns false without writing.</summary>
public interface IAtomicKeyValueBackend
{
    Task<bool> ApplyAtomicChangesAsync(IReadOnlyList<AtomicKeyValueChange> changes,
        CancellationToken cancellationToken = default);
}
