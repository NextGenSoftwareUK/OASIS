using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using NextGenSoftware.OASIS.API.Core.Interfaces;
using NextGenSoftware.OASIS.Providers.Shared.KeyValueStorage;

namespace NextGenSoftware.OASIS.API.ONODE.WebAPI.IntegrationTests.HyperDrive;

/// <summary>A refill source that runs a test's own write straight after a chosen read of the waiting deliveries, so the
/// write lands at a known point of a batch. It can also run one before progress is saved, to stop a batch there.
/// Every call goes to the real source.</summary>
internal sealed class HookedRefillSource(IHolonReplicaRefillSource source, int afterRead, Func<Task> hook,
    Func<Task> beforeSave = null) : IHolonReplicaRefillSource
{
    private int _reads;
    public bool Ran { get; private set; }

    public async Task<IReadOnlyList<HolonReplicaRefillDelivery>> ReadRefillDeliveriesAsync(string targetId,
        IReadOnlyCollection<Guid> records, CancellationToken cancellationToken = default)
    {
        var found = await source.ReadRefillDeliveriesAsync(targetId, records, cancellationToken);
        if (++_reads == afterRead)
        {
            await hook();
            Ran = true;
        }
        return found;
    }

    public Task<IReadOnlyList<Guid>> ReadHolonIdsAfterAsync(Guid after, int take, CancellationToken cancellationToken = default)
        => source.ReadHolonIdsAfterAsync(after, take, cancellationToken);
    public Task<HolonReplicaRefillState> BeginOrResumeRefillAsync(CosmicStorageIdentity from, CosmicStorageIdentity file,
        CancellationToken cancellationToken = default) => source.BeginOrResumeRefillAsync(from, file, cancellationToken);
    public Task<IReadOnlyList<HolonReplicaRefillDelivery>> ReadRefillDeletesAsync(string targetId,
        CancellationToken cancellationToken = default) => source.ReadRefillDeletesAsync(targetId, cancellationToken);
    public Task<HolonReplicaRefillWait> ReadRefillWaitAsync(CosmicStorageIdentity from, CosmicStorageIdentity file,
        string targetId, int maximum, CancellationToken cancellationToken = default)
        => source.ReadRefillWaitAsync(from, file, targetId, maximum, cancellationToken);
    public async Task<bool> SaveRefillAsync(CosmicStorageIdentity from, CosmicStorageIdentity file, HolonReplicaRefillState state,
        IReadOnlyCollection<string> coveredRowIds, bool filled, CancellationToken cancellationToken = default)
    {
        if (beforeSave != null) await beforeSave();
        return await source.SaveRefillAsync(from, file, state, coveredRowIds, filled, cancellationToken);
    }
    public Task<IReadOnlyList<Guid>> ReadUnservedRecordsAsync(CosmicStorageIdentity from, CosmicStorageIdentity file,
        CancellationToken cancellationToken = default) => source.ReadUnservedRecordsAsync(from, file, cancellationToken);
}
