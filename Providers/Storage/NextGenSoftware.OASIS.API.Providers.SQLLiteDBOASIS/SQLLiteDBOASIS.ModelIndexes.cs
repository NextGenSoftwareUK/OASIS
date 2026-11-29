using System;
using System.Collections.Generic;
using System.Data;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using NextGenSoftware.OASIS.API.Core.Enums;
using NextGenSoftware.OASIS.API.Core.Queries;
using NextGenSoftware.OASIS.Common;
namespace NextGenSoftware.OASIS.API.Providers.SQLLiteDBOASIS;
public partial class SQLLiteDBOASIS : ICosmicNativeIndexSchemaProvider
{
    public ProviderType NativeIndexProviderType=>API.Core.Enums.ProviderType.SQLLiteDBOASIS;
    public async Task<OASISResult<CosmicNativeIndexReceipt>> ExecuteNativeModelIndexAsync(CosmicNativeIndexSpecification specification,
        CosmicNativeIndexOperation operation,CancellationToken cancellationToken=default)
    {
        OASISResult<CosmicNativeIndexReceipt> Error(string code,string message,Exception cause=null)=>new(){IsError=true,ErrorCount=1,ErrorCode=code,Message=message,Exception=cause};
        if(specification==null||specification.Provider!=NativeIndexProviderType||!Enum.IsDefined(typeof(CosmicNativeIndexOperation),operation))
            return Error("COSMIC_MODEL_INDEX_INVALID","A matching native model index specification is required.");
        try
        {
            using var exclusive=_appDataContext.GetService<IConcurrencyDetector>().EnterCriticalSection();
            if(!IsProviderActivated)return Error("COSMIC_MODEL_INDEX_UNAVAILABLE","The SQLite provider must be activated.");
            if(_appDataContext.Database.CurrentTransaction!=null)return Error("COSMIC_MODEL_INDEX_TRANSACTION_ACTIVE","Schema operations require a separate native owner, outside the application's held transaction.");
            var connection=(SqliteConnection)_appDataContext.Database.GetDbConnection();var opened=connection.State!=ConnectionState.Open;
            if(opened)await _appDataContext.Database.OpenConnectionAsync(cancellationToken).ConfigureAwait(false);
            try
            {
                using var transaction=connection.BeginTransaction(IsolationLevel.Serializable,deferred:operation==CosmicNativeIndexOperation.Inspect);
                static string Quoted(string value)=>"\""+value.Replace("\"","\"\"")+"\"";
                async Task<bool> Read()
                {
                    var exists=false;
                    using(var command=connection.CreateCommand())
                    {
                        command.Transaction=transaction;command.CommandText="PRAGMA main.index_list(\"Holon\")";
                        using var rows=await command.ExecuteReaderAsync(cancellationToken).ConfigureAwait(false);
                        while(await rows.ReadAsync(cancellationToken).ConfigureAwait(false))
                            if(rows.GetString(1)==specification.NativeName)
                            {
                                if(exists||rows.GetInt64(2)!=0||rows.GetString(3)!="c"||rows.GetInt64(4)!=0)
                                    throw new InvalidOperationException("The reserved index name belongs to a different native index specification.");
                                exists=true;
                            }
                    }
                    if(!exists)
                    {
                        using var collision=connection.CreateCommand();collision.Transaction=transaction;
                        collision.CommandText="SELECT count(*) FROM main.sqlite_master WHERE name=$name";
                        collision.Parameters.AddWithValue("$name",specification.NativeName);
                        if(Convert.ToInt64(await collision.ExecuteScalarAsync(cancellationToken).ConfigureAwait(false))!=0)
                            throw new InvalidOperationException("The reserved schema name belongs to a different object.");
                        return false;
                    }
                    var fields=new List<string>();
                    using(var command=connection.CreateCommand())
                    {
                        command.Transaction=transaction;command.CommandText="PRAGMA main.index_xinfo("+Quoted(specification.NativeName)+")";
                        using var rows=await command.ExecuteReaderAsync(cancellationToken).ConfigureAwait(false);
                        while(await rows.ReadAsync(cancellationToken).ConfigureAwait(false))
                        {
                            if(rows.GetInt64(5)==0)continue; // Native auxiliary rowid is not an indexed key.
                            if(rows.GetInt64(1)<0||rows.GetInt64(3)!=0||rows.GetString(4)!="BINARY")
                                throw new InvalidOperationException("The owned index must contain only ascending BINARY canonical columns.");
                            fields.Add(rows.GetString(2));
                        }
                    }
                    if(!fields.SequenceEqual(specification.Fields,StringComparer.Ordinal))
                        throw new InvalidOperationException("The reserved index name belongs to a different native field list.");
                    return true;
                }
                var exists=await Read().ConfigureAwait(false);var changed=false;
                if(operation==CosmicNativeIndexOperation.Create&&!exists)
                {
                    using var create=connection.CreateCommand();create.Transaction=transaction;
                    create.CommandText="CREATE INDEX main."+Quoted(specification.NativeName)+" ON \"Holon\" ("+
                        string.Join(",",specification.Fields.Select(field=>Quoted(field)+" COLLATE BINARY ASC"))+")";
                    await create.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false);changed=true;
                    exists=await Read().ConfigureAwait(false);if(!exists)throw new InvalidOperationException("SQLite did not publish the created native index.");
                }
                else if(operation==CosmicNativeIndexOperation.Drop)
                {
                    if(!exists)return Error("COSMIC_MODEL_INDEX_NOT_FOUND","The exact owned native index does not exist.");
                    using var drop=connection.CreateCommand();drop.Transaction=transaction;drop.CommandText="DROP INDEX main."+Quoted(specification.NativeName);
                    await drop.ExecuteNonQueryAsync(cancellationToken).ConfigureAwait(false);changed=true;exists=await Read().ConfigureAwait(false);
                    if(exists)throw new InvalidOperationException("SQLite did not remove the exact owned index.");
                }
                await transaction.CommitAsync(cancellationToken).ConfigureAwait(false);
                return new OASISResult<CosmicNativeIndexReceipt>(new(specification,exists,exists?"Present":"Absent",changed));
            }
            finally{if(opened)await _appDataContext.Database.CloseConnectionAsync().ConfigureAwait(false);}
        }
        catch(Exception cause){return Error("COSMIC_MODEL_INDEX_FAILED","SQLite model index operation failed.",cause);}
    }
}
