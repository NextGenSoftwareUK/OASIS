using System;
using System.Threading;
using System.Threading.Tasks;
using NextGenSoftware.OASIS.API.Core.Configuration;
using NextGenSoftware.OASIS.API.Core.Enums;
using NextGenSoftware.OASIS.API.Core.Interfaces;
using NextGenSoftware.OASIS.Common;

namespace NextGenSoftware.OASIS.API.Providers.Neo4jOASIS;

public partial class Neo4jOASIS : IHolonReplicaCaughtUpStore
{
    public async Task<OASISResult<bool>> ConfirmCaughtUpAsync(HolonReplicationRouteBinding route, DateTime confirmedAtUtc,
        HolonReplicationUnfinished unfinished, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(route);
        var outbox = GetBoundHolonReplicationOutbox(route.TargetStorage);
        if (outbox.IsError || outbox.Result is not NeoHolonReplicationOutbox bound)
            return new() { IsError = true, ErrorCount = 1, ErrorCode = outbox.ErrorCode, Message = outbox.Message };
        return await bound.ConfirmCaughtUpAsync(route, confirmedAtUtc, unfinished, cancellationToken).ConfigureAwait(false);
    }

    public async Task<OASISResult<HolonReplicaCaughtUpMark>> ReadCaughtUpMarkAsync(ProviderType sourceAuthority,
        CancellationToken cancellationToken = default)
    {
        if (!IsProviderActivated || _driver == null)
            return new() { IsError = true, ErrorCount = 1, ErrorCode = "COSMIC_REPLICA_NOT_ACTIVATED",
                Message = "Activate the replica store before reading its mark." };
        return await new NeoHolonReplicationOutbox(_driver)
            .ReadCaughtUpMarkAsync(sourceAuthority, cancellationToken).ConfigureAwait(false);
    }
}
