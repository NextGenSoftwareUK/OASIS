using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;

namespace NextGenSoftware.OASIS.Providers.Shared.KeyValueStorage;

/// <summary>The only thing a provider supplies to <see cref="HolonStateReplica"/>: one replica state document and its
/// records, read and replaced atomically under a lock that holds across processes.</summary>
public interface IHolonReplicaStateStore
{
    /// <summary>A canonical, credential-free name of where this store is.</summary>
    string Endpoint { get; }

    /// <summary>Runs <paramref name="work"/> alone. Throws <see cref="HolonReplicaStoreBusyException"/> at once, having
    /// changed nothing, when another process is writing.</summary>
    Task<T> ExecuteAsync<T>(Func<IHolonReplicaStateSession, T> work, CancellationToken cancellationToken = default);
}

public interface IHolonReplicaStateSession
{
    /// <summary>Null for a store that has no replica state yet.</summary>
    string ReadState();
    /// <summary>Null when there is no such record.</summary>
    string ReadRecord(Guid id);
    IEnumerable<Guid> ReadRecordIds();
    /// <summary>Replaces the state (kept as it is when null) and the named records together: after a crash either all of it is there or none of
    /// it. A null record value removes the record. Nothing is written unless this is called.</summary>
    void Commit(string state, IReadOnlyDictionary<Guid, string> records);
}

public sealed class HolonReplicaStoreBusyException(string message, Exception cause = null) : InvalidOperationException(message, cause)
{
    public const string Code = "COSMIC_REPLICA_STORE_BUSY";
}
