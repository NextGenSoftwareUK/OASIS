using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using NextGenSoftware.OASIS.API.Core.Interfaces;
using NextGenSoftware.OASIS.API.Core.Objects.NativeData;
using NextGenSoftware.OASIS.Common;
using Microsoft.Data.Sqlite;
using NextGenSoftware.OASIS.API.Providers.SQLLiteDBOASIS.Persistence.Repositories;
namespace NextGenSoftware.OASIS.API.Providers.SQLLiteDBOASIS;
public partial class SQLLiteDBOASIS:INativeDataSchemaProvider {
public async Task<OASISResult<NativeDataSchema>> DiscoverNativeSchemaAsync(string sourceName,NativeConnection connection=null,CancellationToken cancellationToken=default) {
 try {
 if(string.IsNullOrWhiteSpace(sourceName)||sourceName.Length>1024)throw new NotSupportedException("Select one native table.");
 using var lease=await OpenNativeAsync(connection,cancellationToken).ConfigureAwait(false);
 await RequireExternalNativeSourceAsync(lease,sourceName,cancellationToken).ConfigureAwait(false);
 using var budget=new SqliteCqlReadBudget(lease.Connection,cancellationToken,deadline:NativeImportOptions.ReadTimeout);
 await NativeTableColumnsAsync(lease.Connection,sourceName,cancellationToken,lease.Transaction).ConfigureAwait(false);
 var declarations=new Dictionary<string,(bool Nullable,bool Key)>(StringComparer.Ordinal);
 var integerPrimaryKeys=new List<string>();
 using(var command=lease.CreateCommand()){command.CommandText=$"PRAGMA table_xinfo({Quote(sourceName)})";using var reader=await command.ExecuteReaderAsync(cancellationToken).ConfigureAwait(false);
 while(await reader.ReadAsync(cancellationToken).ConfigureAwait(false)){budget.Check();if(declarations.Count==128||reader.GetInt64(6)!=0)throw new NotSupportedException("Hidden/generated columns or more than128 fields require mapping.");declarations.Add(reader.GetString(1),(reader.GetInt64(3)==0,reader.GetInt64(5)>0));if(reader.GetInt64(5)>0&&string.Equals(reader.GetString(2).Trim(),"INTEGER",StringComparison.OrdinalIgnoreCase))integerPrimaryKeys.Add(reader.GetString(1));}}
 using(var command=lease.CreateCommand()){command.CommandText=$"PRAGMA foreign_key_list({Quote(sourceName)})";using var reader=await command.ExecuteReaderAsync(cancellationToken).ConfigureAwait(false);if(await reader.ReadAsync(cancellationToken).ConfigureAwait(false))throw new NotSupportedException("Foreign-key scaffolding requires explicit mapping.");}
 if(declarations.Count(pair=>pair.Value.Key)==1&&integerPrimaryKeys.Count==1)declarations[integerPrimaryKeys[0]]=(false,true);
 var names=declarations.Keys.ToArray();var slots=new Dictionary<string,NativeSchemaSlot>(StringComparer.Ordinal);var rows=0;var truncated=false;
 using(var command=lease.CreateCommand()){command.CommandText="SELECT "+string.Join(",",names.Select(name=>"typeof("+Quote(name)+")"))+" FROM "+Quote(sourceName)+" ORDER BY rowid LIMIT 129";using var reader=await command.ExecuteReaderAsync(cancellationToken).ConfigureAwait(false);
 while(await reader.ReadAsync(cancellationToken).ConfigureAwait(false)){budget.Check();if(rows==128){truncated=true;break;}
 var fields=names.Select((name,index)=>new KeyValuePair<string,string>(name,reader.GetString(index))).ToDictionary(pair=>pair.Key,pair=>pair.Value,StringComparer.Ordinal);
 ObserveNativeSchema(slots,fields,kind=>kind switch{"integer"=>typeof(long),"real"=>typeof(double),"text"=>typeof(string),_=>null});rows++;}}
 budget.Check();return new(new NativeDataSchema(NativeDataProviderType,sourceName,"table",CaptureNativeSchema(slots,rows,declarations),NativeDataSchemaEvidence.Sampled,rows,truncated,connection==null?DescribeVirtualQueryConnection(null):DescribeNativeConnection(connection))){IsLoaded=true};
 }catch(OperationCanceledException){return new(){IsError=true,ErrorCount=1,ErrorCode="NATIVE_SCHEMA_CANCELLED",Message="Schema discovery cancelled."};}
 catch(NativeConnectionRefusedException){return new(){IsError=true,ErrorCount=1,ErrorCode="NATIVE_IMPORT_CONNECTION_REFUSED",Message="The native schema connection was refused."};}
 catch(Exception cause) when(cause is SqliteException or System.IO.IOException){return new(){IsError=true,ErrorCount=1,ErrorCode="NATIVE_SCHEMA_READ_FAILED",Message="Native schema metadata could not be read."};}
 catch(Exception cause) when(cause is ArgumentException or InvalidOperationException or NotSupportedException){return new(){IsError=true,ErrorCount=1,ErrorCode="NATIVE_SCHEMA_UNSUPPORTED",Message="Native source has no bounded homogeneous scalar schema."};}
}
private sealed class NativeSchemaSlot {internal Type Type;internal int Seen;internal bool Nullable;}
private static void ObserveNativeSchema(Dictionary<string,NativeSchemaSlot> slots,IReadOnlyDictionary<string,string> fields,Func<string,Type> domain)
{
 if(fields.Count>128)throw new NotSupportedException("More than128 fields require explicit mapping.");
 foreach(var field in fields){if(field.Key.Length is <1 or >256||field.Key.Any(char.IsControl))throw new NotSupportedException("Unbounded field name.");
 if(!slots.TryGetValue(field.Key,out var slot)){if(slots.Count==128)throw new NotSupportedException("More than128 fields.");slots.Add(field.Key,slot=new NativeSchemaSlot());}
 slot.Seen++;if(field.Value is "null" or "NULL"){slot.Nullable=true;continue;}var type=domain(field.Value);
 if(type==null||slot.Type!=null&&slot.Type!=type)throw new NotSupportedException("Mixed, nested or unsupported native domain.");slot.Type=type;}
}
private static IReadOnlyList<NativeDataSchemaField> CaptureNativeSchema(Dictionary<string,NativeSchemaSlot> slots,int rows,IReadOnlyDictionary<string,(bool Nullable,bool Key)> declarations=null)
{
 if(rows==0||slots.Count==0||slots.Values.Any(slot=>slot.Type==null))throw new NotSupportedException("Empty/allnull schema requires explicit mapping.");
 return slots.OrderBy(pair=>pair.Key,StringComparer.Ordinal).Select(pair=>new NativeDataSchemaField(pair.Key,pair.Value.Type,pair.Value.Nullable||pair.Value.Seen<rows||declarations!=null&&declarations[pair.Key].Nullable,declarations!=null&&declarations[pair.Key].Key)).ToArray();
}
}
