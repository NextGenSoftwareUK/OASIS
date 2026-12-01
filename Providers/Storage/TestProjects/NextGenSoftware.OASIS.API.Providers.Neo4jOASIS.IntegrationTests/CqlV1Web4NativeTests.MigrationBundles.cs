using System.Diagnostics;
using System.Reflection;
using System.Runtime.Loader;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using MongoDB.Driver;
using Newtonsoft.Json.Linq;
using NextGenSoftware.OASIS.API.Core.Enums;
using NextGenSoftware.OASIS.API.Core.Holons;
using NextGenSoftware.OASIS.API.Core.Interfaces;
using NextGenSoftware.OASIS.API.Core.Managers;
using NextGenSoftware.OASIS.API.Core.Queries;
using NextGenSoftware.OASIS.API.DNA;
using NextGenSoftware.OASIS.Common;
namespace NextGenSoftware.OASIS.API.Providers.Neo4jOASIS.IntegrationTests;
public sealed partial class CqlV1Web4NativeTests
{
    private static (CosmicModelMigrationPlan Plan,IReadOnlyDictionary<string,CosmicModelMigrationSnapshot> Profiles) BundleFixturePlan()
    {
        var before=MigrationBeforeModel().CaptureMigrationSnapshot<MigrationBefore>("native-migration","v1");
        var after=MigrationAfterModel().CaptureMigrationSnapshot<MigrationAfter>("native-migration","v2");
        Assert.IsFalse(before.IsError,before.Message+before.Exception);Assert.IsFalse(after.IsError,after.Message+after.Exception);
        var plan=new CosmicModelMigrationPlan(before.Result,after.Result,new Dictionary<string,object>
            {{"Added","explicit-default"},{"AddedAmount",MigrationPreciseDefault}});
        return (plan,new Dictionary<string,CosmicModelMigrationSnapshot>{{"reviewed-v1",before.Result},{"reviewed-v2",after.Result}});
    }
    [TestMethod]
    public void MigrationBundleManifestProfilesAndExactDefaultsAreDeterministic()
    {
        var previousBuilder = new CosmicModelBuilder();
        previousBuilder.Entity<Holon>().HasIndex("original_name", row => row.Name);
        previousBuilder.Entity<Holon>().HasIndex("old_version", row => row.Version);
        var previous = previousBuilder.Build();
        Assert.IsFalse(previous.IsError, previous.Message);

        var currentBuilder = new CosmicModelBuilder();
        currentBuilder.Entity<Holon>().HasIndex("renamed_name", row => row.Name);
        currentBuilder.Entity<Holon>().HasIndex("public_version", row => row.IsPublic, row => row.Version);
        var current = currentBuilder.Build();
        Assert.IsFalse(current.IsError, current.Message);

        foreach (var provider in new[] { ProviderType.MongoDBOASIS, ProviderType.SQLLiteDBOASIS, ProviderType.Neo4jOASIS })
        {
            var up = CosmicNativeIndexMigrationPlan.Compare(previous.Result, current.Result, provider);
            var down = CosmicNativeIndexMigrationPlan.Compare(current.Result, previous.Result, provider);
            Assert.AreEqual(provider, up.Provider);
            Assert.AreEqual(1, up.Additions.Count);
            Assert.AreEqual(1, up.RetirementCandidates.Count);
            CollectionAssert.AreEqual(new[] { "IsPublic", "Version" },
                up.Additions[0].Bindings.Select(binding => binding.PropertyName).ToArray());
            Assert.AreEqual("Version", up.RetirementCandidates[0].Bindings.Single().PropertyName);
            Assert.AreEqual(up.Additions[0].NativeName, down.RetirementCandidates.Single().NativeName);
            Assert.AreEqual(up.RetirementCandidates[0].NativeName, down.Additions.Single().NativeName);
        }
        Assert.ThrowsException<ArgumentException>(() =>
            CosmicNativeIndexMigrationPlan.Compare(previous.Result, current.Result, (ProviderType)int.MaxValue));

        var (plan,profiles)=BundleFixturePlan();var captured=plan.CaptureBundle("reviewed-v1","reviewed-v2");
        Assert.IsFalse(captured.IsError,captured.Message+captured.Exception);var bundle=captured.Result;
        Assert.AreEqual(bundle.ToJson(),plan.CaptureBundle("reviewed-v1","reviewed-v2").Result.ToJson());
        var parsed=CosmicMigrationBundle.Parse(bundle.ToJson());Assert.IsFalse(parsed.IsError,parsed.Message+parsed.Exception);
        Assert.AreEqual(bundle.Fingerprint,parsed.Result.Fingerprint);
        var resolved=parsed.Result.Resolve(profiles);Assert.IsFalse(resolved.IsError,resolved.Message+resolved.Exception);
        Assert.AreEqual(plan.Fingerprint,resolved.Result.Fingerprint);
        var manifest=JObject.Parse(bundle.ToJson());
        Assert.AreEqual(MigrationPreciseDefault.ToString(System.Globalization.CultureInfo.InvariantCulture),manifest["defaults"]!["AddedAmount"]!.Value<string>());
        Assert.AreEqual("\"explicit-default\"",manifest["defaults"]!["Added"]!.Value<string>());
        Assert.IsTrue(bundle.GenerateCSharpSource().Contains("class Bundle_"+bundle.Fingerprint,StringComparison.Ordinal));
        Assert.AreEqual(bundle.GenerateCSharpSource(),parsed.Result.GenerateCSharpSource());
        Assert.IsTrue(bundle.Resolve(new Dictionary<string,CosmicModelMigrationSnapshot>()).IsError);
        var reversed=new Dictionary<string,CosmicModelMigrationSnapshot>{{"reviewed-v1",profiles["reviewed-v2"]},{"reviewed-v2",profiles["reviewed-v1"]}};
        Assert.IsTrue(bundle.Resolve(reversed).IsError);
        manifest["defaults"]!["AddedAmount"]="0";Assert.IsTrue(CosmicMigrationBundle.Parse(manifest.ToString()).IsError);
        Assert.IsTrue(CosmicMigrationBundle.Parse(bundle.ToJson()+"{}").IsError);
        Assert.IsTrue(CosmicMigrationBundle.Parse(bundle.ToJson().Replace("\"format\":1","\"format\":1,\"format\":1",StringComparison.Ordinal)).IsError);
        Assert.ThrowsException<System.IO.InvalidDataException>(()=>new CosmicModelMigrationPlan(profiles["reviewed-v1"],profiles["reviewed-v2"],
            new Dictionary<string,object>{{"Added","explicit-default"},{"AddedAmount",null!}}));
        var actor=Guid.NewGuid();var operation=Guid.NewGuid();
        var id=bundle.GetHistoryRecordId(ProviderType.MongoDBOASIS,actor,operation,CosmicModelMigrationDirection.Up);
        Assert.IsFalse(id.IsError);Assert.AreNotEqual(Guid.Empty,id.Result);
        Assert.AreEqual(id.Result,parsed.Result.GetHistoryRecordId(ProviderType.MongoDBOASIS,actor,operation,CosmicModelMigrationDirection.Up).Result);
        Assert.AreNotEqual(id.Result,bundle.GetHistoryRecordId(ProviderType.MongoDBOASIS,actor,operation,CosmicModelMigrationDirection.Down).Result);
        Assert.AreNotEqual(id.Result,bundle.GetHistoryRecordId(ProviderType.MongoDBOASIS,Guid.NewGuid(),operation,CosmicModelMigrationDirection.Up).Result);
        Assert.IsTrue(bundle.GetHistoryRecordId(ProviderType.MongoDBOASIS,Guid.Empty,operation,CosmicModelMigrationDirection.Up).IsError);
    }
    [DataTestMethod] [DataRow("MongoDBOASIS")] [DataRow("SQLLiteDBOASIS")] [DataRow("Neo4jOASIS")]
    public Task NativeMigrationBundlesCompileApplyAndReconcileAtomicHistory(string providerName)
        =>RunGroupedDistinctNativeFixture(providerName,false,nativeSourceJourney:VerifyMigrationBundleJourney,
            nativeJourneySuffix:"-migration-bundle-native.json");

    private static async Task<NativeFixtureJourneyProof> VerifyMigrationBundleJourney(IOASISStorageProvider provider,
        string work,string database,MongoClient? mongo,Dictionary<string,long> timings,List<Guid> owned)
    {
        var adapter=(ICosmicQueryStorageProvider)provider;var actor=Guid.NewGuid();
        var access=CosmicQueryReadAccess.OwnerOrPublic(actor).Result;var foreign=CosmicQueryReadAccess.OwnerOrPublic(Guid.NewGuid()).Result;
        var dna=new OASISDNA{OASIS=new NextGenSoftware.OASIS.API.DNA.OASIS{HyperDriveMode=HyperDriveModes.V2,
            StorageProviders=new StorageProviderSettings{LogSwitchingProviders=false}}};
        var registry=new ProviderManager(null,dna){IsAutoFailOverEnabled=false,IsAutoReplicationEnabled=false,IsAutoLoadBalanceEnabled=false};
        var manager=new HolonManager(provider,dna,registry);var (plan,profiles)=BundleFixturePlan();
        var captured=plan.CaptureBundle("reviewed-v1","reviewed-v2");Assert.IsFalse(captured.IsError,captured.Message+captured.Exception);
        var bundle=captured.Result;var manifest=bundle.ToJson();var authority=adapter.QueryProviderType;
        var upOperation=Guid.NewGuid();var downOperation=Guid.NewGuid();var staleOperation=Guid.NewGuid();var foreignOperation=Guid.NewGuid();
        Guid Register(Guid operation,CosmicModelMigrationDirection direction,Guid who)
        {
            var described=bundle.GetHistoryRecordId(authority,who,operation,direction);Assert.IsFalse(described.IsError,described.Message);
            Assert.IsFalse(owned.Contains(described.Result));owned.Add(described.Result);return described.Result;
        }
        var upHistory=Register(upOperation,CosmicModelMigrationDirection.Up,actor);
        var downHistory=Register(downOperation,CosmicModelMigrationDirection.Down,actor);
        var staleHistory=Register(staleOperation,CosmicModelMigrationDirection.Down,actor);
        var foreignHistory=Register(foreignOperation,CosmicModelMigrationDirection.Up,foreign.ActorId);
        async Task<T> Timed<T>(string name,Func<Task<T>> action)
        {var clock=Stopwatch.StartNew();try{return await action();}finally{timings.Add(name,clock.ElapsedMilliseconds);}}
        var load=new AssemblyLoadContext("migration_bundle_"+Guid.NewGuid().ToString("N"),isCollectible:true);
        load.Resolving+=(_,name)=>AppDomain.CurrentDomain.GetAssemblies().FirstOrDefault(assembly=>!assembly.IsDynamic&&assembly.GetName().Name==name.Name);
        try
        {
            var assembly=await Timed("bundle-compile",()=>CompileGeneratedNativeSources(
                new Dictionary<string,string>{{"Bundle.cs",bundle.GenerateCSharpSource()}},work,authority.ToString(),load,migrationBundle:true));
            var module=assembly.GetType("GeneratedCosmicMigrations.Bundle_"+bundle.Fingerprint,throwOnError:true)!;
            Assert.AreEqual(manifest,module.GetField("Manifest")!.GetRawConstantValue());
            var apply=module.GetMethod("ApplyAsync",BindingFlags.Public|BindingFlags.Static)!;Assert.IsNotNull(apply);
            Task<OASISResult<CosmicModelMigrationReceipt>> Apply(CosmicQueryReadAccess policy,CosmicModelMigrationDirection direction,
                IReadOnlyDictionary<Guid,Guid> revisions,Guid operation,bool unversioned=false)
                =>(Task<OASISResult<CosmicModelMigrationReceipt>>)apply.Invoke(null,new object?[]
                    {manager,adapter,policy,profiles,direction,revisions,operation,unversioned,CancellationToken.None})!;
            var rows=new[]{new MigrationBefore{Id=Guid.NewGuid(),Name="bundle-one",Score=7,Caption="alpha",Legacy="preserve-one",
                    RetiredAmount=MigrationPreciseRetired,IsActive=true,IsPublic=true},
                new MigrationBefore{Id=Guid.NewGuid(),Name="bundle-two",Score=9,Caption="beta",Legacy="preserve-two",
                    RetiredAmount=MigrationPreciseRetired+1m,IsActive=true,IsPublic=true}};
            foreach(var row in rows){owned.Add(row.Id);row.MetaData["unmapped-preserved"]="unchanged";}
            using(var seed=CosmicSession.Create(manager,adapter,access,MigrationBeforeModel()).Result)
            {
                foreach(var row in rows)Assert.IsFalse(seed.Add(row).IsError);
                var saved=await Timed("bundle-seed",()=>seed.SaveChangesAsync(new CosmicWriteOptions(Guid.NewGuid())));
                Assert.IsFalse(saved.IsError,saved.Message+saved.Exception);Assert.IsTrue(saved.IsSaved);
            }
            var ids=rows.Select(row=>row.Id).ToArray();
            var initial=rows.ToDictionary(row=>row.Id,row=>CosmicConcurrency.GetProviderRevisionId(row,authority)!.Value);
            async Task<IReadOnlyList<T>> ReadSources<T>(CosmicModel model) where T:class,IHolon,new()
            {
                using var read=CosmicSession.Create(manager,adapter,access,model).Result;
                var query=await read.Linq<T>().Result.Where(row=>ids.Contains(row.Id)).ToCosmicListAsync();
                Assert.IsFalse(query.IsError,query.Message+query.Exception);Assert.AreEqual(2,query.Result.Count);return query.Result;
            }
            async Task<IReadOnlyList<Holon>> ReadHistory(Guid id,CosmicQueryReadAccess policy)
            {
                using var read=CosmicSession.Create(manager,adapter,policy).Result;
                var found=await read.Linq<Holon>().Result.Where(row=>row.Id==id).ToCosmicListAsync();
                Assert.IsFalse(found.IsError,found.Message+found.Exception);return found.Result;
            }
            void Receipt(OASISResult<CosmicModelMigrationReceipt> result,Guid operation,Guid history)
            {
                Assert.IsFalse(result.IsError,result.Message+result.Exception);Assert.IsTrue(result.IsSaved);
                Assert.AreEqual(3,result.SavedCount);Assert.AreEqual(history,result.Result.HistoryRecordId);
                Assert.AreEqual(plan.Fingerprint,result.Result.PlanFingerprint);Assert.AreEqual(2,result.Result.Revisions.Count);
                CollectionAssert.AreEquivalent(ids,result.Result.Revisions.Keys.ToArray());Assert.IsFalse(result.Result.Revisions.ContainsKey(history));
                CollectionAssert.Contains(result.Result.OperationIds.ToArray(),operation);
            }
            void History(OASISResult<CosmicMigrationBundleHistory> found,Guid operation,Guid history,CosmicModelMigrationDirection direction)
            {
                Assert.IsFalse(found.IsError,found.Message+found.Exception);Assert.IsTrue(found.IsLoaded);Assert.IsNotNull(found.Result);
                Assert.AreEqual(history,found.Result.Id);Assert.AreEqual(operation,found.Result.OperationId);Assert.AreEqual(actor,found.Result.ActorId);
                Assert.AreEqual(authority,found.Result.Authority);Assert.AreEqual(direction,found.Result.Direction);
                Assert.AreEqual(bundle.Fingerprint,found.Result.BundleFingerprint);Assert.AreEqual(plan.Fingerprint,found.Result.PlanFingerprint);
                CollectionAssert.AreEquivalent(ids,found.Result.RecordIds.ToArray());
            }
            var denied=await Timed("bundle-foreign-apply",()=>Apply(foreign,CosmicModelMigrationDirection.Up,initial,foreignOperation,true));
            Assert.IsTrue(denied.IsError);Assert.IsFalse(denied.IsSaved);Assert.AreEqual("COSMIC_MIGRATION_WRITE_DENIED",denied.ErrorCode);
            var deniedHistory=await Timed("bundle-foreign-history",()=>CosmicMigrationBundles.GetHistoryAsync(manager,adapter,foreign,manifest,
                CosmicModelMigrationDirection.Up,foreignOperation));Assert.IsFalse(deniedHistory.IsError,deniedHistory.Message);Assert.IsFalse(deniedHistory.IsLoaded);Assert.IsNull(deniedHistory.Result);
            Assert.AreEqual(0,(await ReadHistory(foreignHistory,foreign)).Count);

            var up=await Timed("bundle-up",()=>Apply(access,CosmicModelMigrationDirection.Up,initial,upOperation,true));Receipt(up,upOperation,upHistory);
            History(await Timed("bundle-up-history",()=>CosmicMigrationBundles.GetHistoryAsync(manager,adapter,access,manifest,
                CosmicModelMigrationDirection.Up,upOperation)),upOperation,upHistory,CosmicModelMigrationDirection.Up);
            var upRows=await Timed("bundle-up-native-query",()=>ReadSources<MigrationAfter>(MigrationAfterModel()));
            Assert.IsTrue(upRows.All(row=>row.Added=="explicit-default"&&row.AddedAmount==MigrationPreciseDefault
                &&row.MetaData["unmapped-preserved"].ToString()=="unchanged"));
            CollectionAssert.AreEquivalent(new long[]{7,9},upRows.Select(row=>row.Score).ToArray());
            foreach(var row in upRows)Assert.AreEqual(up.Result.Revisions[row.Id],CosmicConcurrency.GetProviderRevisionId(row,authority));
            var journal=(await ReadHistory(upHistory,access)).Single();Assert.IsFalse(journal.IsPublic);Assert.AreEqual(actor,journal.CreatedByAvatarId);
            var stale=await Timed("bundle-stale-down",()=>Apply(access,CosmicModelMigrationDirection.Down,initial,staleOperation));
            Assert.IsTrue(stale.IsError);Assert.IsFalse(stale.IsSaved);Assert.AreEqual("COSMIC_MIGRATION_REVISION_CONFLICT",stale.ErrorCode);
            var absent=await Timed("bundle-stale-history",()=>CosmicMigrationBundles.GetHistoryAsync(manager,adapter,access,manifest,
                CosmicModelMigrationDirection.Down,staleOperation));Assert.IsFalse(absent.IsError,absent.Message);Assert.IsNull(absent.Result);Assert.IsFalse(absent.IsLoaded);
            Assert.AreEqual(0,(await ReadHistory(staleHistory,access)).Count);
            var unchanged=await Timed("bundle-after-stale-query",()=>ReadSources<MigrationAfter>(MigrationAfterModel()));
            foreach(var row in unchanged){Assert.AreEqual(up.Result.Revisions[row.Id],CosmicConcurrency.GetProviderRevisionId(row,authority));Assert.AreEqual(MigrationPreciseDefault,row.AddedAmount);}
            var down=await Timed("bundle-down",()=>Apply(access,CosmicModelMigrationDirection.Down,up.Result.Revisions,downOperation));Receipt(down,downOperation,downHistory);
            History(await Timed("bundle-down-history",()=>CosmicMigrationBundles.GetHistoryAsync(manager,adapter,access,manifest,
                CosmicModelMigrationDirection.Down,downOperation)),downOperation,downHistory,CosmicModelMigrationDirection.Down);
            var restored=await Timed("bundle-down-native-query",()=>ReadSources<MigrationBefore>(MigrationBeforeModel()));
            CollectionAssert.AreEquivalent(new[]{MigrationPreciseRetired,MigrationPreciseRetired+1m},restored.Select(row=>row.RetiredAmount).ToArray());
            CollectionAssert.AreEquivalent(new[]{"preserve-one","preserve-two"},restored.Select(row=>row.Legacy).ToArray());
            Assert.IsTrue(restored.All(row=>row.MetaData["unmapped-preserved"].ToString()=="unchanged"
                &&!row.MetaData.ContainsKey("migration.added")&&!row.MetaData.ContainsKey("migration.addedAmount")&&!row.MetaData.Keys.Any(key=>key.Contains(".retired."))));
            foreach(var row in restored)Assert.AreEqual(down.Result.Revisions[row.Id],CosmicConcurrency.GetProviderRevisionId(row,authority));
            Assert.AreEqual(0,(await Timed("bundle-foreign-read-history",()=>ReadHistory(upHistory,foreign))).Count);
            History(await Timed("bundle-up-history-after-down",()=>CosmicMigrationBundles.GetHistoryAsync(manager,adapter,access,manifest,
                CosmicModelMigrationDirection.Up,upOperation)),upOperation,upHistory,CosmicModelMigrationDirection.Up);
            Assert.AreEqual(7,rows[0].Score);Assert.AreEqual("preserve-one",rows[0].Legacy);Assert.AreEqual(MigrationPreciseRetired,rows[0].RetiredAmount);
            return new NativeFixtureJourneyProof(11,8,new Dictionary<string,bool>{
                ["generatedCSharpActuallyCompiledAndInvoked"]=true,["hostFrozenProfilesOnly"]=true,["exactDecimalDefaultsAndArchivesPreserved"]=true,
                ["upDownAtomicHistoryCommit"]=true,["sourceOnlyRevisionReceipt"]=true,["staleRefusalCreatesNoHistory"]=true,
                ["foreignPublicReadDoesNotGrantMigration"]=true,["historyPrivateToActor"]=true,["historyNotCurrentSourceStateProof"]=true,
                ["callerAndUnmappedDataPreserved"]=true,["exactHistoryCleanupIdentitiesPreRegistered"]=true});
        }
        finally{load.Unload();}
    }
}
