using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using NextGenSoftware.OASIS.API.Core.Interfaces;
using NextGenSoftware.OASIS.API.Core.Objects.NativeData;
using NextGenSoftware.OASIS.Common;
using MongoDB.Bson;
using MongoDB.Driver;
namespace NextGenSoftware.OASIS.API.Providers.MongoDBOASIS;
public partial class MongoDBOASIS:INativeDataSchemaProvider {
public async Task<OASISResult<NativeDataSchema>> DiscoverNativeSchemaAsync(string sourceName,NativeConnection connection=null,CancellationToken cancellationToken=default) {
 IDisposable lease=null;
 try {
 if(string.IsNullOrWhiteSpace(sourceName)||sourceName.Length>1024||sourceName.IndexOf('\0')>=0||sourceName.StartsWith("system.",StringComparison.Ordinal))throw new NotSupportedException("Select one native collection.");
 var resolved=await ResolveNativeDatabaseAsync(connection,cancellationToken).ConfigureAwait(false);lease=resolved.Lease;
 var entries=new BsonDocument("$filter",new BsonDocument{{"input",new BsonDocument("$objectToArray","$$ROOT")},{"as","entry"},{"cond",new BsonDocument("$ne",new BsonArray{"$$entry.k","_id"})}});
 var mapped=new BsonDocument("$map",new BsonDocument{{"input",new BsonDocument("$slice",new BsonArray{entries,129})},{"as","field"},{"in",new BsonDocument{{"name",new BsonDocument("$substrCP",new BsonArray{"$$field.k",0,257})},{"length",new BsonDocument("$strLenCP","$$field.k")},{"kind",new BsonDocument("$type","$$field.v")}}}});
 var pipeline=new[]{new BsonDocument("$sort",new BsonDocument("_id",1)),new BsonDocument("$limit",129),new BsonDocument("$project",new BsonDocument{{"_id",0},{"fieldCount",new BsonDocument("$size",entries)},{"fields",mapped}})};
 using var cursor=await resolved.Database.GetCollection<BsonDocument>(sourceName).AggregateAsync<BsonDocument>(pipeline,new AggregateOptions{MaxTime=NativeOperationLimit,BatchSize=1,AllowDiskUse=false},cancellationToken).ConfigureAwait(false);
 var slots=new Dictionary<string,NativeSchemaSlot>(StringComparer.Ordinal);var rows=0;var truncated=false;
 while(await cursor.MoveNextAsync(cancellationToken).ConfigureAwait(false))foreach(var row in cursor.Current){cancellationToken.ThrowIfCancellationRequested();if(rows==128){truncated=true;break;}
 if(row["fieldCount"].ToInt32()>128)throw new NotSupportedException("More than128 fields.");var fields=new Dictionary<string,string>(StringComparer.Ordinal);
 foreach(var field in row["fields"].AsBsonArray){var item=field.AsBsonDocument;if(item["length"].ToInt32()>256)throw new NotSupportedException("Unbounded fieldname.");fields.Add(item["name"].AsString,item["kind"].AsString);}
 ObserveNativeSchema(slots,fields,kind=>kind switch{"string" or "objectId"=>typeof(string),"bool"=>typeof(bool),"int"=>typeof(int),"long"=>typeof(long),"double"=>typeof(double),"decimal"=>typeof(decimal),"date"=>typeof(DateTime),_=>null});rows++;}
 return new(new NativeDataSchema(NativeDataProviderType,sourceName,"collection",CaptureNativeSchema(slots,rows),NativeDataSchemaEvidence.Sampled,rows,truncated,DescribeVirtualQueryConnection(connection))){IsLoaded=true};
 } catch(OperationCanceledException){return new(){IsError=true,ErrorCount=1,ErrorCode="NATIVE_SCHEMA_CANCELLED",Message="Schema discovery cancelled."};}
 catch(NativeConnectionRefusedException){return new(){IsError=true,ErrorCount=1,ErrorCode="NATIVE_IMPORT_CONNECTION_REFUSED",Message="The native schema connection was refused."};}
 catch(Exception cause) when(cause is MongoException){return new(){IsError=true,ErrorCount=1,ErrorCode="NATIVE_SCHEMA_READ_FAILED",Message="Native schema metadata could not be read."};}
 catch(Exception cause) when(cause is ArgumentException or InvalidOperationException or NotSupportedException){return new(){IsError=true,ErrorCount=1,ErrorCode="NATIVE_SCHEMA_UNSUPPORTED",Message="Native source has no bounded homogeneous scalar schema."};}
 finally{lease?.Dispose();}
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
