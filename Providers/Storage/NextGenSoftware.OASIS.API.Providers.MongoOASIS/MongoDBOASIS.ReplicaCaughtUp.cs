using System;
using System.Threading;
using System.Threading.Tasks;
using NextGenSoftware.OASIS.API.Core.Configuration;
using NextGenSoftware.OASIS.API.Core.Enums;
using NextGenSoftware.OASIS.API.Core.Interfaces;
using NextGenSoftware.OASIS.Common;

namespace NextGenSoftware.OASIS.API.Providers.MongoDBOASIS;

public partial class MongoDBOASIS : IHolonReplicaCaughtUpStore
{
    public async Task<OASISResult<bool>> ConfirmCaughtUpAsync(HolonReplicationRouteBinding route, DateTime confirmedAtUtc,
        HolonReplicationUnfinished unfinished, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(route);
        var repository = _holonRepository;
        if (!IsProviderActivated || repository == null)
            return new() { IsError = true, ErrorCount = 1, ErrorCode = "COSMIC_REPLICA_NOT_ACTIVATED",
                Message = "Activate the replica store before marking it." };
        return await repository.CaptureReplicationOutbox(route.TargetStorage)
            .ConfirmCaughtUpAsync(route, confirmedAtUtc, unfinished, cancellationToken).ConfigureAwait(false);
    }

    public async Task<OASISResult<HolonReplicaCaughtUpMark>> ReadCaughtUpMarkAsync(ProviderType sourceAuthority,
        CancellationToken cancellationToken = default)
    {
        var repository = _holonRepository;
        if (!IsProviderActivated || repository == null)
            return new() { IsError = true, ErrorCount = 1, ErrorCode = "COSMIC_REPLICA_NOT_ACTIVATED",
                Message = "Activate the replica store before reading its mark." };
        return await repository.CaptureReplicationOutbox()
            .ReadCaughtUpMarkAsync(sourceAuthority, cancellationToken).ConfigureAwait(false);
    }
}
