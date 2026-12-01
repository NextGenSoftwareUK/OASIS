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
    public sealed class InverseCollectionParent:Holon
    {
        [Newtonsoft.Json.JsonIgnore]
        [System.Text.Json.Serialization.JsonIgnore]
        public List<InverseCollectionChild> Members {get;set;}=new();
    }
    public sealed class InverseCollectionChild:Holon
    {
        public string Label {get;set;}="";
        [Newtonsoft.Json.JsonIgnore]
        [System.Text.Json.Serialization.JsonIgnore]
        public InverseCollectionParent? Owner {get;set;}
    }
    private const string InverseCollectionXml="<hibernate-mapping xmlns='urn:nhibernate-mapping-2.2'>"
        +"<class name='Parent' discriminator-value='parent'><discriminator column='inverse.kind' type='String'/>"
        +"<bag name='Members' inverse='true' cascade='none'><key><column name='inverse.ownerId'/></key><one-to-many class='Child'/></bag></class>"
        +"<class name='Child' discriminator-value='child'><discriminator column='inverse.kind' type='String'/>"
        +"<property name='Label' type='String' column='inverse.label'/>"
        +"<many-to-one name='Owner' class='Parent' column='inverse.ownerId' cascade='none'/></class></hibernate-mapping>";
    private static Dictionary<string,Type> InverseCollectionContracts()=>new(){{"Parent",typeof(InverseCollectionParent)},{"Child",typeof(InverseCollectionChild)}};
    [TestMethod]
    public void TypedInverseXmlBagsResolveDeclaredChildReferencesAndImportAtomically()
    {
        var builder=new CosmicModelBuilder();var imported=builder.ImportNHibernateXml(InverseCollectionXml,InverseCollectionContracts());
        Assert.IsFalse(imported.IsError,imported.Message+imported.Exception);Assert.IsFalse(builder.Build().IsError);
        foreach(var invalid in new[]{InverseCollectionXml.Replace("inverse='true'","inverse='false'"),
            InverseCollectionXml.Replace("<key><column name='inverse.ownerId'/></key>","<key><column name='inverse.otherId'/></key>"),
            InverseCollectionXml.Replace("<key>","<key column='inverse.ownerId'>"),
            InverseCollectionXml.Replace("cascade='none'","cascade='all'"),
            InverseCollectionXml.Replace("<class name='Child' discriminator-value='child'><discriminator column='inverse.kind' type='String'/>","<class name='Child'>")})
        {
            var candidate=new CosmicModelBuilder();candidate.Entity<Holon>();
            Assert.IsTrue(candidate.ImportNHibernateXml(invalid,InverseCollectionContracts()).IsError);
            CollectionAssert.AreEqual(new[]{typeof(Holon)},candidate.Build().Result.EntityTypes.ToArray());
        }
        const string canonicalParent = "<hibernate-mapping xmlns='urn:nhibernate-mapping-2.2'>"
            + "<class name='Record'><many-to-one name='ParentHolon' class='Record' cascade='none'>"
            + "<column name='ParentHolonId'/></many-to-one></class></hibernate-mapping>";
        var canonicalContracts = new Dictionary<string, Type> { ["Record"] = typeof(Holon) };
        var canonicalBuilder = new CosmicModelBuilder();
        var canonicalResult = canonicalBuilder.ImportNHibernateXml(canonicalParent, canonicalContracts);
        Assert.IsFalse(canonicalResult.IsError, canonicalResult.Message + canonicalResult.Exception);
        Assert.IsFalse(canonicalBuilder.Build().IsError);
        var badCanonical = canonicalParent.Replace("name='ParentHolonId'", "name='OtherParentId'");
        Assert.IsTrue(new CosmicModelBuilder().ImportNHibernateXml(badCanonical, canonicalContracts).IsError);
        var fluent=new CosmicModelBuilder();
        fluent.Entity<InverseCollectionParent>().HasDiscriminator("inverse.kind").HasValue<InverseCollectionParent>("parent");
        fluent.Entity<InverseCollectionChild>().HasDiscriminator("inverse.kind").HasValue<InverseCollectionChild>("child");
        fluent.Entity<InverseCollectionChild>().Property(row=>row.Label).HasMetadataKey("inverse.label");
        fluent.Entity<InverseCollectionChild>().HasReference(row=>row.Owner,"inverse.ownerId");
        fluent.Entity<InverseCollectionParent>().HasInverseCollection(row=>row.Members,child=>child.Owner);
        var model=fluent.Build();Assert.IsFalse(model.IsError,model.Message+model.Exception);Assert.AreEqual(2,model.Result.EntityTypes.Count);
    }
    [DataTestMethod] [DataRow("MongoDBOASIS")] [DataRow("SQLLiteDBOASIS")] [DataRow("Neo4jOASIS")]
    public Task NativeXmlInverseCollectionsUseChildOwnedForeignKeys(string providerName)
        =>RunGroupedDistinctNativeFixture(providerName,false,nativeJourney:VerifyTypedInverseCollections,
            nativeJourneySuffix:"-xml-inverse-collection-native.json");
    private static async Task<NativeFixtureJourneyProof> VerifyTypedInverseCollections(IOASISStorageProvider provider,List<Guid> owned,Dictionary<string,long> timings)
    {
        var adapter=(ICosmicQueryStorageProvider)provider;var actor=Guid.NewGuid();var otherActor=Guid.NewGuid();
        var dna=new OASISDNA{OASIS=new NextGenSoftware.OASIS.API.DNA.OASIS{HyperDriveMode=HyperDriveModes.V2,
            StorageProviders=new StorageProviderSettings{LogSwitchingProviders=false}}};
        var registry=new ProviderManager(null,dna){IsAutoFailOverEnabled=false,IsAutoReplicationEnabled=false,IsAutoLoadBalanceEnabled=false};
        var manager=new HolonManager(provider,dna,registry);var access=CosmicQueryReadAccess.OwnerOrPublic(actor).Result;
        var builder=new CosmicModelBuilder();var imported=builder.ImportNHibernateXml(InverseCollectionXml,InverseCollectionContracts());
        Assert.IsFalse(imported.IsError,imported.Message+imported.Exception);var built=builder.Build();Assert.IsFalse(built.IsError,built.Message+built.Exception);
        var model=built.Result;
        async Task<T> Timed<T>(string name,Func<Task<T>> action)
        {var timer=System.Diagnostics.Stopwatch.StartNew();try{return await action();}finally{timings.Add(name,timer.ElapsedMilliseconds);}}
        var parentA=new InverseCollectionParent{Id=Guid.NewGuid(),Name="inverse-owner-A",IsActive=true,IsPublic=true};
        var parentB=new InverseCollectionParent{Id=Guid.NewGuid(),Name="inverse-owner-B",IsActive=true,IsPublic=false};
        var publicChild=new InverseCollectionChild{Id=Guid.NewGuid(),Name="inverse-child-one",Label="actual-public-child",IsActive=true,IsPublic=true};
        var privateChild=new InverseCollectionChild{Id=Guid.NewGuid(),Name="inverse-child-two",Label="actual-private-child",IsActive=true,IsPublic=false};
        var foreignChild=new InverseCollectionChild{Id=Guid.NewGuid(),Name="inverse-child-three",Label="foreign-private-child",IsActive=true,IsPublic=false};
        owned.AddRange(new[]{parentA.Id,parentB.Id,publicChild.Id,privateChild.Id,foreignChild.Id});
        using(var writer=CosmicSession.Create(manager,adapter,access,model).Result)
        {
            Assert.IsFalse(writer.Add(parentA).IsError);Assert.IsFalse(writer.Add(parentB).IsError);
            Assert.IsFalse(writer.Add(publicChild).IsError);Assert.IsFalse(writer.Add(privateChild).IsError);
            Assert.IsFalse(writer.SetReference(publicChild,row=>row.Owner,parentA).IsError);
            Assert.IsFalse(writer.SetReference(privateChild,row=>row.Owner,parentA).IsError);
            var saved=await Timed("inverse-seed",()=>writer.SaveChangesAsync(new CosmicWriteOptions(Guid.NewGuid())));
            Assert.IsFalse(saved.IsError,saved.Message+saved.Exception);Assert.IsTrue(saved.IsSaved);
        }
        if(adapter.QueryProviderType==ProviderType.SQLLiteDBOASIS)
        {
            // This is an actual native row read after the seed transaction acknowledged. The
            // receipt already compared all selected submitted persistent values before commit.
            var query=CosmicQuery<Holon>.Create(CosmicQueryScope.Named(adapter.QueryProviderType).Result)
                .WithReadAccess(access).Result.Where(row=>row.Id==publicChild.Id);
            Assert.IsFalse(query.IsError,query.Message+query.Exception);
            var planned=CosmicQueryPlanner.Plan(query.Result,adapter.QueryProviderType,
                new[]{new CosmicQueryTarget(adapter.QueryProviderType,adapter.QueryCapabilities)});
            Assert.IsFalse(planned.IsError,planned.Message+planned.Exception);
            var native=await adapter.ExecuteCosmicQueryAsync(planned.Result,maximumResults:2);
            Assert.IsFalse(native.IsError,native.Message+native.Exception);Assert.IsTrue(native.IsLoaded);
            Assert.AreEqual(1,native.Result.Count);
            Assert.IsInstanceOfType(native.Result.Single(),typeof(InverseCollectionChild));
            var stored=(InverseCollectionChild)native.Result.Single();
            Assert.AreEqual(publicChild.Id,stored.Id);Assert.AreEqual("actual-public-child",stored.Label);
            Assert.AreEqual(parentA.Id,Guid.Parse(stored.MetaData["inverse.ownerId"].ToString()!));
            Assert.IsNull(stored.Owner,"Ignored navigation must not be serialized with persistent subtype values.");
            Assert.AreEqual(CosmicConcurrency.GetProviderRevisionId(publicChild,adapter.QueryProviderType),
                CosmicConcurrency.GetProviderRevisionId(stored,adapter.QueryProviderType));
        }
        var otherAccess=CosmicQueryReadAccess.OwnerOrPublic(otherActor).Result;
        using(var otherWriter=CosmicSession.Create(manager,adapter,otherAccess,model).Result)
        {
            Assert.IsFalse(otherWriter.Add(foreignChild).IsError);Assert.IsFalse(otherWriter.SetReference(foreignChild,row=>row.Owner,parentA).IsError);
            var saved=await Timed("inverse-other-child-seed",()=>otherWriter.SaveChangesAsync(new CosmicWriteOptions(Guid.NewGuid())));
            Assert.IsFalse(saved.IsError,saved.Message+saved.Exception);Assert.IsTrue(saved.IsSaved);
        }
        var otherRevision=CosmicConcurrency.GetProviderRevisionId(foreignChild,adapter.QueryProviderType);
        using var reader=CosmicSession.Create(manager,adapter,access,model.WithoutQueryFilters()).Result;
        var readA=await Timed("inverse-owner-A",()=>reader.Linq<InverseCollectionParent>().Result.Where(row=>row.Id==parentA.Id).ToCosmicSingleAsync());
        var readB=await Timed("inverse-owner-B",()=>reader.Linq<InverseCollectionParent>().Result.Where(row=>row.Id==parentB.Id).ToCosmicSingleAsync());
        Assert.IsFalse(readA.IsError,readA.Message+readA.Exception);Assert.IsFalse(readB.IsError,readB.Message+readB.Exception);
        var a=readA.Result;var b=readB.Result;
        var initial=await Timed("inverse-authorized-owner-load",()=>reader.LoadCollectionAsync(a,row=>row.Members,2));
        Assert.IsFalse(initial.IsError,initial.Message+initial.Exception);Assert.IsTrue(initial.IsLoaded);
        CollectionAssert.AreEquivalent(new[]{publicChild.Id,privateChild.Id},initial.Result.Select(row=>row.Id).ToArray());
        Assert.IsTrue(initial.Result.All(row=>row.Label=="actual-public-child"||row.Label=="actual-private-child"));
        Assert.IsTrue(initial.Result.Zip(a.Members,(left,right)=>ReferenceEquals(left,right)).All(same=>same));
        var original=a.Members;
        var overflow=await Timed("inverse-overflow-refused",()=>reader.LoadCollectionAsync(a,row=>row.Members,1));
        Assert.IsTrue(overflow.IsError);Assert.AreEqual("COSMIC_SESSION_COLLECTION_LIMIT",overflow.ErrorCode);
        Assert.AreSame(original,a.Members);Assert.AreEqual(2,a.Members.Count);
        a.Members.Clear();
        var noCascade=await Timed("inverse-list-edit-does-not-save",()=>reader.SaveChangesAsync(new CosmicWriteOptions(Guid.NewGuid())));
        Assert.IsFalse(noCascade.IsError,noCascade.Message+noCascade.Exception);Assert.IsFalse(noCascade.IsSaved);
        var restored=await Timed("inverse-native-list-restored",()=>reader.LoadCollectionAsync(a,row=>row.Members,2));
        Assert.IsFalse(restored.IsError,restored.Message+restored.Exception);Assert.AreEqual(2,restored.Result.Count);
        using var foreign=CosmicSession.Create(manager,adapter,CosmicQueryReadAccess.OwnerOrPublic(Guid.NewGuid()).Result,model).Result;
        var visibleOwner=await Timed("inverse-foreign-owner",()=>foreign.Linq<InverseCollectionParent>().Result.Where(row=>row.Id==a.Id).ToCosmicSingleAsync());
        Assert.IsFalse(visibleOwner.IsError,visibleOwner.Message+visibleOwner.Exception);
        var foreignVisible=await Timed("inverse-foreign-visible-child",()=>foreign.LoadCollectionAsync(visibleOwner.Result,row=>row.Members,2));
        Assert.IsFalse(foreignVisible.IsError,foreignVisible.Message+foreignVisible.Exception);Assert.AreEqual(publicChild.Id,foreignVisible.Result.Single().Id);
        var childOne=restored.Result.Single(row=>row.Id==publicChild.Id);var childTwo=restored.Result.Single(row=>row.Id==privateChild.Id);
        childOne.IsPublic=false;
        var revokeChild=await Timed("inverse-child-grant-revoked",()=>reader.SaveChangesAsync(new CosmicWriteOptions(Guid.NewGuid())));
        Assert.IsFalse(revokeChild.IsError,revokeChild.Message+revokeChild.Exception);Assert.IsTrue(revokeChild.IsSaved);
        var noCachedGrant=await Timed("inverse-foreign-child-grant-rechecked",()=>foreign.LoadCollectionAsync(visibleOwner.Result,row=>row.Members,2));
        Assert.IsFalse(noCachedGrant.IsError,noCachedGrant.Message+noCachedGrant.Exception);Assert.AreEqual(0,noCachedGrant.Result.Count);
        Assert.IsFalse(reader.SetReference(childOne,row=>row.Owner,b).IsError);
        var rebound=await Timed("inverse-child-rebound",()=>reader.SaveChangesAsync(new CosmicWriteOptions(Guid.NewGuid())));
        Assert.IsFalse(rebound.IsError,rebound.Message+rebound.Exception);Assert.IsTrue(rebound.IsSaved);
        var oldMembership=await Timed("inverse-old-membership",()=>reader.LoadCollectionAsync(a,row=>row.Members,2));
        var newMembership=await Timed("inverse-new-membership",()=>reader.LoadCollectionAsync(b,row=>row.Members,2));
        Assert.IsFalse(oldMembership.IsError,oldMembership.Message+oldMembership.Exception);Assert.IsFalse(newMembership.IsError,newMembership.Message+newMembership.Exception);
        Assert.AreEqual(privateChild.Id,oldMembership.Result.Single().Id);Assert.AreEqual(publicChild.Id,newMembership.Result.Single().Id);
        Assert.AreSame(childOne,newMembership.Result.Single());
        var reference=await Timed("inverse-real-parent-reference",()=>reader.LoadReferenceAsync(childOne,row=>row.Owner));
        Assert.IsFalse(reference.IsError,reference.Message+reference.Exception);Assert.AreSame(b,reference.Result);
        Assert.IsFalse(reader.SetReference<InverseCollectionChild,InverseCollectionParent>(childTwo,row=>row.Owner,null!).IsError);
        var cleared=await Timed("inverse-child-cleared",()=>reader.SaveChangesAsync(new CosmicWriteOptions(Guid.NewGuid())));
        Assert.IsFalse(cleared.IsError,cleared.Message+cleared.Exception);Assert.IsTrue(cleared.IsSaved);
        var empty=await Timed("inverse-cleared-authorized-list",()=>reader.LoadCollectionAsync(a,row=>row.Members,2));
        Assert.IsFalse(empty.IsError,empty.Message+empty.Exception);Assert.IsTrue(empty.IsLoaded);Assert.AreEqual(0,empty.Result.Count);
        var reloaded=await Timed("inverse-owner-reload",()=>reader.ReloadAsync(b));
        Assert.IsFalse(reloaded.IsError,reloaded.Message+reloaded.Exception);Assert.AreEqual(0,b.Members.Count);
        var afterReload=await Timed("inverse-reload-native-members",()=>reader.LoadCollectionAsync(b,row=>row.Members,2));
        Assert.IsFalse(afterReload.IsError,afterReload.Message+afterReload.Exception);Assert.AreSame(childOne,afterReload.Result.Single());
        a.IsPublic=false;
        var revokeOwner=await Timed("inverse-owner-grant-revoked",()=>reader.SaveChangesAsync(new CosmicWriteOptions(Guid.NewGuid())));
        Assert.IsFalse(revokeOwner.IsError,revokeOwner.Message+revokeOwner.Exception);Assert.IsTrue(revokeOwner.IsSaved);
        var retained=visibleOwner.Result.Members;
        var noOwnerGrant=await Timed("inverse-foreign-owner-grant-rechecked",()=>foreign.LoadCollectionAsync(visibleOwner.Result,row=>row.Members,2));
        Assert.IsTrue(noOwnerGrant.IsError);Assert.AreEqual("COSMIC_SESSION_REFERENCE_UNAVAILABLE",noOwnerGrant.ErrorCode);Assert.AreSame(retained,visibleOwner.Result.Members);
        using(var raw=CosmicSession.Create(manager,adapter,access).Result)
        {
            var stored=await Timed("inverse-native-owner-not-embedded",()=>raw.Linq<Holon>().Result.Where(row=>row.Id==b.Id).ToCosmicSingleAsync());
            Assert.IsFalse(stored.IsError,stored.Message+stored.Exception);Assert.IsFalse(stored.Result.MetaData.ContainsKey("Members"));
            Assert.IsFalse(Newtonsoft.Json.JsonConvert.SerializeObject(stored.Result).Contains("actual-public-child"));
        }
        using(var otherReader=CosmicSession.Create(manager,adapter,otherAccess,model).Result)
        {
            var preserved=await Timed("inverse-foreign-child-preserved",()=>otherReader.Linq<InverseCollectionChild>().Result.Where(row=>row.Id==foreignChild.Id).ToCosmicSingleAsync());
            Assert.IsFalse(preserved.IsError,preserved.Message+preserved.Exception);Assert.AreEqual("foreign-private-child",preserved.Result.Label);
            Assert.AreEqual(otherRevision,CosmicConcurrency.GetProviderRevisionId(preserved.Result,adapter.QueryProviderType));
        }
        return new NativeFixtureJourneyProof(15,6,new Dictionary<string,bool>{
            ["nativeGuidForeignKeyCollection"]=true,["mandatoryChildDiscriminator"]=true,
            ["ownerAndChildGrantsSeparate"]=true,["completeAuthorizedSubset"]=true,
            ["overflowNeverPublishesPartialList"]=true,["childForeignKeyOwnsMembership"]=true,
            ["inverseEditsNeverCascade"]=true,["rebindMovesMembership"]=true,["clearRemovesMember"]=true,
            ["cachedChildGrantReauthorized"]=true,["cachedOwnerGrantReauthorized"]=true,
            ["sessionIdentityPreserved"]=true,["reloadClearsIgnoredCollection"]=true,
            ["foreignPrivateChildPreserved"]=true,["modelCopyPreservesInverseDescriptor"]=true});
    }
}
