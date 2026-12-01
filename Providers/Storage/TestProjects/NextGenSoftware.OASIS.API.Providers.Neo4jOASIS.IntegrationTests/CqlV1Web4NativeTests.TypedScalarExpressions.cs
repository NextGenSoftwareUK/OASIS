using Microsoft.VisualStudio.TestTools.UnitTesting;
using NextGenSoftware.OASIS.API.Core.Holons;
using NextGenSoftware.OASIS.API.Core.Interfaces;
using NextGenSoftware.OASIS.API.Core.Managers;
using NextGenSoftware.OASIS.API.Core.Queries;
using NextGenSoftware.OASIS.API.DNA;

namespace NextGenSoftware.OASIS.API.Providers.Neo4jOASIS.IntegrationTests;

public sealed partial class CqlV1Web4NativeTests
{
    [DataTestMethod]
    [DataRow("MongoDBOASIS")][DataRow("SQLLiteDBOASIS")][DataRow("Neo4jOASIS")]
    public Task NativeTypedScalarExpressionsUseMultiplePathsAndSelectedBranches(string providerName)
        =>RunGroupedDistinctNativeFixture(providerName,false,nativeJourney:VerifyTypedScalarExpressions,
            nativeJourneySuffix:"-typed-scalar-expression-native.json");

    private static async Task<NativeFixtureJourneyProof> VerifyTypedScalarExpressions(IOASISStorageProvider provider,
        List<Guid> owned, Dictionary<string,long> timings)
    {
        var adapter=(ICosmicQueryStorageProvider)provider;
        var dna=new OASISDNA{OASIS=new NextGenSoftware.OASIS.API.DNA.OASIS{
            HyperDriveMode=HyperDriveModes.V2,StorageProviders=new StorageProviderSettings{LogSwitchingProviders=false}}};
        var registry=new ProviderManager(null,dna){IsAutoFailOverEnabled=false,IsAutoReplicationEnabled=false,IsAutoLoadBalanceEnabled=false};
        var manager=new HolonManager(provider,dna,registry);var actor=Guid.NewGuid();
        var access=CosmicQueryReadAccess.OwnerOrPublic(actor).Result;
        using var session=CosmicSession.Create(manager,adapter,access).Result;
        async Task<T> Timed<T>(string name,Func<Task<T>> action)
        {
            var clock=System.Diagnostics.Stopwatch.StartNew();
            try{return await action();}finally{timings.Add(name,clock.ElapsedMilliseconds);}
        }
        const decimal precise=1234567890.123456789012345678m;
        Holon New(int rank,int other,string? text,string alternate)=>new(){Id=Guid.NewGuid(),
            Name="typed scalar owned",CreatedByAvatarId=actor,IsPublic=false,IsActive=true,IsNewHolon=true,
            MetaData=new(){["rank"]=rank,["other"]=other,["text"]=text!,["alternate"]=alternate,["money"]=precise}};
        var first=New(2,9,"alpha","unused");first.MetaData["optional"]=null!;
        var second=New(5,1,null,"beta");second.MetaData["optional"]=0;
        var third=New(3,4,"gamma","unused");
        var unchosenInvalid=New(6,7,"chosen","unused");unchosenInvalid.MetaData["alternate"]=123;
        var invalidCondition=New(8,10,"invalid","unused");invalidCondition.MetaData["rank"]="wrong domain";
        var foreign=New(20,30,"foreign","hidden");foreign.CreatedByAvatarId=Guid.NewGuid();
        var own=new[]{first,second,third,unchosenInvalid,invalidCondition};owned.AddRange(own.Select(row=>row.Id));
        Assert.IsFalse(session.AddRange(own).IsError);
        var saved=await Timed("typed-seed",()=>session.SaveChangesAsync(new CosmicWriteOptions(Guid.NewGuid())));
        Assert.IsFalse(saved.IsError,saved.Message+saved.Exception);Assert.IsTrue(saved.IsSaved);
        // Foreign fixtures are written only by their actual owner.
        owned.Add(foreign.Id);
        using(var foreignWriter=CosmicSession.Create(manager,adapter,CosmicQueryReadAccess.OwnerOrPublic(foreign.CreatedByAvatarId).Result).Result)
        {
            Assert.IsFalse(foreignWriter.Add(foreign).IsError);
            var result=await Timed("typed-foreign-seed",()=>foreignWriter.SaveChangesAsync(new CosmicWriteOptions(Guid.NewGuid())));
            Assert.IsFalse(result.IsError,result.Message+result.Exception);Assert.IsTrue(result.IsSaved);
        }
        var scope=CosmicQuery<Holon>.Create(CosmicQueryScope.Named(adapter.QueryProviderType).Result).WithReadAccess(access).Result;
        var ids=new[]{first.Id,second.Id,third.Id,unchosenInvalid.Id,foreign.Id};
        var root=CosmicLinq.Create(manager,adapter,scope.Where(row=>ids.Contains(row.Id)).Result).Result;
        var query=root.Select(row=>new{
            Number=row.IsActive && CosmicQueryMetadata.Value<int>(row,"rank")<CosmicQueryMetadata.Value<int>(row,"other")
                ? CosmicQueryMetadata.Value<int>(row,"rank") : CosmicQueryMetadata.Value<int>(row,"other"),
            Optional=CosmicQueryMetadata.Value<int?>(row,"optional")
                ?? (row.IsPublic ? (int?)CosmicQueryMetadata.Value<int>(row,"other") : (int?)CosmicQueryMetadata.Value<int>(row,"rank")),
            Text=row.IsActive ? (CosmicQueryMetadata.Value<string>(row,"text") ?? CosmicQueryMetadata.Value<string>(row,"alternate")) : "inactive",
            Exact=CosmicQueryMetadata.Value<int>(row,"rank")<CosmicQueryMetadata.Value<int>(row,"other")
                ? CosmicQueryMetadata.Value<decimal>(row,"money") : precise-1m,
            Legacy=row.IsActive ? "active" : "inactive",
            LegacyOptional=CosmicQueryMetadata.Value<int?>(row,"optional")??-1
        }).OrderBy(row=>row.Number);
        var results=await Timed("typed-multipath-nested",()=>query.ToCosmicListAsync());
        Assert.IsFalse(results.IsError,results.Message+results.Exception);Assert.IsTrue(results.IsLoaded);
        Assert.AreEqual(4,results.Result.Count,"A foreign private row must not enter expression evaluation.");
        CollectionAssert.AreEqual(new[]{1,2,3,6},results.Result.Select(row=>row.Number).ToArray());
        CollectionAssert.AreEqual(new int?[]{0,2,3,6},results.Result.Select(row=>row.Optional).ToArray());
        CollectionAssert.AreEqual(new[]{"beta","alpha","gamma","chosen"},results.Result.Select(row=>row.Text).ToArray());
        Assert.AreEqual(precise-1m,results.Result[0].Exact);Assert.AreEqual(precise,results.Result[1].Exact);
        Assert.AreEqual(precise,results.Result[3].Exact,"An invalid unchosen coalesce branch must never poison the chosen text.");
        Assert.IsTrue(results.Result.All(row=>row.Legacy=="active"));
        CollectionAssert.AreEqual(new[]{0,-1,-1,-1},results.Result.Select(row=>row.LegacyOptional).ToArray());
        var page=await Timed("typed-selected-page",()=>query.Skip(1).Take(2).ToCosmicListAsync());
        Assert.IsFalse(page.IsError,page.Message+page.Exception);
        CollectionAssert.AreEqual(new[]{2,3},page.Result.Select(row=>row.Number).ToArray());
        var invalidRoot=CosmicLinq.Create(manager,adapter,scope.Where(row=>row.Id==invalidCondition.Id).Result).Result;
        var invalid=await Timed("typed-invalid-condition",()=>invalidRoot.Select(row=>
            CosmicQueryMetadata.Value<int>(row,"rank")<CosmicQueryMetadata.Value<int>(row,"other")
                ? CosmicQueryMetadata.Value<string>(row,"text") : CosmicQueryMetadata.Value<string>(row,"alternate")).ToCosmicListAsync());
        Assert.IsTrue(invalid.IsError,"A malformed required condition path must not select a false branch.");Assert.IsNull(invalid.Result);
        var constant=DateTime.SpecifyKind(new DateTime(2026,11,29,0,0,0).AddTicks(1234567),DateTimeKind.Utc);
        var literals=await Timed("typed-path-free-literal",()=>root.Select(row=>constant).ToCosmicListAsync());
        Assert.IsFalse(literals.IsError,literals.Message+literals.Exception);
        Assert.AreEqual(4,literals.Result.Count);Assert.IsTrue(literals.Result.All(value=>value==constant));
        return new NativeFixtureJourneyProof(8,2,new Dictionary<string,bool>{{"multiPathConditions",true},{"nestedCaseAndCoalesce",true},{"typedPathBranches",true},{"exactDecimalAndUtc",true},{"unchosenInvalidBranchIgnored",true},{"requiredConditionInvalidRefused",true},{"callerVisibilityPreserved",true},{"legacySimpleScalarsPreserved",true}});
    }
}
