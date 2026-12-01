extern alias ShippingWeb4;

using System.Text.Json;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using NextGenSoftware.OASIS.API.Core.Enums;
using NextGenSoftware.OASIS.API.Core.Holons;
using NextGenSoftware.OASIS.API.Core.Interfaces;
using NextGenSoftware.OASIS.API.Core.Managers;
using NextGenSoftware.OASIS.API.Core.Queries;
using NextGenSoftware.OASIS.API.DNA;
using CqlCompiler = ShippingWeb4::NextGenSoftware.OASIS.API.ONODE.WebAPI.Services.Cql.CqlV1Compiler;
using SqlCompiler = ShippingWeb4::NextGenSoftware.OASIS.API.ONODE.WebAPI.Services.Cql.CqlTextCompiler;
using Projection = ShippingWeb4::NextGenSoftware.OASIS.API.ONODE.WebAPI.Models.Data.CqlProjectionV1Request;
using SqliteProvider = NextGenSoftware.OASIS.API.Providers.SQLLiteDBOASIS.SQLLiteDBOASIS;
namespace NextGenSoftware.OASIS.API.Providers.Neo4jOASIS.IntegrationTests;
public sealed partial class CqlV1Web4NativeTests
{
    public abstract class ConcreteJourneyRoot:Holon { public long Score {get;set;} }
    public sealed class ConcreteJourneyText:ConcreteJourneyRoot { public string Code {get;set;}=""; }
    public sealed class ConcreteJourneyFlag:ConcreteJourneyRoot { public bool Enabled {get;set;} }
    [TestMethod]
    public Task NativeSqliteConcretePartitionsPreserveGlobalIdentityAndBaseQueries()
        =>RunGroupedDistinctNativeFixture("SQLLiteDBOASIS",false,nativeJourney:VerifySqliteConcretePartitions,
            nativeJourneySuffix:"-concrete-partitions-native.json");
    private static Task<NativeFixtureJourneyProof> VerifySqliteConcretePartitions(
        IOASISStorageProvider provider,List<Guid> owned,Dictionary<string,long> timings)
    {
        ((SqliteProvider)provider).IsVersionControlEnabled = true;
        return VerifyConcretePartitions(provider, owned, timings,
            (model, expectedLocators, textId, flagId) => VerifySqlitePhysicalPartitions(provider, model, expectedLocators, textId, flagId));
    }

    private static async Task<bool> VerifyConcreteSqlProjection(
        ICosmicQueryProjectionStorageProvider provider, Guid owner, Guid publicId, Guid privateId)
    {
        var compiled = new SqlCompiler().Compile(
            $"SELECT Id, Name FROM {provider.QueryProviderType} WHERE Id IN ('{publicId:D}', '{privateId:D}') LIMIT 2");
        Assert.AreEqual("data/query-cql/projection", compiled.Path);
        var request = compiled.Body.Deserialize<Projection>(new JsonSerializerOptions(JsonSerializerDefaults.Web));

        async Task<Dictionary<Guid, string>> Read(Guid actor)
        {
            var intent = CqlCompiler.CompileProjection(request, actor, provider.QueryProviderType);
            var targets = new[] { new CosmicProjectionTarget(provider.QueryProviderType,
                provider.QueryCapabilities, provider.ProjectionCapabilities) };
            var plan = CosmicProjectionPlanner.Plan(intent, provider.QueryProviderType, targets);
            Assert.IsFalse(plan.IsError, plan.Message);
            var result = await CosmicProjectionExecutor.ExecuteAsync(plan.Result, new[] { provider });
            Assert.IsFalse(result.IsError, result.Message + result.Exception);
            return result.Result.Providers.Single().Rows.ToDictionary(row => (Guid)row["Id"], row => (string)row["Name"]);
        }

        var owned = await Read(owner);
        CollectionAssert.AreEquivalent(new[] { publicId, privateId }, owned.Keys.ToArray());
        Assert.AreEqual("physical-text", owned[publicId]);
        Assert.AreEqual("physical-flag", owned[privateId]);
        var foreign = await Read(Guid.NewGuid());
        CollectionAssert.AreEqual(new[] { publicId }, foreign.Keys.ToArray());
        return true;
    }

    private static async Task<NativeFixtureJourneyProof> VerifyConcretePartitions(
        IOASISStorageProvider provider, List<Guid> owned, Dictionary<string,long> timings,
        Func<CosmicModel,int,Guid,Guid,Task<bool>> physicalCheckpoint, Func<Guid,Task>? setupParent = null, Func<Guid,IHolon,Task>? verifyRecovery = null)
    {
        var adapter=(ICosmicQueryStorageProvider)provider;
        var schema=provider as ICosmicConcreteTypeStorageProvider;
        Assert.IsNotNull(schema,"The positive journey requires deliberate complete-owner SPI enrollment.");
        var actor=Guid.NewGuid();var parent=Guid.NewGuid();
        if (setupParent != null) await setupParent(parent);
        var dna=new OASISDNA{OASIS=new NextGenSoftware.OASIS.API.DNA.OASIS{HyperDriveMode=HyperDriveModes.V2,
            StorageProviders=new StorageProviderSettings{LogSwitchingProviders=false}}};
        var registry=new ProviderManager(null,dna){IsAutoFailOverEnabled=false,IsAutoReplicationEnabled=false,IsAutoLoadBalanceEnabled=false};
        var manager=new HolonManager(provider,dna,registry);var access=CosmicQueryReadAccess.OwnerOrPublic(actor).Result;
        var builder=new CosmicModelBuilder();var hierarchy=builder.UseTablePerConcreteType<ConcreteJourneyRoot>("tpc_kind")
            .HasValue<ConcreteJourneyText>("text").HasValue<ConcreteJourneyFlag>("flag");
        hierarchy.Property(row=>row.Score,"tpc_score");
        hierarchy.Property<ConcreteJourneyText,string>(row=>row.Code,"tpc_code");
        hierarchy.Property<ConcreteJourneyFlag,bool>(row=>row.Enabled,"tpc_enabled");
        var built=builder.Build();Assert.IsFalse(built.IsError,built.Message+built.Exception);var model=built.Result;
        async Task<T> Timed<T>(string key,Func<Task<T>> action)
        {var watch=System.Diagnostics.Stopwatch.StartNew();try{return await action();}finally{timings.Add(key,watch.ElapsedMilliseconds);}}
        var registered=await Timed("tpc-register",()=>schema!.RegisterConcreteTypeManifestAsync(model.ConcreteTypeHierarchies.Single().Manifest));
        Assert.IsFalse(registered.IsError,registered.Message+registered.Exception);Assert.IsTrue(registered.IsLoaded);
        var text=new ConcreteJourneyText{Id=Guid.NewGuid(),ParentHolonId=parent,Name="physical-text",Score=31,Code="native-business-text",IsActive=true,IsPublic=true};
        var flag=new ConcreteJourneyFlag{Id=Guid.NewGuid(),ParentHolonId=parent,Name="physical-flag",Score=32,Enabled=true,IsActive=true,IsPublic=false};
        owned.AddRange(new[]{text.Id,flag.Id});
        using(var writer=CosmicSession.Create(manager,adapter,access,model).Result)
        {
            Assert.IsFalse(writer.Add(text).IsError);Assert.IsFalse(writer.Add(flag).IsError);
            var saved=await Timed("tpc-seed",()=>writer.SaveChangesAsync(new CosmicWriteOptions(Guid.NewGuid())));
            Assert.IsFalse(saved.IsError,saved.Message+saved.Exception);Assert.IsTrue(saved.IsSaved);
        }
        await Timed("tpc-native-physical-seed",()=>physicalCheckpoint(model, 2,text.Id,flag.Id));
        await Timed("tpc-sql-projection-visibility",
            () => VerifyConcreteSqlProjection((ICosmicQueryProjectionStorageProvider)provider, actor, text.Id, flag.Id));
        var verifyAsk = adapter.QueryProviderType != ProviderType.Neo4jOASIS;
        await Timed(verifyAsk ? "tpc-authenticated-sql-and-ask-projection" : "tpc-authenticated-sql-projection",
            () => VerifyConcreteHostedSql(provider, actor, text.Id, flag.Id, verifyAsk));
        var oldRevision=CosmicConcurrency.GetProviderRevisionId(text,adapter.QueryProviderType);var oldVersion=text.Version;
        using var reader=CosmicSession.Create(manager,adapter,access,model).Result;
        var rows=await Timed("tpc-abstract-base",()=>reader.Linq<ConcreteJourneyRoot>().Result.Where(row=>row.ParentHolonId==parent).OrderBy(row=>row.Score).ToCosmicListAsync());
        Assert.IsFalse(rows.IsError,rows.Message+rows.Exception);Assert.AreEqual(2,rows.Result.Count);
        Assert.IsTrue(rows.Result[0] is ConcreteJourneyText);Assert.IsTrue(rows.Result[1] is ConcreteJourneyFlag);
        Assert.AreEqual("native-business-text",((ConcreteJourneyText)rows.Result[0]).Code);Assert.IsTrue(((ConcreteJourneyFlag)rows.Result[1]).Enabled);
        var counted=await Timed("tpc-native-count",()=>reader.Linq<ConcreteJourneyRoot>().Result.Where(row=>row.ParentHolonId==parent).ToCosmicCountAsync());
        Assert.IsFalse(counted.IsError,counted.Message+counted.Exception);Assert.AreEqual(2,counted.Result);
        var empty=await Timed("tpc-native-take-zero",()=>reader.Linq<ConcreteJourneyRoot>().Result.Where(row=>row.ParentHolonId==parent).Take(0).ToCosmicListAsync());
        Assert.IsFalse(empty.IsError,empty.Message+empty.Exception);Assert.AreEqual(0,empty.Result.Count);
        var point=await Timed("tpc-legacy-point",()=>provider.LoadHolonAsync(text.Id,loadChildren:false));
        Assert.IsFalse(point.IsError,point.Message+point.Exception);Assert.AreEqual(text.Name,point.Result.Name);
        Assert.IsTrue(point.MetaData.ContainsKey(CosmicConcreteTypeRoute.StorageBindingResultKey));
        var children=await Timed("tpc-legacy-parent",()=>provider.LoadHolonsForParentAsync(parent,loadChildren:false));
        Assert.IsFalse(children.IsError,children.Message+children.Exception);
        CollectionAssert.AreEquivalent(new[]{text.Id,flag.Id},children.Result.Select(row=>row.Id).ToArray());
        var selected=(ConcreteJourneyText)rows.Result[0];selected.Code="updated-native-business-text";selected.Score=41;
        var update=await Timed("tpc-update",()=>reader.SaveChangesAsync(new CosmicWriteOptions(Guid.NewGuid())));
        Assert.IsFalse(update.IsError,update.Message+update.Exception);Assert.IsTrue(update.IsSaved);
        Assert.AreNotEqual(oldRevision,CosmicConcurrency.GetProviderRevisionId(selected,adapter.QueryProviderType));
        Assert.IsTrue(oldVersion > 0, "The original committed version must address an immutable revision.");
        var archived=await Timed("tpc-immutable-version",()=>provider.LoadHolonAsync(text.Id,loadChildren:false,version:oldVersion));
        Assert.IsFalse(archived.IsError,archived.Message+archived.Exception);
        Assert.IsNotNull(archived.Result, "The original version must exist in the enabled native archive.");
        Assert.AreEqual(oldRevision,CosmicConcurrency.GetProviderRevisionId(archived.Result,adapter.QueryProviderType));
        Assert.AreEqual("native-business-text",archived.Result.MetaData["tpc_code"]?.ToString());
        using(var foreign=CosmicSession.Create(manager,adapter,CosmicQueryReadAccess.OwnerOrPublic(Guid.NewGuid()).Result,model).Result)
        {
            var visible=await Timed("tpc-foreign-source-policy",()=>foreign.Linq<ConcreteJourneyRoot>().Result.Where(row=>row.ParentHolonId==parent).ToCosmicListAsync());
            Assert.IsFalse(visible.IsError,visible.Message+visible.Exception);Assert.AreEqual(text.Id,visible.Result.Single().Id);
        }
        Assert.IsFalse(reader.Remove(selected,softDelete:false).IsError);
        var deleted=await Timed("tpc-hard-delete",()=>reader.SaveChangesAsync(new CosmicWriteOptions(Guid.NewGuid())));
        Assert.IsFalse(deleted.IsError,deleted.Message+deleted.Exception);Assert.IsTrue(deleted.IsSaved);
        await Timed("tpc-native-physical-delete",()=>physicalCheckpoint(model, 1,text.Id,flag.Id));
        using(var fresh=CosmicSession.Create(manager,adapter,access,model).Result)
        {
            var remaining=await Timed("tpc-after-hard-delete",()=>fresh.Linq<ConcreteJourneyRoot>().Result.Where(row=>row.ParentHolonId==parent).ToCosmicListAsync());
            Assert.IsFalse(remaining.IsError,remaining.Message+remaining.Exception);Assert.AreEqual(flag.Id,remaining.Result.Single().Id);
        }
        // Reuse the surviving owned row. This is the real legacy ordinary
        // provider write owner, outside a session/model or conditional request.
        var detached=Newtonsoft.Json.JsonConvert.DeserializeObject<ConcreteJourneyFlag>(
            Newtonsoft.Json.JsonConvert.SerializeObject(flag))!;
        detached.MetaData=new();detached.Name="ordinary-detached-without-metadata";
        var beforeOrdinary=CosmicConcurrency.GetProviderRevisionId(flag,adapter.QueryProviderType);
        var ordinary=await Timed("tpc-ordinary-detached",()=>provider.SaveHolonAsync(detached,saveChildren:false));
        Assert.IsFalse(ordinary.IsError,ordinary.Message+ordinary.Exception);Assert.IsTrue(ordinary.IsSaved);
        var ordinaryPoint=await Timed("tpc-ordinary-route-restored",()=>provider.LoadHolonAsync(flag.Id,loadChildren:false));
        Assert.IsFalse(ordinaryPoint.IsError,ordinaryPoint.Message+ordinaryPoint.Exception);
        Assert.AreEqual(detached.Name,ordinaryPoint.Result.Name);
        Assert.AreEqual("flag",ordinaryPoint.Result.MetaData["tpc_kind"]?.ToString());
        var restoredRoute=CosmicConcreteTypeRoute.ReadFrom(ordinaryPoint.Result);
        Assert.IsFalse(restoredRoute.IsError,restoredRoute.Message);Assert.IsNotNull(restoredRoute.Result);
        var afterOrdinary=CosmicConcurrency.GetProviderRevisionId(ordinaryPoint.Result,adapter.QueryProviderType);
        Assert.AreNotEqual(beforeOrdinary,afterOrdinary);
        var conflicting=Newtonsoft.Json.JsonConvert.DeserializeObject<ConcreteJourneyFlag>(
            Newtonsoft.Json.JsonConvert.SerializeObject(ordinary.Result))!;
        conflicting.MetaData=new(){{"tpc_kind","text"}};conflicting.Name="must-never-be-persisted";
        var refused=await Timed("tpc-ordinary-conflicting-discriminator",()=>provider.SaveHolonAsync(conflicting,saveChildren:false));
        Assert.IsTrue(refused.IsError);Assert.IsFalse(refused.IsSaved);
        var protectedPoint=await Timed("tpc-ordinary-conflict-unchanged",()=>provider.LoadHolonAsync(flag.Id,loadChildren:false));
        Assert.IsFalse(protectedPoint.IsError,protectedPoint.Message+protectedPoint.Exception);
        Assert.AreEqual(detached.Name,protectedPoint.Result.Name);
        Assert.AreEqual("flag",protectedPoint.Result.MetaData["tpc_kind"]?.ToString());
        Assert.AreEqual(afterOrdinary,CosmicConcurrency.GetProviderRevisionId(protectedPoint.Result,adapter.QueryProviderType));
        await Timed("tpc-native-physical-ordinary",()=>physicalCheckpoint(model, 1,Guid.Empty,flag.Id));
        var evidence = new Dictionary<string,bool>{
            ["realPhysicalPartitionsRegistered"]=true,["abstractBaseReturnsActualLeafTypes"]=true,
            ["nativePayloadSeparateFromMinimalLocator"]=true,
            ["ordinaryDetachedRouteAndDiscriminatorRestored"]=true,["conflictingOrdinaryDiscriminatorRefusedAtomically"]=true,
            ["nativeBaseCountAndTakeZero"]=true,["legacyIdAndParentReturnFullPayload"]=true,
            ["actualStorageFencePublished"]=true,["nativeUpdateChangesRevision"]=true,
            ["archivedFullPayloadUnchanged"]=true,["actorReadPolicyPreserved"]=true,["hardDeleteRemovesGlobalRoute"]=true};
        if (verifyRecovery != null)
        {
            await Timed("tpc-hard-delete-recovery-and-replay", async () =>
            {
                await verifyRecovery(actor, protectedPoint.Result);
                return true;
            });
            evidence.Add("hardDeleteReceiptRecoveredAndReplayed", true);
        }
        return new NativeFixtureJourneyProof(evidence.Count, verifyRecovery == null ? 4 : 5, evidence);
    }

    private static async Task<bool> VerifySqlitePhysicalPartitions(
        IOASISStorageProvider provider, CosmicModel model, int expectedLocators, Guid textId, Guid flagId)
    {
        // The existing outer fixture owns the isolated SQLite file. Inspect
        // actual SDK tables, not a mocked provider or query-plan string.
        var field=provider.GetType().GetField("_ownConnectionString",System.Reflection.BindingFlags.Instance|System.Reflection.BindingFlags.NonPublic);
        Assert.IsNotNull(field);var configured=(string)field!.GetValue(provider)!;
        var settings=new Microsoft.Data.Sqlite.SqliteConnectionStringBuilder(configured)
            {Mode=Microsoft.Data.Sqlite.SqliteOpenMode.ReadOnly,Pooling=false};
        using var connection=new Microsoft.Data.Sqlite.SqliteConnection(settings.ToString());await connection.OpenAsync();
        using var transaction=connection.BeginTransaction(deferred:true);
        using var command=connection.CreateCommand();command.Transaction=transaction;
        command.CommandText="SELECT count(*) FROM Holon WHERE Id IN ($text,$flag) AND Name IS NULL AND Description IS NULL AND CustomHolonType IS NULL AND PersistentValueJson='{}' AND (SELECT count(*) FROM json_each(MetaDataJson))=1";
        command.Parameters.AddWithValue("$text",textId.ToString("D"));command.Parameters.AddWithValue("$flag",flagId.ToString("D"));
        Assert.AreEqual((long)expectedLocators,(long)command.ExecuteScalar()!);
        long physical=0;
        foreach(var partition in model.ConcreteTypeHierarchies.Single().Manifest.Partitions)
        {
            command.CommandText="SELECT count(*) FROM \""+partition.Name+"\" WHERE Id IN ($text,$flag) AND Name IS NOT NULL AND (SELECT count(*) FROM json_each(MetaDataJson))>1";
            physical+=(long)command.ExecuteScalar()!;
        }
        Assert.AreEqual((long)expectedLocators,physical);return true;
    }
}
