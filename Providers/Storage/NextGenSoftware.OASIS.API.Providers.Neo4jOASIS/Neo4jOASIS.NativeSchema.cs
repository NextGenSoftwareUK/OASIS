using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using NextGenSoftware.OASIS.API.Core.Interfaces;
using NextGenSoftware.OASIS.API.Core.Objects.NativeData;
using NextGenSoftware.OASIS.Common;
using Neo4j.Driver;
namespace NextGenSoftware.OASIS.API.Providers.Neo4jOASIS;
public partial class Neo4jOASIS:INativeDataSchemaProvider {
public async Task<OASISResult<NativeDataSchema>> DiscoverNativeSchemaAsync(string sourceName,NativeConnection connection=null,CancellationToken cancellationToken=default) {
 try {
 if(sourceName==null||!LabelPattern.IsMatch(sourceName))throw new NotSupportedException("Select one admitted label.");
 await using var lease=await OpenNativeAsync(connection,cancellationToken,1).ConfigureAwait(false);
 if(!(await LabelsAsync(lease,connection,cancellationToken).ConfigureAwait(false)).Contains(sourceName,StringComparer.Ordinal))throw new NotSupportedException("Unadmitted label.");
 using var transaction=await lease.Session.BeginTransactionAsync(config=>config.WithTimeout(NativeImportOptions.ReadTimeout)).ConfigureAwait(false);
 var cursor=await transaction.RunAsync($"MATCH (n:`{sourceName}`) WITH n LIMIT 129 "+"RETURN size(keys(n)) AS fieldCount,[key IN keys(n)[..129]|{name:substring(key,0,257),length:size(key),kind:valueType(n[key])}] AS fields,EXISTS { MATCH (n)--() } AS relationships").ConfigureAwait(false);
 var slots=new Dictionary<string,NativeSchemaSlot>(StringComparer.Ordinal);var rows=0;var truncated=false;
 while(await cursor.FetchAsync().ConfigureAwait(false)){cancellationToken.ThrowIfCancellationRequested();if(rows==128){truncated=true;break;}var row=cursor.Current;
 if(row["relationships"].As<bool>())throw new NotSupportedException("Relationship scaffolding requires explicit mapping.");
 if(row["fieldCount"].As<long>()>128)throw new NotSupportedException("More than128 fields.");var fields=new Dictionary<string,string>(StringComparer.Ordinal);
 foreach(var field in row["fields"].As<IList<object>>()){var item=(IDictionary<string,object>)field;if(Convert.ToInt64(item["length"])>256)throw new NotSupportedException("Unbounded fieldname.");fields.Add((string)item["name"],((string)item["kind"]).Replace(" NOT NULL","",StringComparison.Ordinal));}
 ObserveNativeSchema(slots,fields,kind=>kind switch{"STRING"=>typeof(string),"BOOLEAN"=>typeof(bool),"INTEGER"=>typeof(long),"FLOAT"=>typeof(double),_=>null});rows++;}
 await transaction.CommitAsync().ConfigureAwait(false);
 return new(new NativeDataSchema(NativeDataProviderType,sourceName,"label",CaptureNativeSchema(slots,rows),NativeDataSchemaEvidence.Sampled,rows,truncated,DescribeVirtualQueryConnection(connection))){IsLoaded=true};
 }catch(OperationCanceledException){return new(){IsError=true,ErrorCount=1,ErrorCode="NATIVE_SCHEMA_CANCELLED",Message="Schema discovery cancelled."};}
 catch(Exception cause) when(NativeConnectionGuard.IsRefusal(cause)){return new(){IsError=true,ErrorCount=1,ErrorCode="NATIVE_IMPORT_CONNECTION_REFUSED",Message="The native schema connection was refused."};}
 catch(Exception cause) when(cause is Neo4jException){return new(){IsError=true,ErrorCount=1,ErrorCode="NATIVE_SCHEMA_READ_FAILED",Message="Native schema metadata could not be read."};}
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
