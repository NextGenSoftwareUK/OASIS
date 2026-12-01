using Microsoft.VisualStudio.TestTools.UnitTesting;
using NextGenSoftware.OASIS.API.Core.Enums;
using NextGenSoftware.OASIS.API.Core.Holons;
using NextGenSoftware.OASIS.API.Core.Interfaces;
using NextGenSoftware.OASIS.API.Core.Managers;
using NextGenSoftware.OASIS.API.Core.Queries;
using NextGenSoftware.OASIS.API.DNA;
namespace NextGenSoftware.OASIS.API.Providers.Neo4jOASIS.IntegrationTests;
public sealed partial class CqlV1Web4NativeTests
{
    public sealed class RoutineNameRow {public Guid Id {get;set;} public string Name {get;set;}="";}
    private const string RoutineByPrefix="q59.holonsByPrefix",RoutineScaled="q59.scaledLength",RoutineLabels="q59.labels",
        RoutineWriteProcedure="q59.createLabel",RoutineDelete="q59.deleteVisible",RoutineEscape="q59.escape";
    private static readonly Func<object[],object> RoutinePlusOne=arguments=>(long)arguments[0]+1;
    private const string MongoPrefixMatch="{\"$match\":{\"$expr\":{\"$eq\":[{\"$substrCP\":[{\"$ifNull\":[\"$Name\",\"\"]},0,{\"$strLenCP\":\"$$prefix\"}]},\"$$prefix\"]}}}";

    private static void RegisterQ59Routines()
    {
        void Register(CosmicNativeRoutine.Builder builder)
        {var registered=CosmicQueryFunctions.RegisterRoutine(builder);Assert.IsFalse(registered.IsError,registered.ErrorCode+": "+registered.Message);}
        Register(CosmicNativeRoutine.Define(RoutineByPrefix,CosmicNativeRoutineAccess.ReadsHolons)
            .Parameter<string>("prefix").Column<Guid>("Id").Column<string>("Name").Out<long>("Matched")
            .Sqlite("SELECT Id, Name FROM cosmic_routine_visible WHERE substr(Name, 1, length($prefix)) = $prefix ORDER BY Name",
                "SELECT count(*) AS Matched FROM cosmic_routine_visible WHERE substr(Name, 1, length($prefix)) = $prefix")
            .Mongo("["+MongoPrefixMatch+",{\"$sort\":{\"Name\":1}},{\"$project\":{\"_id\":0,\"Id\":\"$HolonId\",\"Name\":\"$Name\"}}]",
                "[{\"$facet\":{\"m\":["+MongoPrefixMatch+",{\"$count\":\"n\"}]}},{\"$project\":{\"Matched\":{\"$ifNull\":[{\"$arrayElemAt\":[\"$m.n\",0]},0]}}}]")
            .Cypher("WHERE h.Name STARTS WITH $prefix RETURN h.Id AS Id, h.Name AS Name ORDER BY Name",
                "WHERE h.Name STARTS WITH $prefix RETURN count(*) AS Matched"));
        Register(CosmicNativeRoutine.Define(RoutineScaled,CosmicNativeRoutineAccess.NoHolonData)
            .Parameter<string>("text").Parameter<long>("factor").Returns<long>().Out<string>("Echo")
            .Sqlite(null,"SELECT q59_plus_one(length($text) * $factor) AS ReturnValue, $text AS Echo").SqliteFunction("q59_plus_one",RoutinePlusOne)
            .Mongo(null,"[{\"$documents\":[{}]},{\"$project\":{\"ReturnValue\":{\"$add\":[{\"$multiply\":[{\"$strLenCP\":\"$$text\"},\"$$factor\"]},1]},\"Echo\":\"$$text\"}}]")
            .Cypher(null,"RETURN size($text) * $factor + 1 AS ReturnValue, $text AS Echo"));
        Register(CosmicNativeRoutine.Define(RoutineLabels,CosmicNativeRoutineAccess.NoHolonData).Column<string>("Label")
            .Cypher("CALL db.labels() YIELD label RETURN label AS Label ORDER BY Label"));
        Register(CosmicNativeRoutine.Define(RoutineWriteProcedure,CosmicNativeRoutineAccess.NoHolonData).Column<string>("label")
            .Sqlite("WITH x AS (SELECT 1) DELETE FROM Holon").Mongo("[{\"$documents\":[{}]},{\"$out\":\"q59_stolen\"}]")
            .Cypher("CALL db.createLabel('Q59Forbidden')"));
        Register(CosmicNativeRoutine.Define(RoutineDelete,CosmicNativeRoutineAccess.ReadsHolons).Column<Guid>("Id")
            .Sqlite("WITH gone AS (SELECT Id FROM cosmic_routine_visible) DELETE FROM Holon WHERE Id IN (SELECT Id FROM gone)")
            .Mongo("[{\"$merge\":{\"into\":\"Holon\"}}]").Cypher("WITH h,p DETACH DELETE h RETURN h.Id AS Id"));
        Register(CosmicNativeRoutine.Define(RoutineEscape,CosmicNativeRoutineAccess.ReadsHolons).Column<Guid>("Id")
            .Sqlite("SELECT Id FROM Holon").Mongo("[{\"$unionWith\":\"Holon\"}]").Cypher("WITH h MATCH (x:Holon) RETURN x.Id AS Id"));
    }

    [DataTestMethod]
    [DataRow("MongoDBOASIS")] [DataRow("SQLLiteDBOASIS")] [DataRow("Neo4jOASIS")]
    public Task NativeRoutinesReturnMappedRowsOutValuesUnderCallerVisibility(string providerName)
        =>RunGroupedDistinctNativeFixture(providerName,false,
            nativeJourney:VerifyNativeRoutinesJourney,nativeJourneySuffix:"-native-routine-native.json");

    private static async Task<NativeFixtureJourneyProof> VerifyNativeRoutinesJourney(
        IOASISStorageProvider provider,List<Guid> owned,Dictionary<string,long> timings)
    {
        var adapter=(ICosmicQueryStorageProvider)provider;var authority=adapter.QueryProviderType;
        var dna=new OASISDNA{OASIS=new NextGenSoftware.OASIS.API.DNA.OASIS{HyperDriveMode=HyperDriveModes.V2,
            StorageProviders=new StorageProviderSettings{LogSwitchingProviders=false}}};
        var registry=new ProviderManager(null,dna){IsAutoFailOverEnabled=false,IsAutoReplicationEnabled=false,IsAutoLoadBalanceEnabled=false};
        var manager=new HolonManager(provider,dna,registry);
        var actor=Guid.NewGuid();var access=CosmicQueryReadAccess.OwnerOrPublic(actor).Result;
        var foreignActor=Guid.NewGuid();var foreignAccess=CosmicQueryReadAccess.OwnerOrPublic(foreignActor).Result;
        async Task<T> Timed<T>(string name,Func<Task<T>> action)
        {var watch=System.Diagnostics.Stopwatch.StartNew();try{return await action();}finally{timings.Add(name,watch.ElapsedMilliseconds);}}
        var checks=0;var writes=0;
        RegisterQ59Routines();

        // Registration: write routines, unadmitted types and conflicting redefinitions are refused.
        var write=CosmicQueryFunctions.RegisterRoutine(CosmicNativeRoutine.Define("q59.write",CosmicNativeRoutineAccess.Writes)
            .Column<Guid>("Id").Sqlite("SELECT Id FROM cosmic_routine_visible"));
        Assert.IsTrue(write.IsError);Assert.AreEqual("COSMIC_ROUTINE_WRITE_UNSUPPORTED",write.ErrorCode);
        var badType=CosmicQueryFunctions.RegisterRoutine(CosmicNativeRoutine.Define("q59.decimal",CosmicNativeRoutineAccess.NoHolonData)
            .Parameter<decimal>("amount").Returns<long>().Sqlite(null,"SELECT 1 AS ReturnValue"));
        Assert.IsTrue(badType.IsError);Assert.AreEqual("COSMIC_ROUTINE_INVALID",badType.ErrorCode);
        var commented=CosmicQueryFunctions.RegisterRoutine(CosmicNativeRoutine.Define("q59.commented",CosmicNativeRoutineAccess.NoHolonData)
            .Returns<long>().Sqlite(null,"SELECT 1 AS ReturnValue -- hidden"));
        Assert.IsTrue(commented.IsError);Assert.AreEqual("COSMIC_ROUTINE_INVALID",commented.ErrorCode);
        var redefined=CosmicQueryFunctions.RegisterRoutine(CosmicNativeRoutine.Define(RoutineScaled,CosmicNativeRoutineAccess.NoHolonData)
            .Parameter<string>("text").Parameter<long>("factor").Returns<long>().Out<string>("Echo").Cypher(null,"RETURN 0 AS ReturnValue, $text AS Echo"));
        Assert.IsTrue(redefined.IsError);Assert.AreEqual("COSMIC_ROUTINE_ALREADY_REGISTERED",redefined.ErrorCode);
        checks++;

        // Fixture: two private rows and one other-prefix row for this actor; a foreign private namesake and a foreign public row.
        var prefix="q59-"+Guid.NewGuid().ToString("N").Substring(0,10)+"-alpha-";
        Holon New(string name,Guid by,bool isPublic=false)
        {var row=new Holon{Id=Guid.NewGuid(),Name=name,CreatedByAvatarId=by,IsActive=true,IsPublic=isPublic,IsNewHolon=true};owned.Add(row.Id);return row;}
        var mineOne=New(prefix+"1",actor);var mineTwo=New(prefix+"2",actor);var mineOther=New(prefix.Replace("-alpha-","-beta-")+"1",actor);
        var foreignPrivate=New(prefix+"foreign",foreignActor);var foreignPublic=New(prefix+"public",foreignActor,true);
        using(var writer=CosmicSession.Create(manager,adapter,access).Result)
        {
            foreach(var row in new[]{mineOne,mineTwo,mineOther})Assert.IsFalse(writer.Add(row).IsError);
            var saved=await Timed("create-mine",()=>writer.SaveChangesAsync(new CosmicWriteOptions(Guid.NewGuid())));
            Assert.IsFalse(saved.IsError,saved.Message+saved.Exception);writes++;
        }
        using(var foreignWriter=CosmicSession.Create(manager,adapter,foreignAccess).Result)
        {
            foreach(var row in new[]{foreignPrivate,foreignPublic})Assert.IsFalse(foreignWriter.Add(row).IsError);
            var saved=await Timed("create-foreign",()=>foreignWriter.SaveChangesAsync(new CosmicWriteOptions(Guid.NewGuid())));
            Assert.IsFalse(saved.IsError,saved.Message+saved.Exception);writes++;
        }
        var byPrefix=new Dictionary<string,object>{["prefix"]=prefix};
        var expected=new[]{mineOne,mineTwo,foreignPublic}.OrderBy(row=>row.Name,StringComparer.Ordinal).ToArray();

        // Result set mapped to a plain class, plus an out-value, under the caller's visibility.
        await using var session=CosmicSession.Create(manager,adapter,access).Result;
        var mapped=await Timed("routine-rows-poco",()=>session.ExecuteRoutineAsync<RoutineNameRow>(RoutineByPrefix,byPrefix));
        Assert.IsFalse(mapped.IsError,mapped.ErrorCode+": "+mapped.Message+mapped.Exception);
        CollectionAssert.AreEqual(expected.Select(row=>row.Id).ToArray(),mapped.Result.Rows.Select(row=>row.Id).ToArray(),"Own rows and the public row, in native order; the foreign private namesake is invisible.");
        CollectionAssert.AreEqual(expected.Select(row=>row.Name).ToArray(),mapped.Result.Rows.Select(row=>row.Name).ToArray());
        Assert.AreEqual(3L,mapped.Result.Out<long>("Matched"));
        Assert.IsFalse(string.IsNullOrEmpty(mapped.Result.NativeCommand));
        checks++;
        // The same routine mapped to holons: identities are loaded back through the actor-bound read.
        var holons=await Timed("routine-rows-holons",()=>session.ExecuteRoutineAsync<Holon>(RoutineByPrefix,byPrefix));
        Assert.IsFalse(holons.IsError,holons.ErrorCode+": "+holons.Message+holons.Exception);
        CollectionAssert.AreEqual(expected.Select(row=>row.Id).ToArray(),holons.Result.Rows.Select(row=>row.Id).ToArray());
        Assert.IsTrue(holons.Result.Rows.All(row=>row.Name.StartsWith(prefix,StringComparison.Ordinal)));
        var singleColumn=await Timed("routine-labels-or-refusal",()=>session.ExecuteRoutineAsync<string>(RoutineLabels));
        checks++;

        // The foreign actor sees its private row and the public one, never this actor's rows.
        await using(var foreign=CosmicSession.Create(manager,adapter,foreignAccess).Result)
        {
            var theirs=await Timed("routine-foreign",()=>foreign.ExecuteRoutineAsync<RoutineNameRow>(RoutineByPrefix,byPrefix));
            Assert.IsFalse(theirs.IsError,theirs.ErrorCode+": "+theirs.Message);
            CollectionAssert.AreEquivalent(new[]{foreignPrivate.Id,foreignPublic.Id},theirs.Result.Rows.Select(row=>row.Id).ToArray());
            Assert.AreEqual(2L,theirs.Result.Out<long>("Matched"));
        }
        checks++;

        // Scalar return and out-values from a routine that touches no holon data (SQLite: an application CreateFunction).
        var hostile="x'); DROP TABLE Holon; \" } ] $$prefix RETURN 1 //";
        var scaled=await Timed("routine-scalar",()=>session.ExecuteRoutineAsync<object>(RoutineScaled,new Dictionary<string,object>{["text"]=hostile,["factor"]=3L}));
        Assert.IsFalse(scaled.IsError,scaled.ErrorCode+": "+scaled.Message+scaled.Exception);
        Assert.AreEqual((long)hostile.Length*3+1,scaled.Result.ReturnValue);Assert.AreEqual(hostile,scaled.Result.Out<string>("Echo"),"An injection-looking value is bound as data and echoed unchanged.");
        Assert.AreEqual(0,scaled.Result.Rows.Count);
        var scalar=await Timed("routine-scalar-mapping",()=>session.ExecuteRoutineScalarAsync<long>(RoutineScaled,new Dictionary<string,object>{["text"]="abcd",["factor"]=2L}));
        Assert.IsFalse(scalar.IsError,scalar.ErrorCode+": "+scalar.Message);Assert.AreEqual(9L,scalar.Result);
        checks++;

        // Parameter binding: an injection-looking prefix is data; it matches nothing and changes nothing.
        foreach(var attempt in new[]{"' OR '1'='1","\") OR true RETURN h.Id AS Id, h.Name AS Name //","{\"$ne\":null}","$$prefix","$Name"})
        {
            var injected=await Timed("routine-injection-"+timings.Count,()=>session.ExecuteRoutineAsync<RoutineNameRow>(RoutineByPrefix,new Dictionary<string,object>{["prefix"]=attempt}));
            Assert.IsFalse(injected.IsError,injected.ErrorCode+": "+injected.Message);
            Assert.AreEqual(0,injected.Result.Rows.Count,"The prefix is bound as data: "+attempt);Assert.AreEqual(0L,injected.Result.Out<long>("Matched"));
        }
        checks++;

        // Refusals: unregistered routine, invalid parameters, unsupported result shapes, writes and escapes.
        var missing=await session.ExecuteRoutineAsync<object>("q59.missing");
        Assert.IsTrue(missing.IsError);Assert.AreEqual("COSMIC_ROUTINE_NOT_REGISTERED",missing.ErrorCode);
        foreach(var bad in new[]{new Dictionary<string,object>(),new Dictionary<string,object>{["prefix"]=7},
            new Dictionary<string,object>{["prefix"]=prefix,["extra"]="x"}})
        {
            var refused=await session.ExecuteRoutineAsync<RoutineNameRow>(RoutineByPrefix,bad);
            Assert.IsTrue(refused.IsError);Assert.AreEqual("COSMIC_ROUTINE_PARAMETERS_INVALID",refused.ErrorCode);
        }
        var wrongShape=await session.ExecuteRoutineAsync<int>(RoutineByPrefix,byPrefix);
        Assert.IsTrue(wrongShape.IsError);Assert.AreEqual("COSMIC_ROUTINE_RESULT_SHAPE_INVALID",wrongShape.ErrorCode);
        var wrongScalar=await session.ExecuteRoutineScalarAsync<string>(RoutineScaled,new Dictionary<string,object>{["text"]="a",["factor"]=1L});
        Assert.IsTrue(wrongScalar.IsError);Assert.AreEqual("COSMIC_ROUTINE_RESULT_SHAPE_INVALID",wrongScalar.ErrorCode);
        var holonFromFree=await session.ExecuteRoutineAsync<Holon>(RoutineLabels);
        Assert.IsTrue(holonFromFree.IsError);Assert.AreEqual("COSMIC_ROUTINE_RESULT_SHAPE_INVALID",holonFromFree.ErrorCode);
        var writeProcedure=await Timed("routine-write-procedure",()=>session.ExecuteRoutineAsync<string>(RoutineWriteProcedure));
        var deleteVisible=await Timed("routine-write-delete",()=>session.ExecuteRoutineAsync<Guid>(RoutineDelete));
        foreach(var refused in new[]{(writeProcedure.IsError,writeProcedure.ErrorCode,writeProcedure.Message),(deleteVisible.IsError,deleteVisible.ErrorCode,deleteVisible.Message)})
        {
            Assert.IsTrue(refused.IsError,"A write routine must be refused.");
            CollectionAssert.Contains(new[]{"COSMIC_ROUTINE_WRITE_REFUSED","COSMIC_ROUTINE_REFUSED"},refused.ErrorCode,refused.Message);
        }
        var escape=await Timed("routine-escape",()=>session.ExecuteRoutineAsync<Guid>(RoutineEscape));
        Assert.IsTrue(escape.IsError);Assert.AreEqual("COSMIC_ROUTINE_REFUSED",escape.ErrorCode,escape.Message);
        if(authority==ProviderType.Neo4jOASIS)
        {
            // A real Neo4j procedure (built-in db.labels, READ mode) mapped to a single-column result.
            Assert.IsFalse(singleColumn.IsError,singleColumn.ErrorCode+": "+singleColumn.Message+singleColumn.Exception);
            CollectionAssert.Contains(singleColumn.Result.Rows.ToArray(),"Holon");
        }
        else
        {
            Assert.IsTrue(singleColumn.IsError);Assert.AreEqual("COSMIC_ROUTINE_STORE_UNSUPPORTED",singleColumn.ErrorCode);
        }
        var survived=await session.ExecuteRoutineAsync<RoutineNameRow>(RoutineByPrefix,byPrefix);
        Assert.IsFalse(survived.IsError);Assert.AreEqual(3,survived.Result.Rows.Count,"Refused routines changed nothing.");
        checks++;

        // O03: inside a held native transaction the routine runs on the held owner and sees its provisional write.
        await using(var held=CosmicSession.Create(manager,adapter,access).Result)
        {
            var began=await Timed("held-begin",()=>held.BeginTransactionAsync(new CosmicNativeTransactionOptions(64,128)));
            Assert.IsFalse(began.IsError,began.Message+began.Exception);
            var provisional=new Holon{Id=Guid.Empty,Name=prefix+"held",IsActive=true,IsPublic=false};
            Assert.IsFalse(held.Add(provisional).IsError);
            var staged=await Timed("held-flush",()=>held.SaveChangesAsync(new CosmicWriteOptions(Guid.NewGuid())));
            Assert.IsFalse(staged.IsError,staged.Message+staged.Exception);Assert.IsFalse(staged.IsSaved);
            var inside=await Timed("held-routine",()=>held.ExecuteRoutineAsync<RoutineNameRow>(RoutineByPrefix,byPrefix));
            Assert.IsFalse(inside.IsError,inside.ErrorCode+": "+inside.Message+inside.Exception);
            Assert.AreEqual(4L,inside.Result.Out<long>("Matched"),"The held routine sees the transaction's provisional row.");
            var heldRow=inside.Result.Rows.Single(row=>row.Name==prefix+"held");owned.Add(heldRow.Id);
            var heldScalar=await Timed("held-scalar",()=>held.ExecuteRoutineScalarAsync<long>(RoutineScaled,new Dictionary<string,object>{["text"]="ab",["factor"]=5L}));
            Assert.IsFalse(heldScalar.IsError,heldScalar.ErrorCode+": "+heldScalar.Message+heldScalar.Exception);Assert.AreEqual(11L,heldScalar.Result);
            var outsideDuring=await Timed("held-outside",()=>session.ExecuteRoutineAsync<RoutineNameRow>(RoutineByPrefix,byPrefix));
            Assert.IsFalse(outsideDuring.IsError,outsideDuring.ErrorCode+": "+outsideDuring.Message);
            Assert.AreEqual(3L,outsideDuring.Result.Out<long>("Matched"),"Another session does not see the uncommitted row.");
            var rolled=await Timed("held-rollback",()=>held.RollbackTransactionAsync());
            Assert.IsFalse(rolled.IsError,rolled.Message+rolled.Exception);
        }
        var afterRollback=await Timed("after-rollback",()=>session.ExecuteRoutineAsync<RoutineNameRow>(RoutineByPrefix,byPrefix));
        Assert.IsFalse(afterRollback.IsError,afterRollback.ErrorCode+": "+afterRollback.Message);
        Assert.AreEqual(3L,afterRollback.Result.Out<long>("Matched"));
        checks++;
        return new NativeFixtureJourneyProof(checks,writes,new Dictionary<string,bool>{
            ["routineResultSetVerified"]=true,["routineHolonMappingVerified"]=true,["routineScalarReturnVerified"]=true,
            ["routineOutValuesVerified"]=true,["routineParameterBindingVerified"]=true,["routineCallerVisibilityVerified"]=true,
            ["routineRefusalsVerified"]=true,["routineHeldTransactionVerified"]=true,
            ["routineNativeProcedureVerified"]=authority==ProviderType.Neo4jOASIS,
            ["routineSqliteApplicationFunctionVerified"]=authority==ProviderType.SQLLiteDBOASIS});
    }
}
