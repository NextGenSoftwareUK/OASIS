using System;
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
                if(operation==CosmicNativeIndexOperation.Create)
                {
                    using var catalogProbe=connection.CreateCommand();catalogProbe.Transaction=transaction;
                    catalogProbe.CommandText="SELECT count(*) FROM main.sqlite_master WHERE type='table' AND name='CosmicConcreteTypeCatalog'";
                    if(Convert.ToInt64(catalogProbe.ExecuteScalar())!=0)
                    {
                        var payload=new System.Collections.Generic.HashSet<string>(new[]{"Name","Description","CustomHolonType","MetaDataJson","PersistentValueJson"},StringComparer.Ordinal);
                        catalogProbe.CommandText="SELECT count(*) FROM main.CosmicConcreteTypeCatalog";
                        if(Convert.ToInt64(catalogProbe.ExecuteScalar())!=0&&(specification.IsUnique||specification.HasMetadata
                            ||specification.Bindings.Any(binding=>payload.Contains(binding.StorageName))))
                            return Error("COSMIC_CONCRETE_INDEX_PROFILE_UNSUPPORTED","Concrete-partition business/partial/unique index enforcement is not enrolled; no index was created.");
                    }
                    cancellationToken.ThrowIfCancellationRequested();
                }
                static string Quoted(string value)=>"\""+value.Replace("\"","\"\"")+"\"";
                string Path(CosmicModelIndexField field)=>"'$."+field.StorageName+"'";
                string Operand(CosmicModelIndexField field)=>field.IsMetadata
                    ?"json_extract(\"MetaDataJson\","+Path(field)+")":Quoted(field.StorageName);
                string Guard(CosmicModelIndexField field)
                {
                    var kind="json_type(\"MetaDataJson\","+Path(field)+")";
                    return field.Kind switch
                    {
                        CosmicModelIndexFieldKind.String=>kind+"='text'",
                        CosmicModelIndexFieldKind.Int64=>kind+"='integer' AND typeof("+Operand(field)+")='integer'",
                        CosmicModelIndexFieldKind.Boolean=>kind+" IN ('true','false')",
                        _=>throw new InvalidOperationException("Unsupported metadata index domain.")
                    };
                }
                var createPrefix=specification.IsUnique?"CREATE UNIQUE INDEX ":"CREATE INDEX ";
                var expectedSql=createPrefix+Quoted(specification.NativeName)+" ON \"Holon\" ("+
                    string.Join(",",specification.Bindings.Select(field=>Operand(field)+" COLLATE BINARY ASC"))+")";
                if(specification.HasMetadata||specification.IsUnique)expectedSql+=" WHERE "+string.Join(" AND ",
                    specification.Bindings.Where(binding=>binding.IsMetadata||specification.IsUnique).Select(binding=>
                        "("+ (binding.IsMetadata?Guard(binding):Operand(binding)+" IS NOT NULL") +")"));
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
                                if(exists||rows.GetInt64(2)!=(specification.IsUnique?1:0)||rows.GetString(3)!="c"||rows.GetInt64(4)!=(specification.HasMetadata||specification.IsUnique?1:0))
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
                    var count=0;
                    using(var command=connection.CreateCommand())
                    {
                        command.Transaction=transaction;command.CommandText="PRAGMA main.index_xinfo("+Quoted(specification.NativeName)+")";
                        using var rows=await command.ExecuteReaderAsync(cancellationToken).ConfigureAwait(false);
                        while(await rows.ReadAsync(cancellationToken).ConfigureAwait(false))
                        {
                            if(rows.GetInt64(5)==0)continue;
                            if(count>=specification.Bindings.Count||rows.GetInt64(0)!=count||rows.GetInt64(3)!=0||rows.GetString(4)!="BINARY")
                                throw new InvalidOperationException("The owned index must contain only its ordered ascending BINARY operands.");
                            var field=specification.Bindings[count++];
                            if(field.IsMetadata?rows.GetInt64(1)!=-2||!rows.IsDBNull(2):
                                rows.GetInt64(1)<0||rows.IsDBNull(2)||rows.GetString(2)!=field.StorageName)
                                throw new InvalidOperationException("The reserved index has a different native operand list.");
                        }
                    }
                    if(count!=specification.Bindings.Count)throw new InvalidOperationException("The reserved index has a different native operand count.");
                    if(specification.HasMetadata||specification.IsUnique)
                    {
                        using var definition=connection.CreateCommand();definition.Transaction=transaction;
                        definition.CommandText="SELECT sql FROM main.sqlite_master WHERE type='index' AND tbl_name='Holon' AND name=$name";
                        definition.Parameters.AddWithValue("$name",specification.NativeName);
                        var sql=await definition.ExecuteScalarAsync(cancellationToken).ConfigureAwait(false) as string;
                        // SQLite removes the schema qualifier from stored CREATE INDEX SQL. One canonical renderer owns this exact definition.
                        if(!string.Equals(sql,expectedSql,StringComparison.Ordinal))
                            throw new InvalidOperationException("The reserved metadata index has a different expression, domain filter or collation.");
                    }
                    return true;
                }
                var exists=await Read().ConfigureAwait(false);var changed=false;
                if(operation==CosmicNativeIndexOperation.Create&&!exists)
                {
                    using var create=connection.CreateCommand();create.Transaction=transaction;
                    create.CommandText=createPrefix+"main."+expectedSql.Substring(createPrefix.Length);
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
