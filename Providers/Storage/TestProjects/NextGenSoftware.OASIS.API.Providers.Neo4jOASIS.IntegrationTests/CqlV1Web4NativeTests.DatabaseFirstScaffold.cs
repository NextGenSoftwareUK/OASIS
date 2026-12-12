using System.Diagnostics;
using System.Reflection;
using System.Runtime.Loader;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Microsoft.Data.Sqlite;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using MongoDB.Bson;
using MongoDB.Driver;
using Neo4j.Driver;
using NextGenSoftware.OASIS.API.Core.Enums;
using NextGenSoftware.OASIS.API.Core.Interfaces;
using NextGenSoftware.OASIS.API.Core.Managers;
using NextGenSoftware.OASIS.API.Core.Objects.NativeData;
using NextGenSoftware.OASIS.API.Core.Queries;
using NextGenSoftware.OASIS.API.DNA;
using MongoProvider=NextGenSoftware.OASIS.API.Providers.MongoDBOASIS.MongoDBOASIS;
using SqliteProvider=NextGenSoftware.OASIS.API.Providers.SQLLiteDBOASIS.SQLLiteDBOASIS;
namespace NextGenSoftware.OASIS.API.Providers.Neo4jOASIS.IntegrationTests;

public sealed partial class CqlV1Web4NativeTests
{
    private static NativeDataSchema ScaffoldControlShape(IEnumerable<NativeDataSchemaField>? fields=null)=>new(
        ProviderType.MongoDBOASIS,"source_\"quoted", "collection",fields??new[]{
            new NativeDataSchemaField("business_key",typeof(string),false),new NativeDataSchemaField("quantity",typeof(long),false),
            new NativeDataSchemaField("optional_text",typeof(string),true)},NativeDataSchemaEvidence.Sampled,2);

    [TestMethod]
    public void DatabaseFirstScaffoldIsDeterministicAndPreservesSafeAliases()
    {
        var shape=ScaffoldControlShape();var aliases=new Dictionary<string,string>{{"business_key","BusinessKey"},{"quantity","Quantity"},{"optional_text","OptionalText"}};
        var first=NativeDataScaffolder.Generate(shape,"Generated.ManagedFixtures","Record","managed_dbfirst",aliases);
        var second=NativeDataScaffolder.Generate(ScaffoldControlShape(shape.Fields.Reverse()),"Generated.ManagedFixtures","Record","managed_dbfirst",aliases);
        Assert.IsFalse(first.IsError,first.Message+first.Exception);Assert.IsFalse(second.IsError,second.Message+second.Exception);
        foreach(var file in first.Result.Files)Assert.AreEqual(file.Value,second.Result.Files[file.Key]);
        Assert.AreEqual(2,first.Result.Files.Count);Assert.AreEqual(3,first.Result.Fields.Count);
        Assert.IsFalse(first.Result.DirectNativeQueryBinding);Assert.IsTrue(first.Result.RequiresImportedContractBinding);
        Assert.AreEqual("Quantity",first.Result.Fields.Single(field=>field.NativeField.Name=="quantity").PropertyName);
        Assert.AreEqual("long",first.Result.Fields.Single(field=>field.NativeField.Name=="quantity").CSharpType);
        Assert.IsTrue(first.Result.Files["Record.Mapping.cs"].Contains("\\u0022",StringComparison.Ordinal),"Source quotes must be escaped as C# literal content.");
        var original=new NativeRecord(shape.SourceName,"opaque:not-a-guid",new Dictionary<string,object>{{"quantity",17L}});
        Assert.AreEqual(17L,NativeDataScaffoldValues.Read<long>(original,"quantity",false));
    }

    [TestMethod]
    public void DatabaseFirstScaffoldRefusesUnsafeNamesAndWrongScalarDomains()
    {
        var shape=ScaffoldControlShape();
        Assert.IsTrue(NativeDataScaffolder.Generate(shape,"Generated.bad-name","Record","safe").IsError);
        Assert.IsTrue(NativeDataScaffolder.Generate(shape,"Generated.Safe","class","safe").IsError);
        Assert.IsTrue(NativeDataScaffolder.Generate(shape,"Generated.Safe","Record","safe",new Dictionary<string,string>{{"quantity","x;Injected"}}).IsError);
        Assert.ThrowsException<ArgumentException>(()=>new NativeDataSchemaField("unknown",typeof(object),false));
        var wrong=new NativeRecord(shape.SourceName,"opaque",new Dictionary<string,object>{{"quantity",17}});
        Assert.ThrowsException<ArgumentException>(()=>NativeDataScaffoldValues.Read<long>(wrong,"quantity",false));
        Assert.ThrowsException<ArgumentException>(()=>NativeDataScaffoldValues.Read<string>(wrong,"required",false));
        Assert.IsNull(NativeDataScaffoldValues.Read<string?>(wrong,"optional",true));
    }

    [DataTestMethod] [DataRow("MongoDBOASIS")] [DataRow("SQLLiteDBOASIS")] [DataRow("Neo4jOASIS")]
    public Task NativeDatabaseFirstScaffoldCompilesAndMaterializesReadOnlySources(string providerName)
        =>RunGroupedDistinctNativeFixture(providerName,false,nativeSourceJourney:VerifyDatabaseFirstScaffold,
            nativeJourneySuffix:"-database-first-scaffold-native.json");

    private static object ScaffoldResult(object? result)
    {
        Assert.IsNotNull(result);
        Assert.IsFalse((bool)result.GetType().GetProperty("IsError")!.GetValue(result)!,
            result.GetType().GetProperty("Message")!.GetValue(result)?.ToString()+result.GetType().GetProperty("Exception")!.GetValue(result));
        return result.GetType().GetProperty("Result")!.GetValue(result)!;
    }

    private static Task<Assembly> CompileNativeScaffold(NativeDataScaffoldArtifact artifact,string work,string providerName,AssemblyLoadContext load,string? cohort=null)
        =>CompileGeneratedNativeSources(artifact.Files,work,providerName,load,cohort);

    private static async Task<Assembly> CompileGeneratedNativeSources(IReadOnlyDictionary<string,string> files,string work,string providerName,AssemblyLoadContext load,string? cohort=null,bool migrationBundle=false)
    {
        var compiler=Environment.GetEnvironmentVariable("OASIS_SCAFFOLD_CSC_PATH");
        Assert.IsFalse(string.IsNullOrWhiteSpace(compiler),"The CI runner must select the existing SDK compiler.");Assert.IsTrue(File.Exists(compiler));
        var output=Path.Combine(work,migrationBundle?"bundle-compiler":"scaffold-compiler");Assert.IsFalse(Directory.Exists(output));Directory.CreateDirectory(output);
        var sourceFiles=new List<string>();
        foreach(var file in files)
        {var path=Path.Combine(output,file.Key);await File.WriteAllTextAsync(path,file.Value,new UTF8Encoding(false));sourceFiles.Add(path);}
        var assembly=Path.Combine(output,migrationBundle?"GeneratedBundle.dll":"GeneratedScaffold.dll");
        static string Quote(string path){Assert.IsFalse(path.Any(char.IsControl)||path.Contains('"'));return "\""+path.Replace('\\','/')+"\"";}
        var references=((string)AppContext.GetData("TRUSTED_PLATFORM_ASSEMBLIES")!).Split(Path.PathSeparator)
            .Concat(new[]{typeof(NativeDataScaffolder).Assembly.Location,typeof(NextGenSoftware.OASIS.Common.OASISResult<>).Assembly.Location})
            .Distinct(StringComparer.OrdinalIgnoreCase).OrderBy(path=>path,StringComparer.Ordinal).ToArray();
        var response=Path.Combine(output,"compile.rsp");
        await File.WriteAllLinesAsync(response,new[]{"/noconfig","/nostdlib+","/target:library","/langversion:latest","/nullable:enable","/deterministic+","/out:"+Quote(assembly)}
            .Concat(references.Select(path=>"/reference:"+Quote(path))).Concat(sourceFiles.Select(Quote)),new UTF8Encoding(false));
        var start=new ProcessStartInfo("dotnet"){UseShellExecute=false,RedirectStandardOutput=true,RedirectStandardError=true,CreateNoWindow=true};
        start.ArgumentList.Add(compiler!);start.ArgumentList.Add("@"+response);
        using var process=Process.Start(start)!;var stdout=process.StandardOutput.ReadToEndAsync();var stderr=process.StandardError.ReadToEndAsync();
        using var timeout=new CancellationTokenSource(TimeSpan.FromSeconds(60));
        try{await process.WaitForExitAsync(timeout.Token);}catch(OperationCanceledException){process.Kill(entireProcessTree:true);await process.WaitForExitAsync();throw;}
        var diagnostics=await stdout+await stderr;Assert.AreEqual(0,process.ExitCode,diagnostics);Assert.IsTrue(File.Exists(assembly));
        var root=Path.GetFullPath(Environment.GetEnvironmentVariable("OASIS_CQL_MONGO_ENTITY_PROJECTION_ROOT")!);
        var retained=Path.Combine(root,"TestResults","Neo4jCurrent",migrationBundle?"GeneratedMigrationBundles":"GeneratedScaffolds",providerName);if(cohort!=null)retained=Path.Combine(retained,cohort);Directory.CreateDirectory(retained);
        foreach(var file in files)await File.WriteAllTextAsync(Path.Combine(retained,file.Key),file.Value,new UTF8Encoding(false));
        var bytes=await File.ReadAllBytesAsync(assembly);var digest=Convert.ToHexString(SHA256.HashData(bytes)).ToLowerInvariant();
        await File.WriteAllTextAsync(Path.Combine(retained,"assembly.sha256"),digest+"\n");
        await File.WriteAllTextAsync(Path.Combine(retained,"compile.json"),JsonSerializer.Serialize(new{provider=providerName,compiled=true,assemblySha256=digest,
            sourceFiles=files.Keys.OrderBy(name=>name,StringComparer.Ordinal).ToArray(),directNativeQueryBinding=false,fullM28Complete=false,fullM27Complete=false}));
        await using var stream=new MemoryStream(bytes,writable:false);return load.LoadFromStream(stream);
    }

    private static Task<NativeFixtureJourneyProof> VerifyDatabaseFirstScaffold(IOASISStorageProvider provider,string work,string database,MongoClient? mongo,
        Dictionary<string,long> timings,List<Guid> holons)
        =>VerifyDatabaseFirstScaffoldCore(provider,work,database,mongo,timings,holons,false);

    private static async Task<NativeFixtureJourneyProof> VerifyDatabaseFirstScaffoldCore(IOASISStorageProvider provider,string work,string database,MongoClient? mongo,
        Dictionary<string,long> timings,List<Guid> holons,bool typedImport)
    {
        var reader=(INativeDataSchemaProvider)provider;var mp=provider as MongoProvider;var sp=provider as SqliteProvider;var np=provider as Neo4jOASIS;
        var priorMongo=mp?.NativeImportDatabaseName;var priorSqlite=sp?.NativeImportConnectionString;var priorLabels=np?.NativeImportLabels;
        var nativeDb=database+"_dbf";Assert.IsTrue(nativeDb.Length<=63);var sqlitePath=Path.GetFullPath(Path.Combine(work,"dbfirst-native.sqlite"));
        var label="DbFirstNative_"+Guid.NewGuid().ToString("N");var sourceName=np==null?"items":label;
        var ownedMongo=false;var ownedSqlite=false;var ownedNeo=false;
        using var graph=np==null?null:GraphDatabase.Driver("bolt://127.0.0.1:17687",AuthTokens.Basic("neo4j","oasis-local-test-only"));
        await using var graphSession=graph?.AsyncSession();
        Func<Task<byte[][]>> fingerprint;
        try
        {
            if(mp!=null)
            {
                Assert.IsNotNull(mongo);using(var names=await mongo.ListDatabaseNamesAsync())Assert.IsFalse((await names.ToListAsync()).Contains(nativeDb));
                ownedMongo=true;mp.NativeImportDatabaseName=nativeDb;
                var collection=mongo.GetDatabase(nativeDb).GetCollection<BsonDocument>("items");
                await collection.InsertManyAsync(new[]{new BsonDocument{{"_id","A"},{"business_key","A"},{"quantity",17L},{"optional_text","note"}},
                    new BsonDocument{{"_id","B"},{"business_key","B"},{"quantity",23L},{"optional_text",BsonNull.Value}}});
                fingerprint=async()=>(await collection.Find(FilterDefinition<BsonDocument>.Empty).Sort(new BsonDocument("_id",1)).ToListAsync()).Select(row=>row.ToBson()).ToArray();
            }
            else if(sp!=null)
            {
                Assert.AreEqual(Path.GetFullPath(work),Path.GetDirectoryName(sqlitePath));Assert.IsFalse(File.Exists(sqlitePath));ownedSqlite=true;
                var connection="Data Source="+sqlitePath+";Pooling=False";
                await using(var native=new SqliteConnection(connection))
                {await native.OpenAsync();await using var command=native.CreateCommand();command.CommandText="CREATE TABLE items(business_key TEXT NOT NULL PRIMARY KEY,quantity INTEGER NOT NULL,optional_text TEXT); INSERT INTO items VALUES('A',17,'note'),('B',23,NULL)";await command.ExecuteNonQueryAsync();}
                sp.NativeImportConnectionString=connection;
                fingerprint=async()=>{await using var native=new SqliteConnection(connection);await native.OpenAsync();await using var command=native.CreateCommand();
                    command.CommandText="SELECT business_key,quantity,optional_text FROM items ORDER BY business_key";await using var rows=await command.ExecuteReaderAsync();var result=new List<byte[]>();
                    while(await rows.ReadAsync())result.Add(JsonSerializer.SerializeToUtf8Bytes(new{key=rows.GetString(0),quantity=rows.GetInt64(1),text=rows.IsDBNull(2)?null:rows.GetString(2)}));return result.ToArray();};
            }
            else
            {
                Assert.IsNotNull(np);Assert.IsNotNull(graphSession);var absent=await(await graphSession.RunAsync($"MATCH (n:{label}) RETURN count(n) AS total")).SingleAsync();Assert.AreEqual(0L,absent["total"].As<long>());
                ownedNeo=true;await(await graphSession.RunAsync($"CREATE (a:{label} {{business_key:'A',quantity:17,optional_text:'note'}}),(b:{label} {{business_key:'B',quantity:23}})")).ConsumeAsync();np.NativeImportLabels=label;
                fingerprint=async()=>(await(await graphSession.RunAsync($"MATCH (n:{label}) RETURN n.business_key AS key,n.quantity AS quantity,n.optional_text AS text ORDER BY key")).ToListAsync())
                    .Select(row=>JsonSerializer.SerializeToUtf8Bytes(new{key=row["key"].As<string>(),quantity=row["quantity"].As<long>(),text=row["text"]})).ToArray();
            }
            var before=await fingerprint();Assert.AreEqual(2,before.Length);
            async Task<T> Timed<T>(string name,Func<Task<T>> action){var clock=Stopwatch.StartNew();try{return await action();}finally{timings.Add(name,clock.ElapsedMilliseconds);}}
            var discovered=await Timed("dbfirst-discover",()=>reader.DiscoverNativeSchemaAsync(sourceName));Assert.IsFalse(discovered.IsError,discovered.Message+discovered.Exception);
            var schema=discovered.Result;Assert.AreEqual(reader.NativeDataProviderType,schema.Provider);Assert.AreEqual(sourceName,schema.SourceName);
            Assert.AreEqual(NativeDataSchemaEvidence.Sampled,schema.Evidence);Assert.AreEqual(2,schema.SampledRecords);Assert.IsFalse(schema.SampleTruncated);
            Assert.AreEqual(typeof(long),schema.Fields.Single(field=>field.Name=="quantity").ValueType);Assert.IsTrue(schema.Fields.Single(field=>field.Name=="optional_text").Nullable);
            CollectionAssert.AreEquivalent(new[]{"business_key","quantity","optional_text"},schema.Fields.Select(field=>field.Name).ToArray());
            var fieldAliases=new Dictionary<string,string>{{"business_key","BusinessKey"},{"quantity","Quantity"},{"optional_text","OptionalText"}};
            var namespaceName="Generated.NativeFixtures."+reader.NativeDataProviderType+"_"+Guid.NewGuid().ToString("N");var contract="dbfirst_"+Guid.NewGuid().ToString("N");
            var generated=await Timed("dbfirst-generate",()=>Task.FromResult(NativeDataScaffolder.Generate(schema,namespaceName,"Record",contract,fieldAliases)));
            Assert.IsFalse(generated.IsError,generated.Message+generated.Exception);var artifact=generated.Result;
            Assert.IsFalse(artifact.DirectNativeQueryBinding);Assert.IsTrue(artifact.RequiresImportedContractBinding);
            var reordered=new NativeDataSchema(schema.Provider,schema.SourceName,schema.SourceKind,schema.Fields.Reverse(),schema.Evidence,schema.SampledRecords,schema.SampleTruncated,schema.ConnectionIdentity);
            var repeat=NativeDataScaffolder.Generate(reordered,namespaceName,"Record",contract,fieldAliases);Assert.IsFalse(repeat.IsError,repeat.Message);
            foreach(var file in artifact.Files)Assert.AreEqual(file.Value,repeat.Result.Files[file.Key]);
            var typedWrites=0;
            var load=new AssemblyLoadContext("dbfirst_"+Guid.NewGuid().ToString("N"),isCollectible:true);
            load.Resolving+=(_,name)=>AppDomain.CurrentDomain.GetAssemblies().FirstOrDefault(assembly=>!assembly.IsDynamic&&assembly.GetName().Name==name.Name);
            try
            {
                var compiled=await Timed("dbfirst-compile",()=>CompileNativeScaffold(artifact,work,reader.NativeDataProviderType.ToString(),load,typedImport?"typed-import":null));
                var mapping=compiled.GetType(namespaceName+".RecordMapping",throwOnError:true)!;var entity=compiled.GetType(namespaceName+".Record",throwOnError:true)!;
                Assert.IsNull(entity.GetProperty("Id"),"Opaque source keys must not be replaced by a generated Guid property.");
                var records=await Timed("dbfirst-native-read",()=>reader.ReadNativeRecordsAsync(sourceName,null,2));Assert.IsFalse(records.IsError,records.Message+records.Exception);
                Assert.AreEqual(2,records.Result.Records.Count);Assert.IsNull(records.Result.ContinuationToken);
                var mapped=await Timed("dbfirst-materialize",()=>Task.FromResult(records.Result.Records.Select(record=>{
                    var wrapped=mapping.GetMethod("ReadNativeRecord")!.Invoke(null,new object[]{record})!;
                    Assert.AreEqual(record.NativeKey,wrapped.GetType().GetProperty("NativeKey")!.GetValue(wrapped));
                    Assert.AreEqual(sourceName,wrapped.GetType().GetProperty("SourceName")!.GetValue(wrapped));
                    var value=wrapped.GetType().GetProperty("Value")!.GetValue(wrapped)!;
                    var key=(string)entity.GetProperty("BusinessKey")!.GetValue(value)!;Assert.IsTrue(key is "A" or "B");
                    Assert.AreEqual(key=="A"?17L:23L,(long)entity.GetProperty("Quantity")!.GetValue(value)!);
                    Assert.AreEqual(key=="A"?"note":null,entity.GetProperty("OptionalText")!.GetValue(value));return value;
                }).ToArray()));Assert.AreEqual(2,mapped.Length);
                var model=await Timed("dbfirst-model-build",()=>Task.FromResult(ScaffoldResult(mapping.GetMethod("BuildModel")!.Invoke(null,null))));
                var import=(NativeDataMapping)mapping.GetMethod("CreateImportMapping")!.Invoke(null,null)!;
                foreach(var field in artifact.Fields)Assert.AreEqual(field.MetadataKey,import.FieldRenames[field.NativeField.Name]);
                var count=await Timed("dbfirst-model-use",()=>Task.FromResult(CountGeneratedScaffoldContext(provider,entity,model)));
                Assert.AreEqual(0,count,"A generated OASIS model must not falsely claim direct binding to two original native rows.");
                if(typedImport)typedWrites=await VerifyGeneratedTypedImport(provider,reader,sourceName,entity,model,import,records.Result.Records,timings,holons);
            }
            finally{load.Unload();}
            var after=await Timed("dbfirst-source-preserved",fingerprint);Assert.AreEqual(before.Length,after.Length);
            for(var index=0;index<before.Length;index++)CollectionAssert.AreEqual(before[index],after[index]);
            if(typedImport)
            {
                Assert.AreEqual(2,holons.Count);
                return new NativeFixtureJourneyProof(12,typedWrites,new Dictionary<string,bool>{
                    ["realNativeSchemaEvidence"]=true,["deterministicSafeSourceGeneration"]=true,["generatedCSharpCompiled"]=true,
                    ["readonlyNativeRecordMaterialization"]=true,["opaqueNativeIdentityPreserved"]=true,["generatedOrdinaryModelBuildAndUse"]=true,
                    ["directSourceBindingExplicitlyUnclaimed"]=true,["nativeSourcePreservedAndCleaned"]=true,
                    ["typedContractBeforeAuthorizedImport"]=true,["generatedPopulatedNativeQuery"]=true,
                    ["stableReimportAndStoredContractDecode"]=true,["typedCallerVisibilityPreserved"]=true});
            }
            Assert.AreEqual(0,holons.Count);
            return new NativeFixtureJourneyProof(8,0,new Dictionary<string,bool>{["realNativeSchemaEvidence"]=true,["deterministicSafeSourceGeneration"]=true,
                ["generatedCSharpCompiled"]=true,["readonlyNativeRecordMaterialization"]=true,["opaqueNativeIdentityPreserved"]=true,
                ["generatedOrdinaryModelBuildAndUse"]=true,["directSourceBindingExplicitlyUnclaimed"]=true,["nativeSourcePreservedAndCleaned"]=true});
        }
        finally
        {
            if(mp!=null)mp.NativeImportDatabaseName=priorMongo;if(sp!=null)sp.NativeImportConnectionString=priorSqlite;if(np!=null)np.NativeImportLabels=priorLabels;
            if(ownedMongo){Assert.IsNotNull(mongo);Assert.IsTrue(nativeDb.StartsWith("cosmic_distinct_",StringComparison.Ordinal));await mongo.DropDatabaseAsync(nativeDb);using var names=await mongo.ListDatabaseNamesAsync();Assert.IsFalse((await names.ToListAsync()).Contains(nativeDb));}
            if(ownedSqlite){Assert.AreEqual(Path.GetFullPath(work),Path.GetDirectoryName(sqlitePath));foreach(var file in new[]{sqlitePath,sqlitePath+"-wal",sqlitePath+"-shm"}){if(File.Exists(file))File.Delete(file);Assert.IsFalse(File.Exists(file));}}
            if(ownedNeo){Assert.IsNotNull(graphSession);Assert.IsTrue(label.StartsWith("DbFirstNative_",StringComparison.Ordinal));await(await graphSession.RunAsync($"MATCH (n:{label}) DETACH DELETE n")).ConsumeAsync();Assert.AreEqual(0L,(await(await graphSession.RunAsync($"MATCH (n:{label}) RETURN count(n) AS total")).SingleAsync())["total"].As<long>());}
        }
    }

    private static int CountGeneratedScaffoldContext(IOASISStorageProvider provider,Type entity,object model)
    {
        var dna=new OASISDNA{OASIS=new NextGenSoftware.OASIS.API.DNA.OASIS{HyperDriveMode=HyperDriveModes.V2,StorageProviders=new StorageProviderSettings{LogSwitchingProviders=false}}};
        var registry=new ProviderManager(null,dna){IsAutoFailOverEnabled=false,IsAutoReplicationEnabled=false,IsAutoLoadBalanceEnabled=false};var manager=new HolonManager(provider,dna,registry);
        var contextType=typeof(CosmicPocoContext<>).MakeGenericType(entity);
        var context=ScaffoldResult(contextType.GetMethod("Create")!.Invoke(null,new[]{manager,(object)provider,CosmicQueryReadAccess.OwnerOrPublic(Guid.NewGuid()).Result,model}));
        using var dispose=(IDisposable)context;
        var query=(IQueryable)ScaffoldResult(contextType.GetMethod("Linq")!.Invoke(context,new object[]{10,CosmicQueryTrackingMode.NoTracking}));
        var expression=System.Linq.Expressions.Expression.Call(typeof(Queryable),nameof(Queryable.Count),new[]{entity},query.Expression);
        return query.Provider.Execute<int>(expression);
    }
}