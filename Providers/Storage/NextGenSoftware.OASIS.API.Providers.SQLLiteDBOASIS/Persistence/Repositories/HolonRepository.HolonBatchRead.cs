using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Microsoft.EntityFrameworkCore;
using NextGenSoftware.OASIS.API.Core.Enums;
using NextGenSoftware.OASIS.API.Core.Interfaces;
using NextGenSoftware.OASIS.Common;

namespace NextGenSoftware.OASIS.API.Providers.SQLLiteDBOASIS.Persistence.Repositories;

public partial class HolonRepository
{
    /// <summary>The same rows LoadHolon returns for each id, without children, in one query.</summary>
    internal async Task<OASISResult<IEnumerable<IHolon>>> LoadHolonsByIdsAsync(IReadOnlyCollection<Guid> ids)
    {
        try
        {
            var keys = ids.Select(id => id.ToString()).ToList();
            using var concrete = OpenConcreteReadScope(pointOnly: true);
            var rows = await concrete.PointRows.AsNoTracking().Where(row => keys.Contains(row.Id)).ToListAsync().ConfigureAwait(false);
            var holons = rows.Select(row => (IHolon)GetHolonFromEntity(concrete.HydratePoint(row))).ToList();
            return concrete.Complete(new OASISResult<IEnumerable<IHolon>>(holons) { IsLoaded = true, LoadedCount = holons.Count });
        }
        catch (Exception cause) { return BatchReadFailed(cause); }
    }

    /// <summary>The same rows LoadHolonsForParent returns for each parent, without their own children, in one query.</summary>
    internal async Task<OASISResult<IEnumerable<IHolon>>> LoadHolonsForParentsAsync(IReadOnlyCollection<Guid> parentIds, HolonType type)
    {
        try
        {
            var keys = parentIds.Select(id => id.ToString()).ToList();
            using var concrete = OpenConcreteReadScope(pointOnly: true);
            var rows = await concrete.Rows.AsNoTracking()
                .Where(row => keys.Contains(row.ParentHolonId) && (type == HolonType.All || row.HolonType == type)).ToListAsync().ConfigureAwait(false);
            var holons = rows.Select(row => (IHolon)GetHolonFromEntity(row)).ToList();
            return concrete.Complete(new OASISResult<IEnumerable<IHolon>>(holons) { IsLoaded = true, LoadedCount = holons.Count });
        }
        catch (Exception cause) { return BatchReadFailed(cause); }
    }

    private static OASISResult<IEnumerable<IHolon>> BatchReadFailed(Exception cause) =>
        new() { IsError = true, ErrorCount = 1, Message = "SQLite holon batch read failed: " + cause.Message, Exception = cause };
}
