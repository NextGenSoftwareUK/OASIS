using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using NextGenSoftware.OASIS.API.Core.Holons.OChain;

namespace NextGenSoftware.OASIS.API.Providers.SQLLiteDBOASIS.Persistence.Repositories;

public partial class HolonRepository
{
    /// <summary>Only the stamps of one hour, deleted holons included. SQLite is one device's store, so this reads the table once.</summary>
    internal async Task<IReadOnlyList<string>> ListOChainStampsAsync(string window, CancellationToken cancellationToken)
    {
        using var source = OpenConcreteReadScope(pointOnly: false, querySource: true);
        return await _dbContext.Database.SqlQueryRaw<string>(ConcreteSql(
            "SELECT json_extract(MetaDataJson, '$." + OChainStamp.MetadataKey + "') AS Value FROM Holon " +
            "WHERE CASE WHEN json_valid(MetaDataJson) THEN json_extract(MetaDataJson, '$." + OChainStamp.WindowKey + "') = $window " +
            "AND json_extract(MetaDataJson, '$." + OChainStamp.MetadataKey + "') IS NOT NULL ELSE 0 END"),
            new SqliteParameter("$window", window)).ToListAsync(cancellationToken).ConfigureAwait(false);
    }
}
