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
    public sealed class MigrationBefore:Holon
    {public int Score {get;set;} public string Caption {get;set;}=""; public string Legacy {get;set;}=""; public decimal RetiredAmount {get;set;}}
    public sealed class MigrationAfter:Holon
    {public long Score {get;set;} public string Caption {get;set;}=""; public string Added {get;set;}=""; public decimal AddedAmount {get;set;}}
    private const decimal MigrationPreciseRetired=12345678901234567890.12345678m;
    private const decimal MigrationPreciseDefault=98765432109876543210.87654321m;
    public sealed class MigrationAssociationProfile:Holon
    {public Guid TargetId {get;set;}}
    private static CosmicModel MigrationBeforeModel()
    {
        var builder=new CosmicModelBuilder();var entity=builder.Entity<MigrationBefore>();
        entity.Property(r=>r.Score).HasMetadataKey("migration.left");
        entity.Property(r=>r.Caption).IsRequired().HasMaxLength(40).HasMetadataKey("migration.right");
        entity.Property(r=>r.Legacy).IsRequired().HasMetadataKey("migration.retire");
        entity.Property(r=>r.RetiredAmount).HasMetadataKey("migration.retiredAmount");
        return builder.Build().Result;
    }
    private static CosmicModel MigrationAfterModel()
    {
        var builder=new CosmicModelBuilder();var entity=builder.Entity<MigrationAfter>();
        entity.Property(r=>r.Score).HasMetadataKey("migration.right");
        entity.Property(r=>r.Caption).IsRequired().HasMaxLength(40).HasMetadataKey("migration.left");
        entity.Property(r=>r.Added).IsRequired().HasMetadataKey("migration.added");
        entity.Property(r=>r.AddedAmount).HasMetadataKey("migration.addedAmount");
        return builder.Build().Result;
    }
    [TestMethod]
    public void LogicalMigrationSnapshotsAndInverseStepsAreFrozenAndRequireExplicitDefaults()
    {
        var before=MigrationBeforeModel().CaptureMigrationSnapshot<MigrationBefore>("native-migration","v1");
        var after=MigrationAfterModel().CaptureMigrationSnapshot<MigrationAfter>("native-migration","v2");
        Assert.IsFalse(before.IsError,before.Message+before.Exception);Assert.IsFalse(after.IsError,after.Message+after.Exception);
        Assert.ThrowsException<ArgumentException>(()=>new CosmicModelMigrationPlan(before.Result,after.Result));
        var defaults=new Dictionary<string,object>{{"Added","explicit-default"},{"AddedAmount",MigrationPreciseDefault}};
        var plan=new CosmicModelMigrationPlan(before.Result,after.Result,defaults);defaults["Added"]="changed-after-capture";
        Assert.AreEqual(7,plan.Up.Count);Assert.AreEqual(7,plan.Down.Count);
        Assert.AreEqual(CosmicModelMigrationStepKind.Add,plan.Up[0].Kind);
        CollectionAssert.AreEqual(plan.Up.Select(s=>s.PropertyName).Reverse().ToArray(),plan.Down.Select(s=>s.PropertyName).ToArray());
        Assert.AreNotEqual(before.Result.Fingerprint,after.Result.Fingerprint);
        Assert.AreEqual(before.Result.Fingerprint,MigrationBeforeModel().CaptureMigrationSnapshot<MigrationBefore>("native-migration","v1").Result.Fingerprint);
        Assert.AreEqual(plan.Fingerprint,new CosmicModelMigrationPlan(before.Result,after.Result,
            new Dictionary<string,object>{{"Added","explicit-default"},{"AddedAmount",MigrationPreciseDefault}}).Fingerprint);
        Assert.IsTrue(MigrationBeforeModel().CaptureMigrationSnapshot<Holon>("native-migration","unsupported-contract").IsError);
        var composed=new CosmicModelBuilder();var linked=composed.Entity<MigrationAssociationProfile>();
        linked.Property(r=>r.TargetId).HasMetadataKey("migration.target");
        linked.HasPolymorphicReference(r=>r.TargetId,"migration.target.kind")
            .HasTarget<MigrationAssociationProfile>("self");
        var composedModel=composed.Build();Assert.IsFalse(composedModel.IsError,composedModel.Message+composedModel.Exception);
        Assert.AreEqual(1,composedModel.Result.EntityTypes.Count,"The control must bypass the simple entity-count refusal.");
        var unsupported=composedModel.Result.CaptureMigrationSnapshot<MigrationAssociationProfile>("native-migration","linked");
        Assert.IsTrue(unsupported.IsError);Assert.AreEqual("COSMIC_MIGRATION_MODEL_UNSUPPORTED",unsupported.ErrorCode);
        Assert.IsFalse(unsupported.IsSaved);Assert.IsFalse(unsupported.HasAnyHolonsChanged);
    }
    [DataTestMethod] [DataRow("MongoDBOASIS")] [DataRow("SQLLiteDBOASIS")] [DataRow("Neo4jOASIS")]
    public Task NativeLogicalModelMigrationsPreserveDataAcrossReversibleChanges(string providerName)
        =>RunGroupedDistinctNativeFixture(providerName,false,nativeJourney:VerifyLogicalMigrationJourney,
            nativeJourneySuffix:"-logical-migrations-native.json");
    private static async Task<NativeFixtureJourneyProof> VerifyLogicalMigrationJourney(IOASISStorageProvider provider,List<Guid> owned,Dictionary<string,long> timings)
    {
        var adapter=(ICosmicQueryStorageProvider)provider;var actor=Guid.NewGuid();
        var dna=new OASISDNA{OASIS=new NextGenSoftware.OASIS.API.DNA.OASIS{HyperDriveMode=HyperDriveModes.V2,
            StorageProviders=new StorageProviderSettings{LogSwitchingProviders=false}}};
        var registry=new ProviderManager(null,dna){IsAutoFailOverEnabled=false,IsAutoReplicationEnabled=false,IsAutoLoadBalanceEnabled=false};
        var manager=new HolonManager(provider,dna,registry);var access=CosmicQueryReadAccess.OwnerOrPublic(actor).Result;
        var beforeModel=MigrationBeforeModel();var afterModel=MigrationAfterModel();
        var before=beforeModel.CaptureMigrationSnapshot<MigrationBefore>("native-migration","v1");
        var after=afterModel.CaptureMigrationSnapshot<MigrationAfter>("native-migration","v2");
        Assert.IsFalse(before.IsError,before.Message+before.Exception);Assert.IsFalse(after.IsError,after.Message+after.Exception);
        var plan=new CosmicModelMigrationPlan(before.Result,after.Result,new Dictionary<string,object>{{"Added","explicit-default"},{"AddedAmount",MigrationPreciseDefault}});
        var rows=new[]{new MigrationBefore{Id=Guid.NewGuid(),Name="migration-one",Score=7,Caption="alpha",Legacy="preserve-one",RetiredAmount=MigrationPreciseRetired,IsActive=true,IsPublic=true},
            new MigrationBefore{Id=Guid.NewGuid(),Name="migration-two",Score=9,Caption="beta",Legacy="preserve-two",RetiredAmount=MigrationPreciseRetired+1m,IsActive=true,IsPublic=true}};
        foreach(var row in rows){owned.Add(row.Id);row.MetaData["unmapped-preserved"]="unchanged";}
        async Task<T> Timed<T>(string name,Func<Task<T>> action)
        {var timer=System.Diagnostics.Stopwatch.StartNew();try{return await action();}finally{timings.Add(name,timer.ElapsedMilliseconds);}}
        using(var seed=CosmicSession.Create(manager,adapter,access,beforeModel).Result)
        {
            foreach(var row in rows)Assert.IsFalse(seed.Add(row).IsError);
            var saved=await Timed("migration-seed",()=>seed.SaveChangesAsync(new CosmicWriteOptions(Guid.NewGuid())));
            Assert.IsFalse(saved.IsError,saved.Message+saved.Exception);Assert.IsTrue(saved.IsSaved);
        }
        var initial=rows.ToDictionary(r=>r.Id,r=>CosmicConcurrency.GetProviderRevisionId(r,adapter.QueryProviderType)!.Value);
        async Task<NextGenSoftware.OASIS.Common.OASISResult<CosmicModelMigrationReceipt>> Migrate(
            string name,CosmicModelMigrationDirection direction,IReadOnlyDictionary<Guid,Guid> revisions,
            CosmicQueryReadAccess? policy=null,bool unversioned=false)
            =>await Timed(name,()=>CosmicModelMigrations.ExecuteAsync(manager,adapter,policy??access,plan,direction,revisions,
                Guid.NewGuid(),allowUnversionedSource:unversioned));
        var denied=await Migrate("migration-foreign-refused",CosmicModelMigrationDirection.Up,initial,
            CosmicQueryReadAccess.OwnerOrPublic(Guid.NewGuid()).Result,true);
        Assert.IsTrue(denied.IsError);Assert.AreEqual("COSMIC_MIGRATION_WRITE_DENIED",denied.ErrorCode);Assert.IsFalse(denied.IsSaved);
        var up=await Migrate("migration-up",CosmicModelMigrationDirection.Up,initial,unversioned:true);
        Assert.IsFalse(up.IsError,up.Message+up.Exception);Assert.IsTrue(up.IsSaved);Assert.AreEqual(2,up.Result.Revisions.Count);
        Assert.IsNull(up.Result.HistoryRecordId);Assert.AreEqual(2,up.SavedCount,"Ordinary M26 must not add a bundle history row.");
        using(var read=CosmicSession.Create(manager,adapter,access,afterModel).Result)
        {
            var ids=rows.Select(r=>r.Id).ToArray();
            var found=await Timed("migration-up-native-query",()=>read.Linq<MigrationAfter>().Result
                .Where(r=>ids.Contains(r.Id)&&r.Score>=7).OrderBy(r=>r.Score).ToCosmicListAsync());
            Assert.IsFalse(found.IsError,found.Message+found.Exception);
            CollectionAssert.AreEqual(new long[]{7,9},found.Result.Select(r=>r.Score).ToArray());
            CollectionAssert.AreEqual(new[]{"alpha","beta"},found.Result.Select(r=>r.Caption).ToArray());
            Assert.IsTrue(found.Result.All(r=>r.Added=="explicit-default"&&r.AddedAmount==MigrationPreciseDefault&&r.MetaData["unmapped-preserved"].ToString()=="unchanged"));
            var changed=found.Result[0];changed.AddedAmount=MigrationPreciseDefault+0.00000001m;
            var saved=await Timed("migration-added-business-edit",()=>read.SaveChangesAsync(new CosmicWriteOptions(Guid.NewGuid())));
            Assert.IsFalse(saved.IsError,saved.Message+saved.Exception);Assert.IsTrue(saved.IsSaved);
            var current=found.Result.ToDictionary(r=>r.Id,r=>CosmicConcurrency.GetProviderRevisionId(r,adapter.QueryProviderType)!.Value);
            var refuseDrop=await Migrate("migration-down-preserves-changed-added",CosmicModelMigrationDirection.Down,current);
            Assert.IsTrue(refuseDrop.IsError);Assert.IsFalse(refuseDrop.IsSaved);
            changed.AddedAmount=MigrationPreciseDefault;
            var restored=await Timed("migration-restore-explicit-default",()=>read.SaveChangesAsync(new CosmicWriteOptions(Guid.NewGuid())));
            Assert.IsFalse(restored.IsError,restored.Message+restored.Exception);Assert.IsTrue(restored.IsSaved);
            initial=found.Result.ToDictionary(r=>r.Id,r=>CosmicConcurrency.GetProviderRevisionId(r,adapter.QueryProviderType)!.Value);
        }
        var repeated=await Migrate("migration-repeated-up-refused",CosmicModelMigrationDirection.Up,initial,unversioned:true);
        Assert.IsTrue(repeated.IsError);Assert.IsFalse(repeated.IsSaved);
        var stale=await Migrate("migration-stale-down-refused",CosmicModelMigrationDirection.Down,up.Result.Revisions);
        Assert.IsTrue(stale.IsError);Assert.AreEqual("COSMIC_MIGRATION_REVISION_CONFLICT",stale.ErrorCode);Assert.IsFalse(stale.IsSaved);
        var down=await Migrate("migration-down",CosmicModelMigrationDirection.Down,initial);
        Assert.IsFalse(down.IsError,down.Message+down.Exception);Assert.IsTrue(down.IsSaved);
        Assert.IsNull(down.Result.HistoryRecordId);Assert.AreEqual(2,down.SavedCount);
        using(var read=CosmicSession.Create(manager,adapter,access,beforeModel).Result)
        {
            var ids=rows.Select(r=>r.Id).ToArray();
            var found=await Timed("migration-down-native-query",()=>read.Linq<MigrationBefore>().Result
                .Where(r=>ids.Contains(r.Id)).OrderBy(r=>r.Score).ToCosmicListAsync());
            Assert.IsFalse(found.IsError,found.Message+found.Exception);
            CollectionAssert.AreEqual(new[]{7,9},found.Result.Select(r=>r.Score).ToArray());
            CollectionAssert.AreEqual(new[]{"preserve-one","preserve-two"},found.Result.Select(r=>r.Legacy).ToArray());
            CollectionAssert.AreEqual(new[]{MigrationPreciseRetired,MigrationPreciseRetired+1m},found.Result.Select(r=>r.RetiredAmount).ToArray());
            Assert.IsTrue(found.Result.All(r=>!r.MetaData.ContainsKey("migration.added")&&!r.MetaData.ContainsKey("migration.addedAmount")
                &&!r.MetaData.Keys.Any(k=>k.Contains(".retired."))&&r.MetaData["unmapped-preserved"].ToString()=="unchanged"));
        }
        var again=await Migrate("migration-up-again",CosmicModelMigrationDirection.Up,down.Result.Revisions);
        Assert.IsFalse(again.IsError,again.Message+again.Exception);Assert.IsTrue(again.IsSaved);
        using(var read=CosmicSession.Create(manager,adapter,access,afterModel).Result)
        {
            var ids=rows.Select(r=>r.Id).ToArray();
            var found=await Timed("migration-repeat-native-query",()=>read.Linq<MigrationAfter>().Result
                .Where(r=>ids.Contains(r.Id)).OrderBy(r=>r.Score).ToCosmicListAsync());
            Assert.IsFalse(found.IsError,found.Message+found.Exception);Assert.AreEqual(2,found.Result.Count);
            Assert.IsTrue(found.Result.All(r=>r.Added=="explicit-default"&&r.AddedAmount==MigrationPreciseDefault&&r.MetaData.Keys.Any(k=>k.Contains(".retired."))));
        }
        Assert.AreEqual(7,rows[0].Score);Assert.AreEqual("preserve-one",rows[0].Legacy);Assert.AreEqual(MigrationPreciseRetired,rows[0].RetiredAmount);
        return new NativeFixtureJourneyProof(12,6,new Dictionary<string,bool>{
            ["immutableLogicalModelSnapshots"]=true,["orderedReversibleMigrationPlan"]=true,
            ["aliasSwapBeforeWrite"]=true,["losslessNativeScalarDomainChange"]=true,
            ["explicitAddedDefault"]=true,["retiredBeforeImagePreserved"]=true,
            ["changedAddedValueNotDiscarded"]=true,["expectedNativeRevisionRequired"]=true,
            ["foreignReadDoesNotGrantMigration"]=true,["upDownUpArchiveLifecycle"]=true,
            ["populatedNativeTypedQueries"]=true,["sourceCallerAndUnmappedDataPreserved"]=true});
    }
}
