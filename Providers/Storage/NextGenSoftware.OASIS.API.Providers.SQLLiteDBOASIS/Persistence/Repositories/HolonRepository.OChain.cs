using System;
using System.Collections.Generic;
using System.Data;
using System.Linq;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;
using NextGenSoftware.OASIS.API.Core.Holons.OChain;
using NextGenSoftware.OASIS.API.Core.Interfaces;
using NextGenSoftware.OASIS.Common;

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

    internal async Task<IReadOnlyList<IHolon>> LoadOChainChildrenAsync(IReadOnlyCollection<Guid> parents, int maximum, CancellationToken cancellationToken)
    {
        var ids = parents.Select(id => id.ToString()).ToList();
        using var concrete = OpenConcreteReadScope();
        var rows = await concrete.Rows.AsNoTracking().Where(row => ids.Contains(row.ParentHolonId)).Take(maximum + 1).ToListAsync(cancellationToken).ConfigureAwait(false);
        if (rows.Count > maximum) throw new OChainException(OChainException.TooLargeCode, "There are too many holons to read at once.");
        var read = concrete.Complete(new OASISResult<IEnumerable<IHolon>>(rows.Select(GetHolonFromEntity).ToList()) { IsLoaded = true });
        if (read.IsError) throw new InvalidOperationException(read.Message, read.Exception);
        return read.Result.ToList();
    }

    internal async Task<IReadOnlyList<IHolon>> ReadOChainVersionsAsync(IHolon current, int minimumVersion, int maximumPayloadBytes, CancellationToken cancellationToken)
    {
        await _dbContext.Database.OpenConnectionAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            using var command = _dbContext.Database.GetDbConnection().CreateCommand();
            command.Transaction = _dbContext.Database.CurrentTransaction?.GetDbTransaction();
            command.CommandText = "SELECT Version,RecordJson,RecordDigest,VersionId,ProviderRevisionId FROM CosmicHolonRevision " +
                "WHERE HolonId=$id AND Version>=$minimum AND Version<$current ORDER BY Version";
            command.Parameters.Add(new SqliteParameter("$id", current.Id.ToString("D")));
            command.Parameters.Add(new SqliteParameter("$minimum", minimumVersion));
            command.Parameters.Add(new SqliteParameter("$current", current.Version));
            var versions = new List<IHolon>();
            long bytes = 0;
            using var rows = await command.ExecuteReaderAsync(cancellationToken).ConfigureAwait(false);
            while (await rows.ReadAsync(cancellationToken).ConfigureAwait(false))
            {
                bytes += Encoding.UTF8.GetByteCount(rows.GetString(1));
                if (bytes > maximumPayloadBytes)
                    throw new OChainException(OChainException.HistoryCode, "The saved versions are larger than " + maximumPayloadBytes + " bytes.");
                versions.Add(DecodeArchivedRevision(current.Id, rows.GetInt32(0), rows.GetString(1), rows.GetString(2), rows.GetString(3), rows.GetString(4)));
            }
            return versions;
        }
        finally { await _dbContext.Database.CloseConnectionAsync().ConfigureAwait(false); }
    }
}
