using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using NextGenSoftware.OASIS.API.Core.Interfaces;
using NextGenSoftware.OASIS.Common;
namespace NextGenSoftware.OASIS.API.Providers.SQLLiteDBOASIS.Persistence.Repositories;
public partial class HolonRepository
{
    /// <summary>X08 retention: delete selected CosmicHolonRevision rows of one record in one immediate (writer-reserved)
    /// transaction. The current Holon row is never touched; only versions strictly below the verified current version go.</summary>
    internal async Task<OASISResult<CosmicHistoricalVersionPrune>> PruneHistoricalVersionsAsync(IHolon current,IReadOnlyCollection<int> versions,CancellationToken token)
    {
        if(current==null||current.Id==Guid.Empty||current.Version<2||versions==null||versions.Count==0||versions.Count>1000
            ||versions.Any(version=>version<1||version>=current.Version)||versions.Distinct().Count()!=versions.Count)
            return new(){IsError=true,ErrorCount=1,ErrorCode="COSMIC_HISTORY_PRUNE_INVALID",Message="A bounded set of archived versions below the current version is required."};
        if(_dbContext.Database.CurrentTransaction!=null||_dbContext.ChangeTracker.HasChanges())
            return new(){IsError=true,ErrorCount=1,ErrorCode="COSMIC_HISTORY_PRUNE_HELD_UNSUPPORTED",Message="History retention owns its native transaction."};
        var opened=false;SqliteTransaction native=null;
        try
        {
            token.ThrowIfCancellationRequested();
            await _dbContext.Database.OpenConnectionAsync(token).ConfigureAwait(false);opened=true;
            var connection=(SqliteConnection)_dbContext.Database.GetDbConnection();
            native=connection.BeginTransaction(deferred:false);
            using(var check=connection.CreateCommand())
            {
                check.Transaction=native;check.CommandText="SELECT Version FROM Holon WHERE Id=$id";
                check.Parameters.AddWithValue("$id",current.Id.ToString("D"));
                var stored=await check.ExecuteScalarAsync(token).ConfigureAwait(false);
                if(stored==null||Convert.ToInt64(stored)<current.Version)
                {native.Rollback();return new(){IsError=true,ErrorCount=1,ErrorCode="COSMIC_HISTORY_PRUNE_CONFLICT",Message="The native current record changed or no longer exists; re-read before pruning."};}
            }
            var pruned=new List<int>();long bytes=0;
            using(var delete=connection.CreateCommand())
            {
                delete.Transaction=native;
                var names=versions.Select((version,index)=>"$v"+index).ToArray();
                delete.CommandText="DELETE FROM CosmicHolonRevision WHERE HolonId=$id AND Version < $current AND Version IN ("+string.Join(",",names)+") RETURNING Version, length(CAST(RecordJson AS BLOB))";
                delete.Parameters.AddWithValue("$id",current.Id.ToString("D"));delete.Parameters.AddWithValue("$current",current.Version);
                var index=0;foreach(var version in versions)delete.Parameters.AddWithValue(names[index++],version);
                using var reader=await delete.ExecuteReaderAsync(token).ConfigureAwait(false);
                while(await reader.ReadAsync(token).ConfigureAwait(false)){pruned.Add(reader.GetInt32(0));bytes+=reader.GetInt64(1);}
            }
            native.Commit();
            return new OASISResult<CosmicHistoricalVersionPrune>(new CosmicHistoricalVersionPrune(pruned.Distinct().OrderBy(version=>version).ToArray(),bytes)){IsSaved=true};
        }
        catch(Exception cause)
        {
            try{native?.Rollback();}catch(Exception){/* the original failure is reported; SQLite discards an uncommitted transaction */}
            return new(){IsError=true,ErrorCount=1,ErrorCode=cause is OperationCanceledException?"CQL_QUERY_CANCELLED":"COSMIC_HISTORY_PRUNE_FAILED",Message="The native history prune did not commit.",Exception=cause};
        }
        finally{native?.Dispose();if(opened)await _dbContext.Database.CloseConnectionAsync().ConfigureAwait(false);}
    }
}
