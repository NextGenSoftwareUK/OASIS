using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using NextGenSoftware.OASIS.API.Core.Configuration;
using NextGenSoftware.OASIS.API.Core.Enums;
using NextGenSoftware.OASIS.API.Core.Interfaces;
using NextGenSoftware.OASIS.Common;

namespace NextGenSoftware.OASIS.Providers.Shared.KeyValueStorage;

/// <summary>A provider declares this and supplies <see cref="Replica"/>, and is then a committed-replica receiver, a
/// conditional and replicating write source with a durable outbox, a store of the caught-up mark and refillable.</summary>
public interface IStateBackedHolonReplicaProvider : IBoundCommittedHolonReplicaStorageProvider,
    IBoundAtomicHolonReplicationStorageProvider, IConditionalHolonDeltaStorageProvider, IBoundHolonReplicationOutboxSource,
    IHolonReplicaCaughtUpStore, IHolonReplicaRecordListing, IHolonReplicaRefillTarget
{
    HolonStateReplica Replica { get; }

    Task<OASISResult<CosmicStorageIdentity>> ICosmicStorageIdentityProvider.CaptureStorageIdentityAsync(
        CancellationToken cancellationToken)
        => Replica.CaptureStorageIdentityAsync(cancellationToken);

    OASISResult<IEnumerable<IHolon>> ICommittedHolonReplicaStorageProvider.ApplyCommittedHolonReplica(
        CommittedHolonReplicaRequest request)
        => Replica.ApplyAsync(request, null).GetAwaiter().GetResult();

    Task<OASISResult<IEnumerable<IHolon>>> ICommittedHolonReplicaStorageProvider.ApplyCommittedHolonReplicaAsync(
        CommittedHolonReplicaRequest request, CancellationToken cancellationToken)
        => Replica.ApplyAsync(request, null, cancellationToken);

    OASISResult<IEnumerable<IHolon>> IBoundCommittedHolonReplicaStorageProvider.ApplyBoundCommittedHolonReplica(
        CommittedHolonReplicaRequest request, CosmicStorageIdentity expectedStorage)
        => Replica.ApplyAsync(request, expectedStorage ?? throw new ArgumentNullException(nameof(expectedStorage)))
            .GetAwaiter().GetResult();

    Task<OASISResult<IEnumerable<IHolon>>> IBoundCommittedHolonReplicaStorageProvider.ApplyBoundCommittedHolonReplicaAsync(
        CommittedHolonReplicaRequest request, CosmicStorageIdentity expectedStorage, CancellationToken cancellationToken)
        => Replica.ApplyAsync(request, expectedStorage ?? throw new ArgumentNullException(nameof(expectedStorage)),
            cancellationToken);

    OASISResult<IEnumerable<IHolon>> IConditionalHolonStorageProvider.ExecuteConditionalHolonWrite(
        ConditionalHolonWriteRequest request)
        => Replica.WriteAsync(request, null).GetAwaiter().GetResult();

    Task<OASISResult<IEnumerable<IHolon>>> IConditionalHolonStorageProvider.ExecuteConditionalHolonWriteAsync(
        ConditionalHolonWriteRequest request, CancellationToken cancellationToken)
        => Replica.WriteAsync(request, null, cancellationToken);

    OASISResult<IEnumerable<IHolon>> IAtomicHolonReplicationStorageProvider.ExecuteReplicatingHolonWrite(
        ConditionalHolonWriteRequest request, HolonReplicationEnrollment enrollment)
        => Replica.WriteAsync(request, enrollment ?? throw new ArgumentNullException(nameof(enrollment)))
            .GetAwaiter().GetResult();

    Task<OASISResult<IEnumerable<IHolon>>> IAtomicHolonReplicationStorageProvider.ExecuteReplicatingHolonWriteAsync(
        ConditionalHolonWriteRequest request, HolonReplicationEnrollment enrollment, CancellationToken cancellationToken)
        => Replica.WriteAsync(request, enrollment ?? throw new ArgumentNullException(nameof(enrollment)), cancellationToken);

    OASISResult<IHolonReplicationRouteInventoryOutbox> IBoundHolonReplicationOutboxSource.GetBoundHolonReplicationOutbox(
        CosmicStorageIdentity expectedSource)
    {
        ArgumentNullException.ThrowIfNull(expectedSource);
        return new(Replica.Outbox(expectedSource));
    }

    OASISResult<IHolonReplicationReadinessOutbox> IHolonReplicationOutboxSource.GetHolonReplicationOutbox()
    {
        var captured = Replica.CaptureStorageIdentityAsync().GetAwaiter().GetResult();
        return captured.IsError
            ? new() { IsError = true, ErrorCount = 1, ErrorCode = captured.ErrorCode, Message = captured.Message,
                Exception = captured.Exception }
            : new(Replica.Outbox(captured.Result));
    }

    Task<OASISResult<bool>> IHolonReplicaCaughtUpStore.ConfirmCaughtUpAsync(HolonReplicationRouteBinding route,
        DateTime confirmedAtUtc, HolonReplicationUnfinished unfinished, CancellationToken cancellationToken)
        => Replica.ConfirmCaughtUpAsync(route, confirmedAtUtc, unfinished, cancellationToken);

    Task<OASISResult<HolonReplicaCaughtUpMark>> IHolonReplicaCaughtUpStore.ReadCaughtUpMarkAsync(
        ProviderType sourceAuthority, CancellationToken cancellationToken)
        => Replica.ReadCaughtUpMarkAsync(sourceAuthority, cancellationToken);

    Task<IReadOnlyList<Guid>> IHolonReplicaRecordListing.ReadHolonIdsAfterAsync(Guid after, int take,
        CancellationToken cancellationToken)
        => Replica.ReadHolonIdsAfterAsync(after, take, cancellationToken);

    IHolonReplicaRefillSession IHolonReplicaRefillTarget.OpenRefillSession() => Replica.OpenRefillSession();
}
