using System;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.EntityFrameworkCore;
using NextGenSoftware.OASIS.API.Core.Configuration;
using NextGenSoftware.OASIS.API.Core.Enums;
using NextGenSoftware.OASIS.API.Core.Interfaces;
using NextGenSoftware.OASIS.Common;

namespace NextGenSoftware.OASIS.API.Providers.SQLLiteDBOASIS;

public partial class SQLLiteDBOASIS : IHolonReplicaCaughtUpStore
{
    public async Task<OASISResult<bool>> ConfirmCaughtUpAsync(HolonReplicationRouteBinding route,DateTime confirmedAtUtc,
        HolonReplicationUnfinished unfinished,CancellationToken cancellationToken=default)
    {
        ArgumentNullException.ThrowIfNull(route);
        if(!IsProviderActivated)
            return new() { IsError=true, ErrorCount=1, ErrorCode="COSMIC_REPLICA_NOT_ACTIVATED",
                Message="Activate the replica store before marking it." };
        return await new SqliteHolonReplicationOutbox(_appDataContext.Database.GetConnectionString(),null,route.TargetStorage)
            .ConfirmCaughtUpAsync(route,confirmedAtUtc,unfinished,cancellationToken).ConfigureAwait(false);
    }

    public async Task<OASISResult<HolonReplicaCaughtUpMark>> ReadCaughtUpMarkAsync(ProviderType sourceAuthority,
        CancellationToken cancellationToken=default)
    {
        if(!IsProviderActivated)
            return new() { IsError=true, ErrorCount=1, ErrorCode="COSMIC_REPLICA_NOT_ACTIVATED",
                Message="Activate the replica store before reading its mark." };
        return await new SqliteHolonReplicationOutbox(_appDataContext.Database.GetConnectionString())
            .ReadCaughtUpMarkAsync(sourceAuthority,cancellationToken).ConfigureAwait(false);
    }
}
