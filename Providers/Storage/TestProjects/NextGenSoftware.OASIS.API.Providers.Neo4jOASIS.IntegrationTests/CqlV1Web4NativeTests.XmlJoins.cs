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
    [DataTestMethod] [DataRow("MongoDBOASIS")] [DataRow("SQLLiteDBOASIS")] [DataRow("Neo4jOASIS")]
    public Task NativeXmlSecondaryJoinsUseAtomicSplitOwner(string providerName)
        =>RunGroupedDistinctNativeFixture(providerName,false,nativeJourney:VerifyXmlSecondaryJoins,
            nativeJourneySuffix:"-xml-join-native.json");
    private static async Task<NativeFixtureJourneyProof> VerifyXmlSecondaryJoins(IOASISStorageProvider provider,List<Guid> owned,Dictionary<string,long> timings)
    {
        var adapter=(ICosmicQueryStorageProvider)provider;var actor=Guid.NewGuid();
        var dna=new OASISDNA{OASIS=new NextGenSoftware.OASIS.API.DNA.OASIS{HyperDriveMode=HyperDriveModes.V2,
            StorageProviders=new StorageProviderSettings{LogSwitchingProviders=false}}};
        var registry=new ProviderManager(null,dna){IsAutoFailOverEnabled=false,IsAutoReplicationEnabled=false,IsAutoLoadBalanceEnabled=false};
        var manager=new HolonManager(provider,dna,registry);var access=CosmicQueryReadAccess.OwnerOrPublic(actor).Result;
        async Task<TValue> Timed<TValue>(string name,Func<Task<TValue>> action)
        {var watch=System.Diagnostics.Stopwatch.StartNew();try{return await action();}finally{timings.Add(name,watch.ElapsedMilliseconds);}}
        const string xml="<hibernate-mapping xmlns='urn:nhibernate-mapping-2.2'><class name='Profile'><join table='profile'><key column='Id'/><property name='Bio' type='String'/><property name='Age' type='Int32'/></join></class></hibernate-mapping>";
        var contracts=new Dictionary<string,Type>{{"Profile",typeof(SplitProfileHolon)}};
        var builder=new CosmicModelBuilder();var imported=builder.ImportNHibernateXml(xml,contracts);
        Assert.IsFalse(imported.IsError,imported.Message+imported.Exception);
        var model=builder.Build();Assert.IsFalse(model.IsError,model.Message+model.Exception);
        var split=model.Result.SplitParts(typeof(SplitProfileHolon)).Single();Assert.AreEqual("profile",split.Name);
        foreach(var invalid in new[]{xml.Replace("table='profile'","table='profile' optional='true'"),xml.Replace("column='Id'","column='other'"),xml.Replace("name='Age' type='Int32'","name='Age' type='String'"),xml.Replace("<key column='Id'/>",""),xml.Replace("</join>","<property name='Age' type='Int32'/></join>")})
        {var candidate=new CosmicModelBuilder();candidate.Entity<Holon>();Assert.IsTrue(candidate.ImportNHibernateXml(invalid,contracts).IsError);CollectionAssert.AreEqual(new[]{typeof(Holon)},candidate.Build().Result.EntityTypes.ToArray());}
        using var writer=CosmicSession.Create(manager,adapter,access,model.Result).Result;
        var row=new SplitProfileHolon{Id=Guid.NewGuid(),Name="XML secondary join",IsActive=true,IsPublic=false,Bio="first",Age=21};
        var partId=split.PartId(row.Id);owned.Add(row.Id);owned.Add(partId);
        Assert.IsFalse(writer.Add(row).IsError);
        var saved=await Timed("xml-join-create",()=>writer.SaveChangesAsync(new CosmicWriteOptions(Guid.NewGuid())));
        Assert.IsFalse(saved.IsError,saved.Message+saved.Exception);Assert.IsTrue(saved.IsSaved);
        using var reader=CosmicSession.Create(manager,adapter,access,model.Result).Result;
        var query=reader.Query<SplitProfileHolon>().Result.Where(value=>value.Id==row.Id).Result;
        var first=await Timed("xml-join-read",()=>reader.ReadAsync(query));
        Assert.IsFalse(first.IsError,first.Message+first.Exception);var loaded=first.Result.Single();Assert.AreEqual("first",loaded.Bio);Assert.AreEqual(21,loaded.Age);
        using var raw=CosmicSession.Create(manager,adapter,access).Result;
        var stored=await Timed("xml-join-native-part",()=>raw.Linq<Holon>().Result.Where(value=>value.Id==partId).ToCosmicSingleAsync());
        Assert.IsFalse(stored.IsError,stored.Message+stored.Exception);Assert.AreEqual(row.Id,stored.Result.ParentHolonId);Assert.AreEqual("first",stored.Result.MetaData["Bio"].ToString());
        loaded.Bio="second";loaded.Age=22;
        var updated=await Timed("xml-join-update",()=>reader.SaveChangesAsync(new CosmicWriteOptions(Guid.NewGuid())));
        Assert.IsFalse(updated.IsError,updated.Message+updated.Exception);Assert.IsTrue(updated.IsSaved);
        using var detached=CosmicSession.Create(manager,adapter,access,model.Result).Result;
        var winner=await Timed("xml-join-detached",()=>detached.ReadAsync(query,trackResults:false));
        Assert.IsFalse(winner.IsError,winner.Message+winner.Exception);Assert.AreEqual("second",winner.Result.Single().Bio);Assert.AreEqual(22,winner.Result.Single().Age);
        using var foreign=CosmicSession.Create(manager,adapter,CosmicQueryReadAccess.OwnerOrPublic(Guid.NewGuid()).Result,model.Result).Result;
        var hidden=await Timed("xml-join-foreign",()=>foreign.ReadAsync(foreign.Query<SplitProfileHolon>().Result.Where(value=>value.Id==row.Id).Result));
        Assert.IsFalse(hidden.IsError,hidden.Message+hidden.Exception);Assert.AreEqual(0,hidden.Result.Count);
        Assert.IsFalse(reader.Remove(loaded,softDelete:false).IsError);
        var deleted=await Timed("xml-join-delete",()=>reader.SaveChangesAsync(new CosmicWriteOptions(Guid.NewGuid())));
        Assert.IsFalse(deleted.IsError,deleted.Message+deleted.Exception);Assert.IsTrue(deleted.IsDeleted||deleted.IsSaved);
        var gone=await Timed("xml-join-part-absent",()=>raw.Linq<Holon>(CosmicQueryTrackingMode.NoTracking).Result.Where(value=>value.Id==partId).ToCosmicListAsync());
        Assert.IsFalse(gone.IsError,gone.Message+gone.Exception);Assert.AreEqual(0,gone.Result.Count);
        return new NativeFixtureJourneyProof(7,3,new Dictionary<string,bool>{["xmlJoinNativeSplitModel"]=true,["requiredIdentityFragment"]=true,["atomicMappingAdmission"]=true,["nativeFragmentRoundtrip"]=true,["trackedSplitUpdate"]=true,["foreignCallerIsolation"]=true,["atomicRootAndPartDelete"]=true});
    }
}
