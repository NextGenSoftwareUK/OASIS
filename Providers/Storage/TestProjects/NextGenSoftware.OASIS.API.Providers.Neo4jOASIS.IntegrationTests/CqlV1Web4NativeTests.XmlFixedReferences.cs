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
    public sealed class FixedReferenceTarget:Holon {public string Badge {get;set;}="";}
    public class FixedReferenceOwner:Holon
    {
        [Newtonsoft.Json.JsonIgnore]
        [System.Text.Json.Serialization.JsonIgnore]
        public FixedReferenceTarget? Target {get;set;}
    }
    public sealed class FixedReferenceDerivedOwner:FixedReferenceOwner { }
    private const string FixedReferenceXml="<hibernate-mapping xmlns='urn:nhibernate-mapping-2.2'>"
        +"<class name='Target' discriminator-value='target'><discriminator column='association.kind' type='String'/>"
        +"<property name='Badge' type='String' column='association.badge'/></class>"
        +"<class name='Owner' discriminator-value='owner'><discriminator column='association.kind' type='String'/>"
        +"<many-to-one name='Target' class='Target' column='association.targetId' cascade='none'/></class></hibernate-mapping>";
    private static Dictionary<string,Type> FixedReferenceContracts()=>new(){{"Target",typeof(FixedReferenceTarget)},{"Owner",typeof(FixedReferenceOwner)}};
    [TestMethod]
    public void TypedXmlReferenceAdmissionIsAtomicAndRequiresRealDiscriminatorTargets()
    {
        var builder=new CosmicModelBuilder();var imported=builder.ImportNHibernateXml(FixedReferenceXml,FixedReferenceContracts());
        Assert.IsFalse(imported.IsError,imported.Message+imported.Exception);
        var frozen=builder.Build();Assert.IsFalse(frozen.IsError,frozen.Message+frozen.Exception);
        foreach(var invalid in new[]{FixedReferenceXml.Replace("cascade='none'","cascade='all'"),
            FixedReferenceXml.Replace("column='association.targetId'","column='Name'"),
            FixedReferenceXml.Replace("<discriminator column='association.kind' type='String'/>",""),
            FixedReferenceXml.Replace("class='Target' column","class='Unknown' column")})
        {
            var candidate=new CosmicModelBuilder();candidate.Entity<Holon>();
            var refused=candidate.ImportNHibernateXml(invalid,FixedReferenceContracts());
            Assert.IsTrue(refused.IsError);CollectionAssert.AreEqual(new[]{typeof(Holon)},candidate.Build().Result.EntityTypes.ToArray());
        }
        Assert.AreEqual(2,frozen.Result.EntityTypes.Count);
        Assert.IsTrue(frozen.Result.TryGetDiscriminator(typeof(FixedReferenceTarget),out var key,out var value));
        Assert.AreEqual("association.kind",key);Assert.AreEqual("target",value);
        var overlap=new CosmicModelBuilder();var target=overlap.Entity<FixedReferenceTarget>();
        target.Property(row=>row.Badge).HasMetadataKey("association.badge");
        target.HasDiscriminator("association.kind").HasValue<FixedReferenceTarget>("target");
        overlap.Entity<FixedReferenceOwner>().HasReference(row=>row.Target,"association.targetId");
        overlap.Entity<FixedReferenceDerivedOwner>().HasReference(row=>row.Target,"association.otherId");
        Assert.IsTrue(overlap.Build().IsError,"Inherited navigation slots may not resolve through multiple assignable-owner descriptors.");
    }
    [DataTestMethod] [DataRow("MongoDBOASIS")] [DataRow("SQLLiteDBOASIS")] [DataRow("Neo4jOASIS")]
    public Task NativeXmlTypedReferencesUseRealTargetsAndAuthorizedNativeReads(string providerName)
        =>RunGroupedDistinctNativeFixture(providerName,false,nativeJourney:VerifyFixedTypedReferenceJourney,
            nativeJourneySuffix:"-xml-fixed-reference-native.json");
    private static async Task<NativeFixtureJourneyProof> VerifyFixedTypedReferenceJourney(IOASISStorageProvider provider,List<Guid> owned,Dictionary<string,long> timings)
    {
        var adapter=(ICosmicQueryStorageProvider)provider;var actor=Guid.NewGuid();
        var dna=new OASISDNA{OASIS=new NextGenSoftware.OASIS.API.DNA.OASIS{HyperDriveMode=HyperDriveModes.V2,
            StorageProviders=new StorageProviderSettings{LogSwitchingProviders=false}}};
        var registry=new ProviderManager(null,dna){IsAutoFailOverEnabled=false,IsAutoReplicationEnabled=false,IsAutoLoadBalanceEnabled=false};
        var manager=new HolonManager(provider,dna,registry);var access=CosmicQueryReadAccess.OwnerOrPublic(actor).Result;
        var builder=new CosmicModelBuilder();var imported=builder.ImportNHibernateXml(FixedReferenceXml,FixedReferenceContracts());
        Assert.IsFalse(imported.IsError,imported.Message+imported.Exception);var built=builder.Build();Assert.IsFalse(built.IsError,built.Message+built.Exception);
        var model=built.Result;
        async Task<T> Timed<T>(string name,Func<Task<T>> action)
        {var timer=System.Diagnostics.Stopwatch.StartNew();try{return await action();}finally{timings.Add(name,timer.ElapsedMilliseconds);}}
        var first=new FixedReferenceTarget{Id=Guid.NewGuid(),Name="target-one-secret",Badge="actual-one",IsActive=true,IsPublic=false};
        var second=new FixedReferenceTarget{Id=Guid.NewGuid(),Name="target-two-secret",Badge="actual-two",IsActive=true,IsPublic=false};
        var owner=new FixedReferenceOwner{Id=Guid.NewGuid(),Name="public-reference-owner",IsActive=true,IsPublic=true};
        owned.Add(first.Id);owned.Add(second.Id);owned.Add(owner.Id);
        using(var writer=CosmicSession.Create(manager,adapter,access,model).Result)
        {
            Assert.IsFalse(writer.Add(first).IsError);Assert.IsFalse(writer.Add(second).IsError);Assert.IsFalse(writer.Add(owner).IsError);
            Assert.IsFalse(writer.SetReference(owner,row=>row.Target,first).IsError);
            Assert.AreSame(first,owner.Target);
            var saved=await Timed("typed-reference-seed",()=>writer.SaveChangesAsync(new CosmicWriteOptions(Guid.NewGuid())));
            Assert.IsFalse(saved.IsError,saved.Message+saved.Exception);Assert.IsTrue(saved.IsSaved);
        }
        var firstRevision=CosmicConcurrency.GetProviderRevisionId(first,adapter.QueryProviderType);
        var secondRevision=CosmicConcurrency.GetProviderRevisionId(second,adapter.QueryProviderType);
        using var reader=CosmicSession.Create(manager,adapter,access,model.WithoutQueryFilters()).Result;
        var ownerRead=await Timed("typed-reference-owner",()=>reader.Linq<FixedReferenceOwner>().Result.Where(row=>row.Id==owner.Id).ToCosmicSingleAsync());
        Assert.IsFalse(ownerRead.IsError,ownerRead.Message+ownerRead.Exception);var loaded=ownerRead.Result;
        Assert.IsNull(loaded.Target,"An unloaded navigation must not be a fabricated target stub.");
        using(var raw=CosmicSession.Create(manager,adapter,access).Result)
        {
            var rawOwner=await Timed("typed-reference-raw-owner",()=>raw.Linq<Holon>().Result.Where(row=>row.Id==owner.Id).ToCosmicSingleAsync());
            Assert.IsFalse(rawOwner.IsError,rawOwner.Message+rawOwner.Exception);
            Assert.IsTrue(rawOwner.Result.MetaData.ContainsKey("association.targetId"));
            Assert.IsFalse(rawOwner.Result.MetaData.ContainsKey("Target"));
            Assert.IsFalse(Newtonsoft.Json.JsonConvert.SerializeObject(rawOwner.Result).Contains("target-one-secret"));
        }
        var reference=await Timed("typed-reference-load",()=>reader.LoadReferenceAsync(loaded,row=>row.Target));
        Assert.IsFalse(reference.IsError,reference.Message+reference.Exception);Assert.IsTrue(reference.IsLoaded);
        Assert.AreEqual(first.Id,reference.Result.Id);Assert.AreEqual("actual-one",reference.Result.Badge);Assert.AreSame(reference.Result,loaded.Target);
        var again=await Timed("typed-reference-repeat",()=>reader.LoadReferenceAsync(loaded,row=>row.Target));
        Assert.IsFalse(again.IsError,again.Message+again.Exception);Assert.AreSame(reference.Result,again.Result);
        using(var foreign=CosmicSession.Create(manager,adapter,CosmicQueryReadAccess.OwnerOrPublic(Guid.NewGuid()).Result,model).Result)
        {
            var publicOwner=await Timed("typed-reference-foreign-owner",()=>foreign.Linq<FixedReferenceOwner>().Result.Where(row=>row.Id==owner.Id).ToCosmicSingleAsync());
            Assert.IsFalse(publicOwner.IsError,publicOwner.Message+publicOwner.Exception);
            var hidden=await Timed("typed-reference-foreign-target",()=>foreign.LoadReferenceAsync(publicOwner.Result,row=>row.Target));
            Assert.IsFalse(hidden.IsError,hidden.Message+hidden.Exception);Assert.IsFalse(hidden.IsLoaded);Assert.IsNull(hidden.Result);Assert.IsNull(publicOwner.Result.Target);
            Assert.IsTrue(publicOwner.Result.MetaData.ContainsKey("association.targetId"),"Denied target reads must not clear the FK.");
            Assert.IsFalse(foreign.SetReference(publicOwner.Result,row=>row.Target,second).IsError);
            var denied=await Timed("typed-reference-foreign-write-refused",()=>foreign.SaveChangesAsync(new CosmicWriteOptions(Guid.NewGuid())));
            Assert.IsTrue(denied.IsError);Assert.IsFalse(denied.IsSaved);
        }
        loaded.Target=null;
        var direct=await Timed("typed-reference-direct-clear-refused",()=>reader.SaveChangesAsync(new CosmicWriteOptions(Guid.NewGuid())));
        Assert.IsTrue(direct.IsError);Assert.AreEqual("COSMIC_FIXED_REFERENCE_SET_REQUIRED",direct.ErrorCode);Assert.IsFalse(direct.IsSaved);
        Assert.IsFalse(reader.SetReference(loaded,row=>row.Target,reference.Result).IsError);
        using(var updater=CosmicSession.Create(manager,adapter,access,model).Result)
        {
            var reboundOwner=await Timed("typed-reference-rebind-owner",()=>updater.Linq<FixedReferenceOwner>().Result.Where(row=>row.Id==owner.Id).ToCosmicSingleAsync());
            Assert.IsFalse(reboundOwner.IsError,reboundOwner.Message+reboundOwner.Exception);
            Assert.IsFalse(updater.SetReference(reboundOwner.Result,row=>row.Target,second).IsError);
            var rebound=await Timed("typed-reference-rebind",()=>updater.SaveChangesAsync(new CosmicWriteOptions(Guid.NewGuid())));
            Assert.IsFalse(rebound.IsError,rebound.Message+rebound.Exception);Assert.IsTrue(rebound.IsSaved);
        }
        Assert.AreEqual(first.Id,loaded.Target!.Id);
        var reloaded=await Timed("typed-reference-reload-owner",()=>reader.ReloadAsync(loaded));
        Assert.IsFalse(reloaded.IsError,reloaded.Message+reloaded.Exception);Assert.IsNull(loaded.Target,"Reloaded FK values may not retain the old ignored navigation.");
        var reboundTarget=await Timed("typed-reference-reload-target",()=>reader.LoadReferenceAsync(loaded,row=>row.Target));
        Assert.IsFalse(reboundTarget.IsError,reboundTarget.Message+reboundTarget.Exception);
        Assert.AreEqual(second.Id,reboundTarget.Result.Id);Assert.AreEqual("actual-two",reboundTarget.Result.Badge);
        Assert.IsFalse(reader.SetReference<FixedReferenceOwner,FixedReferenceTarget>(loaded,row=>row.Target,null!).IsError);
        var cleared=await Timed("typed-reference-clear",()=>reader.SaveChangesAsync(new CosmicWriteOptions(Guid.NewGuid())));
        Assert.IsFalse(cleared.IsError,cleared.Message+cleared.Exception);Assert.IsTrue(cleared.IsSaved);
        using(var fresh=CosmicSession.Create(manager,adapter,access,model).Result)
        {
            var clearOwner=await Timed("typed-reference-clear-owner",()=>fresh.Linq<FixedReferenceOwner>().Result.Where(row=>row.Id==owner.Id).ToCosmicSingleAsync());
            Assert.IsFalse(clearOwner.IsError,clearOwner.Message+clearOwner.Exception);
            Assert.IsFalse(clearOwner.Result.MetaData.ContainsKey("association.targetId"));
            var absent=await Timed("typed-reference-clear-load",()=>fresh.LoadReferenceAsync(clearOwner.Result,row=>row.Target));
            Assert.IsFalse(absent.IsError,absent.Message+absent.Exception);Assert.IsFalse(absent.IsLoaded);Assert.IsNull(absent.Result);
            var ids=new[]{first.Id,second.Id};
            var targets=await Timed("typed-reference-targets-unchanged",()=>fresh.Linq<FixedReferenceTarget>().Result.Where(row=>ids.Contains(row.Id)).OrderBy(row=>row.Name).ToCosmicListAsync());
            Assert.IsFalse(targets.IsError,targets.Message+targets.Exception);Assert.AreEqual(2,targets.Result.Count);
            Assert.AreEqual(firstRevision,CosmicConcurrency.GetProviderRevisionId(targets.Result.Single(row=>row.Id==first.Id),adapter.QueryProviderType));
            Assert.AreEqual(secondRevision,CosmicConcurrency.GetProviderRevisionId(targets.Result.Single(row=>row.Id==second.Id),adapter.QueryProviderType));
        }
        System.Collections.IDictionary Baselines(CosmicSession session)
            =>(System.Collections.IDictionary)typeof(CosmicSession).GetField("loadedFixedReferences",System.Reflection.BindingFlags.Instance|System.Reflection.BindingFlags.NonPublic)!.GetValue(session)!;
        Assert.IsFalse(reader.Detach(loaded).IsError);Assert.IsFalse(Baselines(reader).Contains(loaded));
        Assert.IsFalse(reader.Attach(loaded).IsError);Assert.IsFalse(reader.SetReference(loaded,row=>row.Target,first).IsError);
        Assert.IsTrue(Baselines(reader).Contains(loaded));Assert.IsFalse(reader.Clear().IsError);Assert.AreEqual(0,Baselines(reader).Count);
        var memoryOwner=CosmicSession.Create(manager,adapter,access,model).Result;
        Assert.IsFalse(memoryOwner.Attach(loaded).IsError);Assert.IsFalse(memoryOwner.SetReference(loaded,row=>row.Target,first).IsError);
        Assert.IsTrue(Baselines(memoryOwner).Contains(loaded));memoryOwner.Dispose();Assert.AreEqual(0,Baselines(memoryOwner).Count);
        return new NativeFixtureJourneyProof(14,3,new Dictionary<string,bool>{
            ["typedNavigationWithoutEmbedding"]=true,["nativeDiscriminatorTargetIdentity"]=true,
            ["freshAuthorizedReferenceLoad"]=true,["sameSessionIdentityResolution"]=true,
            ["foreignTargetRemainsHidden"]=true,["publicOwnerDoesNotGrantWrite"]=true,
            ["explicitRebindCapturesForeignKey"]=true,["clearRemovesOldForeignKey"]=true,
            ["targetRowsNeverCascade"]=true,["directClearRefusedBeforeWrite"]=true,
            ["explicitXmlAllowlistMapping"]=true,["modelCopyRetainsAssociation"]=true,["reloadInvalidatesIgnoredNavigation"]=true,["navigationBaselinesFollowSessionLifetime"]=true});
    }

    [DataTestMethod]
    [DataRow("MongoDBOASIS")]
    [DataRow("SQLLiteDBOASIS")]
    [DataRow("Neo4jOASIS")]
    public Task NativeXmlRequiredReferencePersistsAndRejectsClear(string providerName)
        => RunGroupedDistinctNativeFixture(providerName, false,
            nativeJourney: VerifyRequiredXmlReference,
            nativeJourneySuffix: "-xml-required-reference-native.json");

    private static string NestedRequiredReferenceXml() => FixedReferenceXml.Replace(
        "column='association.targetId' cascade='none'/>",
        "cascade='none'><column name='association.targetId' not-null='true'/></many-to-one>");

    [TestMethod]
    public void NestedXmlReferenceRejectsAmbiguousColumnsAndConstraints()
    {
        var xml = NestedRequiredReferenceXml();
        var valid = new CosmicModelBuilder();
        var imported = valid.ImportNHibernateXml(xml, FixedReferenceContracts());
        Assert.IsFalse(imported.IsError, imported.Message + imported.Exception);
        foreach (var invalid in new[]
        {
            xml.Replace("cascade='none'", "cascade='none' column='duplicate'"),
            xml.Replace("cascade='none'", "cascade='none' not-null='false'"),
            xml.Replace("not-null='true'/>", "not-null='true' unique='true'/>"),
            xml.Replace("</many-to-one>", "<column name='second'/></many-to-one>")
        })
        {
            var builder = new CosmicModelBuilder();
            builder.Entity<Holon>();
            Assert.IsTrue(builder.ImportNHibernateXml(invalid, FixedReferenceContracts()).IsError);
            CollectionAssert.AreEqual(new[] { typeof(Holon) }, builder.Build().Result.EntityTypes.ToArray());
        }
    }

    [DataTestMethod]
    [DataRow("MongoDBOASIS")]
    [DataRow("SQLLiteDBOASIS")]
    [DataRow("Neo4jOASIS")]
    public Task NativeXmlNestedRequiredColumnUsesExistingReferenceOwner(string providerName)
        => RunGroupedDistinctNativeFixture(providerName, false,
            nativeJourney: (provider, owned, timings) => VerifyRequiredXmlReference(provider, owned, timings,
                NestedRequiredReferenceXml()),
            nativeJourneySuffix: "-xml-nested-reference-native.json");

    private static Task<NativeFixtureJourneyProof> VerifyRequiredXmlReference(
        IOASISStorageProvider provider, List<Guid> owned, Dictionary<string, long> timings)
        => VerifyRequiredXmlReference(provider, owned, timings,
            FixedReferenceXml.Replace("cascade='none'", "cascade='none' not-null='true'"));

    private static async Task<NativeFixtureJourneyProof> VerifyRequiredXmlReference(
        IOASISStorageProvider provider, List<Guid> owned, Dictionary<string, long> timings, string xml)
    {
        var adapter = (ICosmicQueryStorageProvider)provider;
        var access = CosmicQueryReadAccess.OwnerOrPublic(Guid.NewGuid()).Result;
        var dna = new OASISDNA
        {
            OASIS = new NextGenSoftware.OASIS.API.DNA.OASIS
            {
                HyperDriveMode = HyperDriveModes.V2,
                StorageProviders = new StorageProviderSettings { LogSwitchingProviders = false }
            }
        };
        var registry = new ProviderManager(null, dna)
        {
            IsAutoFailOverEnabled = false,
            IsAutoReplicationEnabled = false,
            IsAutoLoadBalanceEnabled = false
        };
        var manager = new HolonManager(provider, dna, registry);
        var builder = new CosmicModelBuilder();
        var imported = builder.ImportNHibernateXml(xml, FixedReferenceContracts());
        Assert.IsFalse(imported.IsError, imported.Message + imported.Exception);
        var built = builder.Build();
        Assert.IsFalse(built.IsError, built.Message + built.Exception);
        var target = new FixedReferenceTarget { Id = Guid.NewGuid(), Name = "required-xml-target", IsActive = true };
        var owner = new FixedReferenceOwner { Id = Guid.NewGuid(), Name = "required-xml-owner", IsActive = true };
        owned.Add(target.Id);
        owned.Add(owner.Id);
        using (var writer = CosmicSession.Create(manager, adapter, access, built.Result).Result)
        {
            Assert.IsFalse(writer.Add(target).IsError);
            Assert.IsFalse(writer.Add(owner).IsError);
            var refused = await writer.SaveChangesAsync(new CosmicWriteOptions(Guid.NewGuid()));
            Assert.IsTrue(refused.IsError, "An added owner must supply the required foreign key.");
            Assert.IsFalse(refused.IsSaved);
            Assert.IsFalse(writer.SetReference(owner, row => row.Target, target).IsError);
            var timer = System.Diagnostics.Stopwatch.StartNew();
            var saved = await writer.SaveChangesAsync(new CosmicWriteOptions(Guid.NewGuid()));
            timings.Add("required-xml-save", timer.ElapsedMilliseconds);
            Assert.IsFalse(saved.IsError, saved.Message + saved.Exception);
            Assert.IsTrue(saved.IsSaved);
        }

        using var reader = CosmicSession.Create(manager, adapter, access, built.Result).Result;
        var loaded = await reader.Linq<FixedReferenceOwner>().Result.Where(row => row.Id == owner.Id).ToCosmicSingleAsync();
        Assert.IsFalse(loaded.IsError, loaded.Message + loaded.Exception);
        var linked = await reader.LoadReferenceAsync(loaded.Result, row => row.Target);
        Assert.IsFalse(linked.IsError, linked.Message + linked.Exception);
        Assert.AreEqual(target.Id, linked.Result.Id);
        var clear = reader.SetReference<FixedReferenceOwner, FixedReferenceTarget>(loaded.Result, row => row.Target, null!);
        Assert.IsTrue(clear.IsError);
        Assert.AreEqual(target.Id, loaded.Result.Target!.Id);

        return new NativeFixtureJourneyProof(3, 1, new Dictionary<string, bool>
        {
            ["missingRequiredForeignKeyRefused"] = true,
            ["configuredNativeReferenceRoundTrip"] = true,
            ["requiredClearRefused"] = true
        });
    }
}
