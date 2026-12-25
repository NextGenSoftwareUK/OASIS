using System.Collections.Generic;
using System.Linq;
using Microsoft.EntityFrameworkCore;
using NextGenSoftware.OASIS.API.Core.Interfaces;
using NextGenSoftware.OASIS.API.Providers.SQLLiteDBOASIS.Entities;

namespace NextGenSoftware.OASIS.API.Providers.SQLLiteDBOASIS.Persistence.Repositories;

public partial class HolonRepository
{
    // Rows below the given holons, one indexed query per level (IX_Holon_ParentHolonId) rather than the whole table.
    private static List<HolonModel> ReadDescendantRows(ConcreteReadScope concrete, IEnumerable<IHolon> roots, bool recursive)
    {
        var seen = new HashSet<string>(roots.Select(root => root.Id.ToString()));
        var frontier = seen.ToList();
        var rows = new List<HolonModel>();
        while (frontier.Count > 0)
        {
            var parents = frontier;
            var level = concrete.Rows.AsNoTracking().Where(row => parents.Contains(row.ParentHolonId)).ToList();
            // A row that closes a cycle is still returned, so attaching the children can reject it.
            rows.AddRange(level);
            frontier = recursive ? level.Select(row => row.Id).Where(seen.Add).ToList() : new List<string>();
        }
        return rows;
    }
}
