using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;
using NextGenSoftware.OASIS.API.Core.Interfaces;
using NextGenSoftware.OASIS.Common;
namespace NextGenSoftware.OASIS.API.Providers.SQLLiteDBOASIS.Persistence.Repositories;
public partial class HolonRepository
{
    internal async Task<OASISResult<IReadOnlyList<IHolon>>> ReadHistoricalWindowAsync(IHolon current,int minimumVersion,int maximumPayloadBytes,CancellationToken token)
    {
        var opened=false;
        try
        {
            if(current==null||current.Id==Guid.Empty||minimumVersion<1||minimumVersion>=current.Version||current.Version-minimumVersion>1000||maximumPayloadBytes<1||maximumPayloadBytes>33554432)
                return new(){IsError=true,ErrorCode="COSMIC_AS_OF_INVALID",Message="A bounded exact historical version window is required."};
            token.ThrowIfCancellationRequested();var connection=_dbContext.Database.GetDbConnection();
            opened=connection.State!=System.Data.ConnectionState.Open;
            if(opened)await _dbContext.Database.OpenConnectionAsync(token).ConfigureAwait(false);
            await using var command=connection.CreateCommand();command.Transaction=_dbContext.Database.CurrentTransaction?.GetDbTransaction();
            command.CommandText="SELECT Version,RecordJson,RecordDigest,VersionId,ProviderRevisionId FROM CosmicHolonRevision WHERE HolonId=$id AND Version >= $minimum AND Version < $current ORDER BY Version DESC LIMIT $limit";
            foreach(var pair in new Dictionary<string,object>{{"$id",current.Id.ToString("D")},{"$minimum",minimumVersion},{"$current",current.Version},{"$limit",current.Version-minimumVersion+1}})
            {var parameter=command.CreateParameter();parameter.ParameterName=pair.Key;parameter.Value=pair.Value;command.Parameters.Add(parameter);}
            var rows=new List<IHolon>();var versions=new HashSet<int>();long bytes=0;
            await using var cursor=await command.ExecuteReaderAsync(token).ConfigureAwait(false);
            while(await cursor.ReadAsync(token).ConfigureAwait(false))
            {
                var version=cursor.GetInt32(0);var json=cursor.GetString(1);
                if(version<minimumVersion||version>=current.Version||!versions.Add(version))
                    throw new InvalidDataException("A logical historical version is not unique.");
                bytes+=Encoding.UTF8.GetByteCount(json);
                if(rows.Count>=1000||bytes>maximumPayloadBytes)
                    return new(){IsError=true,ErrorCode="CQL_QUERY_LIMIT",Message="Historical snapshots exceed the native payload bound."};
                rows.Add(DecodeArchivedRevision(current.Id,version,json,cursor.GetString(2),cursor.GetString(3),cursor.GetString(4)));
            }
            return new OASISResult<IReadOnlyList<IHolon>>(rows){IsLoaded=true,LoadedCount=rows.Count};
        }
        catch(Exception cause)
        {return new(){IsError=true,ErrorCount=1,ErrorCode=cause is OperationCanceledException?"CQL_QUERY_CANCELLED":"COSMIC_AS_OF_UNAVAILABLE",Message="The native historical window could not be read.",Exception=cause};}
        finally{if(opened)await _dbContext.Database.CloseConnectionAsync().ConfigureAwait(false);}
    }
}
