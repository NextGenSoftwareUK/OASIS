using System.Reflection;
using System.Linq.Expressions;
using System.Text.Json;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using NextGenSoftware.OASIS.API.Core.Enums;
using NextGenSoftware.OASIS.API.Core.Holons;
using NextGenSoftware.OASIS.API.Core.Interfaces;
using NextGenSoftware.OASIS.API.Core.Managers;
using NextGenSoftware.OASIS.API.Core.Objects.NativeData;
using NextGenSoftware.OASIS.API.Core.Queries;
using NextGenSoftware.OASIS.API.DNA;
using NextGenSoftware.OASIS.Common;
namespace NextGenSoftware.OASIS.API.Providers.Neo4jOASIS.IntegrationTests;
public sealed partial class CqlV1Web4NativeTests
{
    [TestMethod]
    public void DatabaseFirstTypedImportBindingPreservesContractAndAtomicAdmission()
    {
        var owner=Guid.NewGuid();const string source="typed_source",contract="typed_contract";
        var mapping=NativeDataMapping.ForSource(source);mapping.FieldRenames.Add("quantity","dbf_quantity");
        mapping.TypedContract=new NativeDataImportContract(ProviderType.SQLLiteDBOASIS,source,contract,
            new[]{new NativeDataImportField("quantity","dbf_quantity",typeof(long),false)});
        var record=new NativeRecord(source,"opaque:not-a-guid",new Dictionary<string,object>{{"quantity",17L}});
        var created=NativeRecordHolonMapper.CreateHolon(owner,ProviderType.SQLLiteDBOASIS,record,mapping);
        Assert.IsFalse(created.IsError,created.Message);var row=created.Result;
        Assert.AreEqual(NativeRecordHolonMapper.StableHolonId(owner,ProviderType.SQLLiteDBOASIS,source,record.NativeKey),row.Id);
        Assert.AreEqual(contract,row.MetaData["cosmic_poco_contract"]);Assert.AreEqual(record.NativeKey,row.MetaData[NativeRecordHolonMapper.KeyMetaDataKey]);
        row.MetaData["cosmic_poco_contract"]=JsonSerializer.SerializeToElement(contract);
        var reapplied=NativeRecordHolonMapper.Apply(owner,ProviderType.SQLLiteDBOASIS,record,mapping,row);
        Assert.IsFalse(reapplied.IsError,reapplied.Message);Assert.AreEqual(contract,row.MetaData["cosmic_poco_contract"]);
        var before=JsonSerializer.Serialize(row.MetaData);var id=row.Id;var name=row.Name;
        mapping.FieldRenames["quantity"]="wrong_alias";
        Assert.IsTrue(NativeRecordHolonMapper.Apply(owner,ProviderType.SQLLiteDBOASIS,record,mapping,row).IsError);
        Assert.AreEqual(before,JsonSerializer.Serialize(row.MetaData));Assert.AreEqual(id,row.Id);Assert.AreEqual(name,row.Name);
        Assert.IsFalse(JsonSerializer.Serialize(mapping).Contains("TypedContract",StringComparison.Ordinal));
        Assert.IsFalse(Newtonsoft.Json.JsonConvert.SerializeObject(mapping).Contains("TypedContract",StringComparison.Ordinal));
    }

    [DataTestMethod] [DataRow("MongoDBOASIS")] [DataRow("SQLLiteDBOASIS")] [DataRow("Neo4jOASIS")]
    public Task NativeDatabaseFirstTypedImportQueriesAndReimportsGeneratedModel(string providerName)
        =>RunGroupedDistinctNativeFixture(providerName,false,
            nativeSourceJourney:(provider,work,database,mongo,timings,holons)=>VerifyDatabaseFirstScaffoldCore(provider,work,database,mongo,timings,holons,true),
            nativeJourneySuffix:"-database-first-typed-import-native.json");

    private static async Task<int> VerifyGeneratedTypedImport(IOASISStorageProvider provider,INativeDataImportProvider native,
        string source,Type entity,object model,NativeDataMapping mapping,IReadOnlyList<NativeRecord> records,
        Dictionary<string,long> timings,List<Guid> holons)
    {
        var dna=new OASISDNA{OASIS=new NextGenSoftware.OASIS.API.DNA.OASIS{HyperDriveMode=HyperDriveModes.V2,
            StorageProviders=new StorageProviderSettings{LogSwitchingProviders=false}}};
        var registry=new ProviderManager(null,dna){IsAutoFailOverEnabled=false,IsAutoReplicationEnabled=false,IsAutoLoadBalanceEnabled=false};
        var manager=new HolonManager(provider,dna,registry);var actor=Guid.NewGuid();var writes=0;
        Assert.IsNotNull(mapping.TypedContract);Assert.AreEqual(source,mapping.TypedContract.SourceName);Assert.AreEqual(native.NativeDataProviderType,mapping.TypedContract.Provider);
        var identity=native.DescribeNativeConnection(null);
        var ids=records.Select(record=>NativeRecordHolonMapper.StableHolonId(actor,native.NativeDataProviderType,record.SourceName,record.NativeKey,identity)).ToArray();
        Assert.AreEqual(2,ids.Distinct().Count());holons.AddRange(ids);
        var importer=new NativeDataImportManager(
            (id,token)=>{token.ThrowIfCancellationRequested();return manager.LoadHolonAsync(id,loadChildren:false,recursive:false,allowMissing:true);},
            async(row,owner,token)=>{token.ThrowIfCancellationRequested();var saved=await manager.SaveHolonAsync(row,owner,saveChildren:false,recursive:false);if(saved.IsSaved)writes++;return saved;});
        async Task<T> Timed<T>(string name,Func<Task<T>> action)
        {var clock=System.Diagnostics.Stopwatch.StartNew();try{return await action();}finally{timings.Add(name,clock.ElapsedMilliseconds);}}
        var imported=await Timed("dbfirst-typed-import",()=>importer.ImportSourceAsync(native,source,actor,mapping,pageSize:2,maximumRecords:2));
        Assert.IsFalse(imported.IsError,imported.Message+imported.Exception);Assert.AreEqual(0,imported.Result.RecordsFailed);Assert.AreEqual(2,imported.Result.HolonsCreated);Assert.IsTrue(imported.IsSaved);
        var loaded=await Timed("dbfirst-typed-query",()=>Task.FromResult(ReadGeneratedTypedContext(provider,entity,model,actor)));
        AssertGeneratedTypedValues(entity,loaded);
        var repeated=await Timed("dbfirst-typed-reimport",()=>importer.ImportSourceAsync(native,source,actor,mapping,pageSize:2,maximumRecords:2));
        Assert.IsFalse(repeated.IsError,repeated.Message+repeated.Exception);Assert.AreEqual(0,repeated.Result.RecordsFailed);Assert.AreEqual(0,repeated.Result.HolonsCreated);
        Assert.AreEqual(2,repeated.Result.HolonsUpdated+repeated.Result.HolonsUnchanged);
        // A fresh context forces provider decoding of the reimported contract (including SQLite JsonElement storage).
        var reread=await Timed("dbfirst-typed-requery",()=>Task.FromResult(ReadGeneratedTypedContext(provider,entity,model,actor)));
        AssertGeneratedTypedValues(entity,reread);
        using var raw=CosmicSession.Create(manager,(ICosmicQueryStorageProvider)provider,CosmicQueryReadAccess.OwnerOrPublic(actor).Result).Result;
        var physical=await Timed("dbfirst-typed-identities",()=>raw.Linq<Holon>(CosmicQueryTrackingMode.NoTracking).Result.Where(row=>ids.Contains(row.Id)).ToCosmicListAsync());
        Assert.IsFalse(physical.IsError,physical.Message+physical.Exception);CollectionAssert.AreEquivalent(ids,physical.Result.Select(row=>row.Id).ToArray());
        foreach(var row in physical.Result)
        {Assert.AreEqual(actor,row.CreatedByAvatarId);Assert.IsFalse(row.IsPublic);Assert.IsTrue(records.Any(record=>record.NativeKey==row.MetaData[NativeRecordHolonMapper.KeyMetaDataKey].ToString()));}
        var foreign=await Timed("dbfirst-typed-foreign",()=>Task.FromResult(ReadGeneratedTypedContext(provider,entity,model,Guid.NewGuid())));
        Assert.AreEqual(0,foreign.Length);Assert.IsTrue(writes>=2&&writes<=4,"Count only actually acknowledged record saves, including any acknowledged reimport.");
        return writes;
    }
    private static object[] ReadGeneratedTypedContext(IOASISStorageProvider provider,Type entity,object model,Guid actor)
    {
        var dna=new OASISDNA{OASIS=new NextGenSoftware.OASIS.API.DNA.OASIS{HyperDriveMode=HyperDriveModes.V2,StorageProviders=new StorageProviderSettings{LogSwitchingProviders=false}}};
        var registry=new ProviderManager(null,dna){IsAutoFailOverEnabled=false,IsAutoReplicationEnabled=false,IsAutoLoadBalanceEnabled=false};var manager=new HolonManager(provider,dna,registry);
        var type=typeof(CosmicPocoContext<>).MakeGenericType(entity);
        var context=ScaffoldResult(type.GetMethod("Create")!.Invoke(null,new[]{manager,(object)provider,CosmicQueryReadAccess.OwnerOrPublic(actor).Result,model}));
        using var dispose=(IDisposable)context;
        var query=(IQueryable)ScaffoldResult(type.GetMethod("Linq")!.Invoke(context,new object[]{10,CosmicQueryTrackingMode.NoTracking}));
        var parameter=Expression.Parameter(entity,"row");var predicate=Expression.Lambda(Expression.GreaterThanOrEqual(Expression.Property(parameter,"Quantity"),Expression.Constant(17L)),parameter);
        var filtered=Expression.Call(typeof(Queryable),nameof(Queryable.Where),new[]{entity},query.Expression,Expression.Quote(predicate));
        var key=Expression.Lambda(Expression.Property(parameter,"BusinessKey"),parameter);
        var ordered=Expression.Call(typeof(Queryable),nameof(Queryable.OrderBy),new[]{entity,typeof(string)},filtered,Expression.Quote(key));
        return ((System.Collections.IEnumerable)query.Provider.CreateQuery(ordered)).Cast<object>().ToArray();
    }
    private static void AssertGeneratedTypedValues(Type entity,object[] rows)
    {
        Assert.AreEqual(2,rows.Length);
        CollectionAssert.AreEqual(new[]{"A","B"},rows.Select(row=>(string)entity.GetProperty("BusinessKey")!.GetValue(row)!).ToArray());
        CollectionAssert.AreEqual(new[]{17L,23L},rows.Select(row=>(long)entity.GetProperty("Quantity")!.GetValue(row)!).ToArray());
        Assert.AreEqual("note",entity.GetProperty("OptionalText")!.GetValue(rows[0]));Assert.IsNull(entity.GetProperty("OptionalText")!.GetValue(rows[1]));
    }
}
