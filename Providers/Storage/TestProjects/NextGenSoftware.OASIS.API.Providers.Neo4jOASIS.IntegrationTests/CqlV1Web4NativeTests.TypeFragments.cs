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
    public class TptRecordHolon:Holon {public string Caption {get;set;}="";}
    public sealed class TptScoreHolon:TptRecordHolon {public int Score {get;set;}}
    public sealed class TptFlagHolon:TptRecordHolon {public bool Flag {get;set;}}

    // Opt in by exact method filter after the actual provider source/guard is enrolled.
    [DataTestMethod] [DataRow("MongoDBOASIS")] [DataRow("SQLLiteDBOASIS")] [DataRow("Neo4jOASIS")]
    public Task NativeTypeFragmentsPreserveQueriesAndRequiredParts(string providerName)
        =>RunGroupedDistinctNativeFixture(providerName,false,nativeJourney:VerifyTypeFragmentJourney,
            nativeJourneySuffix:"-type-fragments-native.json");

    private static Task<NativeFixtureJourneyProof> VerifyTypeFragmentJourney(
        IOASISStorageProvider provider,List<Guid> owned,Dictionary<string,long> timings)
        =>VerifyTypeFragmentJourneyWithModel(provider,owned,timings,null);

    private static async Task<NativeFixtureJourneyProof> VerifyTypeFragmentJourneyWithModel(
        IOASISStorageProvider provider,List<Guid> owned,Dictionary<string,long> timings,CosmicModel modelOverride)
    {
        var adapter=(ICosmicQueryStorageProvider)provider;var actor=Guid.NewGuid();
        var dna=new OASISDNA{OASIS=new NextGenSoftware.OASIS.API.DNA.OASIS{HyperDriveMode=HyperDriveModes.V2,
            StorageProviders=new StorageProviderSettings{LogSwitchingProviders=false}}};
        var registry=new ProviderManager(null,dna){IsAutoFailOverEnabled=false,IsAutoReplicationEnabled=false,IsAutoLoadBalanceEnabled=false};
        var manager=new HolonManager(provider,dna,registry);var access=CosmicQueryReadAccess.OwnerOrPublic(actor).Result;
        async Task<T> Timed<T>(string name,Func<Task<T>> action)
        {var clock=System.Diagnostics.Stopwatch.StartNew();try{return await action();}finally{timings.Add(name,clock.ElapsedMilliseconds);}}
        var model=modelOverride;
        if(model==null)
        {
            var builder=new CosmicModelBuilder();
            builder.Entity<TptRecordHolon>().Property(row=>row.Caption).HasMetadataKey("tpt_caption");
            builder.Entity<TptScoreHolon>().Property(row=>row.Score).HasMetadataKey("tpt_score");
            builder.Entity<TptFlagHolon>().Property(row=>row.Flag).HasMetadataKey("tpt_flag");
            builder.Entity<TptRecordHolon>().HasDiscriminator("tpt_kind").HasValue<TptRecordHolon>("record")
                .HasValue<TptScoreHolon>("score").HasValue<TptFlagHolon>("flag").UseTablePerType();
            var built=builder.Build();Assert.IsFalse(built.IsError,built.Message+built.Exception);model=built.Result;
        }
        Assert.IsTrue(model.UsesTypeFragments);
        var scorePart=model.TypeFragments(typeof(TptScoreHolon)).Single();
        var flagPart=model.TypeFragments(typeof(TptFlagHolon)).Single();
        var plain=new TptRecordHolon{Id=Guid.NewGuid(),Name="plain",Caption="root",CreatedByAvatarId=actor,IsActive=true,IsPublic=true};
        var score=new TptScoreHolon{Id=Guid.NewGuid(),Name="score",Caption="scored",Score=17,CreatedByAvatarId=actor,IsActive=true,IsPublic=true};
        var flag=new TptFlagHolon{Id=Guid.NewGuid(),Name="flag",Caption="flagged",Flag=true,CreatedByAvatarId=actor,IsActive=true,IsPublic=true};
        var scorePartId=scorePart.PartId(score.Id);var flagPartId=flagPart.PartId(flag.Id);
        var ids=new[]{plain.Id,score.Id,flag.Id,scorePartId,flagPartId};owned.AddRange(ids);
        using(var writer=CosmicSession.Create(manager,adapter,access,model).Result)
        {
            Assert.IsFalse(writer.Add(plain).IsError);Assert.IsFalse(writer.Add(score).IsError);Assert.IsFalse(writer.Add(flag).IsError);
            var saved=await Timed("tpt-create",()=>writer.SaveChangesAsync(new CosmicWriteOptions(Guid.NewGuid())));
            Assert.IsFalse(saved.IsError,saved.Message+saved.Exception);Assert.IsTrue(saved.IsSaved);
        }
        using var raw=CosmicSession.Create(manager,adapter,access).Result;
        var physical=await Timed("tpt-physical",()=>raw.Linq<Holon>().Result.Where(row=>ids.Contains(row.Id)).ToCosmicListAsync());
        Assert.IsFalse(physical.IsError,physical.Message+physical.Exception);Assert.AreEqual(5,physical.Result.Count);
        var rows=physical.Result.ToDictionary(row=>row.Id);
        foreach(var id in new[]{plain.Id,score.Id,flag.Id})
        {Assert.IsTrue(rows[id].MetaData.ContainsKey("tpt_caption"));Assert.IsFalse(rows[id].MetaData.ContainsKey("tpt_score"));Assert.IsFalse(rows[id].MetaData.ContainsKey("tpt_flag"));}
        Assert.AreEqual(score.Id,rows[scorePartId].ParentHolonId);Assert.AreEqual(scorePart.Name,rows[scorePartId].Name);
        Assert.AreEqual(flag.Id,rows[flagPartId].ParentHolonId);Assert.AreEqual(flagPart.Name,rows[flagPartId].Name);
        Assert.AreEqual(17,int.Parse(rows[scorePartId].MetaData["tpt_score"].ToString()!,System.Globalization.CultureInfo.InvariantCulture));Assert.AreEqual(true,bool.Parse(rows[flagPartId].MetaData["tpt_flag"].ToString()!));
        using var reader=CosmicSession.Create(manager,adapter,access,model).Result;
        var all=await Timed("tpt-base",()=>reader.Linq<TptRecordHolon>().Result.OrderBy(row=>row.Name).ToCosmicListAsync());
        Assert.IsFalse(all.IsError,all.Message+all.Exception);Assert.AreEqual(3,all.Result.Count);
        Assert.AreEqual("root",all.Result.Single(row=>row.Id==plain.Id).Caption);
        var loadedScore=(TptScoreHolon)all.Result.Single(row=>row.Id==score.Id);Assert.AreEqual(17,loadedScore.Score);
        var loadedFlag=(TptFlagHolon)all.Result.Single(row=>row.Id==flag.Id);Assert.IsTrue(loadedFlag.Flag);
        var selected=await Timed("tpt-derived-query",()=>reader.Linq<TptScoreHolon>().Result.Where(row=>row.Score>10)
            .OrderByDescending(row=>row.Score).Skip(0).Take(1).Select(row=>new{row.Id,row.Score,row.Caption}).ToCosmicListAsync());
        Assert.IsFalse(selected.IsError,selected.Message+selected.Exception);Assert.AreEqual(score.Id,selected.Result.Single().Id);Assert.AreEqual(17,selected.Result.Single().Score);Assert.AreEqual("scored",selected.Result.Single().Caption);
        loadedScore.Score=23;
        var updated=await Timed("tpt-update",()=>reader.SaveChangesAsync(new CosmicWriteOptions(Guid.NewGuid())));
        Assert.IsFalse(updated.IsError,updated.Message+updated.Exception);Assert.IsTrue(updated.IsSaved);
        using var verifier=CosmicSession.Create(manager,adapter,access,model).Result;
        var updatedRead=await Timed("tpt-updated-query",()=>verifier.Linq<TptScoreHolon>().Result.Where(row=>row.Score==23).AsCosmicNoTracking().ToCosmicListAsync());
        Assert.IsFalse(updatedRead.IsError,updatedRead.Message+updatedRead.Exception);Assert.AreEqual(score.Id,updatedRead.Result.Single().Id);
        Assert.IsFalse(reader.Remove(loadedFlag,softDelete:false).IsError);
        var deleted=await Timed("tpt-delete",()=>reader.SaveChangesAsync(new CosmicWriteOptions(Guid.NewGuid())));
        Assert.IsFalse(deleted.IsError,deleted.Message+deleted.Exception);Assert.IsTrue(deleted.IsDeleted||deleted.IsSaved);
        var gone=await Timed("tpt-delete-physical",()=>raw.Linq<Holon>().Result.Where(row=>row.Id==flag.Id||row.Id==flagPartId).AsCosmicNoTracking().ToCosmicListAsync());
        Assert.IsFalse(gone.IsError,gone.Message+gone.Exception);Assert.AreEqual(0,gone.Result.Count);
        using var foreign=CosmicSession.Create(manager,adapter,CosmicQueryReadAccess.OwnerOrPublic(Guid.NewGuid()).Result,model).Result;
        var visible=await Timed("tpt-foreign-before",()=>foreign.Linq<TptScoreHolon>().Result.Where(row=>row.Score==23).AsCosmicNoTracking().ToCosmicListAsync());
        Assert.IsFalse(visible.IsError,visible.Message+visible.Exception);Assert.AreEqual(score.Id,visible.Result.Single().Id);
        var healthyCount=await Timed("tpt-healthy-count",()=>foreign.Linq<TptRecordHolon>().Result.ToCosmicCountAsync());
        Assert.IsFalse(healthyCount.IsError,healthyCount.Message+healthyCount.Exception);Assert.AreEqual(2,healthyCount.Result);
        // Refresh the actual part after the typed update to retain the accepted native revision.
        using var partWriter=CosmicSession.Create(manager,adapter,access).Result;
        var actualPart=await Timed("tpt-part-current",()=>partWriter.Linq<Holon>().Result.Where(row=>row.Id==scorePartId).ToCosmicSingleAsync());
        Assert.IsFalse(actualPart.IsError,actualPart.Message+actualPart.Exception);
        actualPart.Result.IsPublic=false;
        var hidden=await Timed("tpt-part-hide",()=>partWriter.SaveChangesAsync(new CosmicWriteOptions(Guid.NewGuid())));
        Assert.IsFalse(hidden.IsError,hidden.Message+hidden.Exception);Assert.IsTrue(hidden.IsSaved);
        var foreignFalse=await Timed("tpt-foreign-false-window",()=>foreign.Linq<TptScoreHolon>().Result.Where(row=>row.Score<0).Take(0).AsCosmicNoTracking().ToCosmicListAsync());
        Assert.IsTrue(foreignFalse.IsError,"A false predicate/empty page must not hide an unauthorized required fragment.");
        var foreignCount=await Timed("tpt-foreign-count",()=>foreign.Linq<TptRecordHolon>().Result.Take(0).ToCosmicCountAsync());
        Assert.IsTrue(foreignCount.IsError,"Base-type COUNT must validate applicable runtime segments even for Take(0).");
        actualPart.Result.IsPublic=true;
        var restored=await Timed("tpt-part-restore",()=>partWriter.SaveChangesAsync(new CosmicWriteOptions(Guid.NewGuid())));
        Assert.IsFalse(restored.IsError,restored.Message+restored.Exception);Assert.IsTrue(restored.IsSaved);
        Assert.IsFalse(partWriter.Remove(actualPart.Result,softDelete:false).IsError);
        var missing=await Timed("tpt-part-remove",()=>partWriter.SaveChangesAsync(new CosmicWriteOptions(Guid.NewGuid())));
        Assert.IsFalse(missing.IsError,missing.Message+missing.Exception);Assert.IsTrue(missing.IsDeleted||missing.IsSaved);
        var missingFalse=await Timed("tpt-missing-false-window",()=>verifier.Linq<TptScoreHolon>().Result.Where(row=>row.Score<0).Take(0).AsCosmicNoTracking().ToCosmicListAsync());
        Assert.IsTrue(missingFalse.IsError,"An absent required fragment must survive false filters and Take(0).");
        var missingCount=await Timed("tpt-missing-count",()=>verifier.Linq<TptRecordHolon>().Result.Take(0).ToCosmicCountAsync());
        Assert.IsTrue(missingCount.IsError,"Base COUNT must reject an absent runtime segment before pagination.");
        return new NativeFixtureJourneyProof(8,6,new Dictionary<string,bool>{
            ["physicalRootAndTypeSeparation"]=true,["baseRuntimeHydration"]=true,["nativeDerivedFilterOrderProjectionPage"]=true,
            ["atomicDerivedUpdate"]=true,["atomicRootAndPartDelete"]=true,["freshFragmentAuthorization"]=true,
            ["protectedMissingFragment"]=true,["baseCountAndEmptyWindowIntegrity"]=true});
    }
}
