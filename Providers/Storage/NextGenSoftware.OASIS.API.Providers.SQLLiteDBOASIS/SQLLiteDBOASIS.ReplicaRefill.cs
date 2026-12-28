using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.EntityFrameworkCore;
using NextGenSoftware.OASIS.Providers.Shared.KeyValueStorage;

namespace NextGenSoftware.OASIS.API.Providers.SQLLiteDBOASIS;

public partial class SQLLiteDBOASIS : IHolonReplicaRecordListing
{
    public async Task<IReadOnlyList<Guid>> ReadHolonIdsAfterAsync(Guid after,int take,CancellationToken cancellationToken=default)
    {
        var cursor=after==Guid.Empty ? string.Empty : after.ToString();
        var ids=await _appDataContext.Holons.AsNoTracking().Where(row=>string.Compare(row.Id,cursor)>0)
            .OrderBy(row=>row.Id).Select(row=>row.Id).Take(take).ToListAsync(cancellationToken).ConfigureAwait(false);
        return ids.Select(Guid.Parse).ToList();
    }
}
