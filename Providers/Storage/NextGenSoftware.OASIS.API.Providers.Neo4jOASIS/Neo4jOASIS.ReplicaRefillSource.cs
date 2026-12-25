using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using NextGenSoftware.OASIS.API.Core.Configuration;
using NextGenSoftware.OASIS.API.Core.Interfaces;
using NextGenSoftware.OASIS.Providers.Shared.KeyValueStorage;

namespace NextGenSoftware.OASIS.API.Providers.Neo4jOASIS;

public partial class Neo4jOASIS : IHolonReplicaRefillSource
{
    private NeoHolonReplicationOutbox RefillOutbox(CosmicStorageIdentity source)
    {
        var outbox = GetBoundHolonReplicationOutbox(source);
        return outbox.Result as NeoHolonReplicationOutbox
            ?? throw new InvalidOperationException(outbox.ErrorCode + " " + outbox.Message, outbox.Exception);
    }

    private NeoHolonReplicationOutbox RefillOutbox()
        => new(_driver ?? throw new InvalidOperationException("Neo4j provider is not activated."));

    public Task<HolonReplicaRefillState> BeginOrResumeRefillAsync(CosmicStorageIdentity source, CosmicStorageIdentity file,
        CancellationToken cancellationToken = default)
        => RefillOutbox(source).BeginOrResumeRefillAsync(file, cancellationToken);

    public Task<IReadOnlyList<HolonReplicaRefillDelivery>> ReadRefillDeliveriesAsync(string targetId,
        IReadOnlyCollection<Guid> records, CancellationToken cancellationToken = default)
    {
        if (records.Count == 0)
            return Task.FromResult<IReadOnlyList<HolonReplicaRefillDelivery>>(Array.Empty<HolonReplicaRefillDelivery>());
        var wanted = records.ToHashSet();
        return RefillOutbox().ReadRefillDeliveriesAsync(targetId,
            delivery => delivery.Records.Any(record => wanted.Contains(record.Id)), cancellationToken);
    }

    public Task<IReadOnlyList<HolonReplicaRefillDelivery>> ReadRefillDeletesAsync(string targetId,
        CancellationToken cancellationToken = default)
        => RefillOutbox().ReadRefillDeliveriesAsync(targetId, delivery => delivery.IsDelete, cancellationToken);

    public Task<HolonReplicaRefillWait> ReadRefillWaitAsync(CosmicStorageIdentity source, CosmicStorageIdentity file,
        string targetId, int maximum, CancellationToken cancellationToken = default)
        => RefillOutbox(source).ReadRefillWaitAsync(file, targetId, maximum, cancellationToken);

    public Task<bool> SaveRefillAsync(CosmicStorageIdentity source, CosmicStorageIdentity file, HolonReplicaRefillState state,
        IReadOnlyCollection<string> coveredRowIds, bool filled, CancellationToken cancellationToken = default)
        => RefillOutbox(source).SaveRefillAsync(file, state, coveredRowIds, filled, cancellationToken);

    public Task<IReadOnlyList<Guid>> ReadUnservedRecordsAsync(CosmicStorageIdentity source, CosmicStorageIdentity file,
        CancellationToken cancellationToken = default)
        => RefillOutbox(source).ReadUnservedRecordsAsync(file, cancellationToken);
}
