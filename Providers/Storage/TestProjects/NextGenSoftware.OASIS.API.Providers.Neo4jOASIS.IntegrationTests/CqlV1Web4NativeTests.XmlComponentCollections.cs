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
    public sealed class XmlBagDetails { public string Region {get;set;}=""; public int Priority {get;set;} }
    public sealed class XmlBagLine { public string Label {get;set;}=""; public int Quantity {get;set;} public XmlBagDetails Details {get;set;}=new(); }
    public sealed class XmlComponentBagHolon:Holon { public List<XmlBagLine> Lines {get;set;}=new(); }
    public sealed class XmlComponentBagPoco { public Guid Id {get;set;} public List<XmlBagLine> Lines {get;set;}=new(); }
    [DataTestMethod] [DataRow("MongoDBOASIS")] [DataRow("SQLLiteDBOASIS")] [DataRow("Neo4jOASIS")]
    public Task NativeXmlCompositeElementBagsUseSharedOwnedCodec(string providerName)
        =>RunGroupedDistinctNativeFixture(providerName,false,nativeJourney:VerifyXmlComponentBags,
            nativeJourneySuffix:"-xml-component-bag-native.json");
    private static async Task<NativeFixtureJourneyProof> VerifyXmlComponentBags(IOASISStorageProvider provider,List<Guid> owned,Dictionary<string,long> timings)
    {
        var adapter=(ICosmicQueryStorageProvider)provider;var actor=Guid.NewGuid();
        var dna=new OASISDNA{OASIS=new NextGenSoftware.OASIS.API.DNA.OASIS{HyperDriveMode=HyperDriveModes.V2,
            StorageProviders=new StorageProviderSettings{LogSwitchingProviders=false}}};
        var registry=new ProviderManager(null,dna){IsAutoFailOverEnabled=false,IsAutoReplicationEnabled=false,IsAutoLoadBalanceEnabled=false};
        var manager=new HolonManager(provider,dna,registry);var access=CosmicQueryReadAccess.OwnerOrPublic(actor).Result;
        async Task<TValue> Timed<TValue>(string name,Func<Task<TValue>> action)
        {var watch=System.Diagnostics.Stopwatch.StartNew();try{return await action();}finally{timings.Add(name,watch.ElapsedMilliseconds);}}
        const string xml="""
            <hibernate-mapping xmlns='urn:nhibernate-mapping-2.2'><class name='ComponentBagHolon'>
              <bag name='Lines'><composite-element class='XmlBagLine'>
                <property name='Label' type='String'/><property name='Quantity' type='Int32'/>
                <nested-composite-element name='Details' class='XmlBagDetails'><property name='Region' type='String'/><property name='Priority' type='Int32'/></nested-composite-element>
              </composite-element></bag>
            </class></hibernate-mapping>
            """;
        var contracts=new Dictionary<string,Type>{{"ComponentBagHolon",typeof(XmlComponentBagHolon)}};
        var builder=new CosmicModelBuilder();var imported=builder.ImportNHibernateXml(xml,contracts);
        Assert.IsFalse(imported.IsError,imported.Message+imported.Exception);
        Assert.IsTrue(builder.ImportNHibernateXml(xml.Replace("class='XmlBagLine'","class='UnknownType'"),contracts).IsError);
        Assert.IsTrue(builder.ImportNHibernateXml(xml.Replace("<property name='Quantity' type='Int32'/>",""),contracts).IsError);
        Assert.IsTrue(builder.ImportNHibernateXml(xml.Replace("name='Quantity' type='Int32'","name='Quantity' type='Int32' column='ignored'"),contracts).IsError);
        Assert.IsTrue(builder.ImportNHibernateXml(xml.Replace("<property name='Priority' type='Int32'/>",""),contracts).IsError);
        var model=builder.Build();Assert.IsFalse(model.IsError,model.Message+model.Exception);
        using var writer=CosmicSession.Create(manager,adapter,access,model.Result).Result;
        var row=new XmlComponentBagHolon{Id=Guid.NewGuid(),Name="XML component bag",IsActive=true,IsPublic=false,
            Lines=new(){new(){Label="duplicate",Quantity=2,Details=new(){Region="north",Priority=4}},new(){Label="duplicate",Quantity=2,Details=new(){Region="south",Priority=5}}}};
        owned.Add(row.Id);Assert.IsFalse(writer.Add(row).IsError);
        var saved=await Timed("xml-component-create",()=>writer.SaveChangesAsync(new CosmicWriteOptions(Guid.NewGuid())));
        Assert.IsFalse(saved.IsError,saved.Message+saved.Exception);Assert.IsTrue(saved.IsSaved);
        Assert.IsTrue(row.MetaData.ContainsKey("Lines"));Assert.IsFalse(row.MetaData["Lines"] is string);
        using var reader=CosmicSession.Create(manager,adapter,access,model.Result).Result;
        var query=reader.Query<XmlComponentBagHolon>().Result.Where(x=>x.Id==row.Id).Result;
        var loaded=await Timed("xml-component-roundtrip",()=>reader.ReadAsync(query,trackResults:false));
        Assert.IsFalse(loaded.IsError,loaded.Message+loaded.Exception);var roundtrip=loaded.Result.Single();
        Assert.AreEqual(2,roundtrip.Lines.Count);Assert.AreEqual("duplicate",roundtrip.Lines[1].Label);Assert.AreEqual(2,roundtrip.Lines[1].Quantity);
        Assert.AreNotSame(row.Lines[0],roundtrip.Lines[0]);Assert.AreNotSame(row.Lines[0].Details,roundtrip.Lines[0].Details);
        Assert.AreEqual("north",roundtrip.Lines[0].Details.Region);Assert.AreEqual("south",roundtrip.Lines[1].Details.Region);Assert.AreEqual(5,roundtrip.Lines[1].Details.Priority);
        row.Lines.Clear();var updated=await Timed("xml-component-update",()=>writer.SaveChangesAsync(new CosmicWriteOptions(Guid.NewGuid())));
        Assert.IsFalse(updated.IsError,updated.Message+updated.Exception);Assert.IsTrue(updated.IsSaved);
        var empty=await Timed("xml-component-updated-read",()=>reader.ReadAsync(query,trackResults:false));
        Assert.IsFalse(empty.IsError,empty.Message+empty.Exception);Assert.AreEqual(0,empty.Result.Single().Lines.Count);
        var pocoXml=xml.Replace("name='ComponentBagHolon'","name='ComponentBagPoco'")
            .Replace("<bag name='Lines'>","<id name='Id' type='Guid'><generator class='guid'/></id><bag name='Lines'>");
        var pocoBuilder=new CosmicPocoModelBuilder<XmlComponentBagPoco>("M04_component_bag_"+Guid.NewGuid().ToString("N"));
        var pocoImport=pocoBuilder.ImportNHibernateXml(pocoXml,"ComponentBagPoco");Assert.IsFalse(pocoImport.IsError,pocoImport.Message+pocoImport.Exception);
        Assert.IsTrue(pocoBuilder.ImportNHibernateXml(pocoXml.Replace("type='Int32'","type='Guid'"),"ComponentBagPoco").IsError);
        var pocoModel=pocoBuilder.Build();Assert.IsFalse(pocoModel.IsError,pocoModel.Message+pocoModel.Exception);
        using var pocoWriter=CosmicPocoContext<XmlComponentBagPoco>.Create(manager,adapter,access,pocoModel.Result).Result;
        var plain=new XmlComponentBagPoco{Lines=new(){new(){Label="plain",Quantity=3,Details=new(){Region="east",Priority=6}}}};Assert.IsFalse(pocoWriter.Add(plain).IsError);
        var plainId=pocoWriter.Identity(plain).Result;owned.Add(plainId);
        var plainSaved=await Timed("poco-component-create",()=>pocoWriter.SaveChangesAsync(new CosmicWriteOptions(Guid.NewGuid())));
        Assert.IsFalse(plainSaved.IsError,plainSaved.Message+plainSaved.Exception);Assert.IsTrue(plainSaved.IsSaved);
        using var pocoReader=CosmicPocoContext<XmlComponentBagPoco>.Create(manager,adapter,access,pocoModel.Result).Result;
        var plainRead=await Timed("poco-component-roundtrip",()=>pocoReader.Linq().Result.Where(x=>x.Id==plainId).ToCosmicSingleAsync());
        Assert.IsFalse(plainRead.IsError,plainRead.Message+plainRead.Exception);Assert.AreEqual(3,plainRead.Result.Lines.Single().Quantity);
        Assert.AreNotSame(plain.Lines[0],plainRead.Result.Lines[0]);Assert.AreNotSame(plain.Lines[0].Details,plainRead.Result.Lines[0].Details);Assert.AreEqual("east",plainRead.Result.Lines[0].Details.Region);plainRead.Result.Lines[0].Quantity=7;plainRead.Result.Lines[0].Details.Region="west";plainRead.Result.Lines[0].Details.Priority=9;
        var plainUpdated=await Timed("poco-component-update",()=>pocoReader.SaveChangesAsync(new CosmicWriteOptions(Guid.NewGuid())));
        Assert.IsFalse(plainUpdated.IsError,plainUpdated.Message+plainUpdated.Exception);Assert.IsTrue(plainUpdated.IsSaved);
        using var winner=CosmicPocoContext<XmlComponentBagPoco>.Create(manager,adapter,access,pocoModel.Result).Result;
        var plainWinner=await Timed("poco-component-updated-read",()=>winner.Linq().Result.Where(x=>x.Id==plainId).ToCosmicSingleAsync());
        Assert.IsFalse(plainWinner.IsError,plainWinner.Message+plainWinner.Exception);Assert.AreEqual(7,plainWinner.Result.Lines.Single().Quantity);Assert.AreEqual("west",plainWinner.Result.Lines.Single().Details.Region);Assert.AreEqual(9,plainWinner.Result.Lines.Single().Details.Priority);
        using var foreign=CosmicPocoContext<XmlComponentBagPoco>.Create(manager,adapter,CosmicQueryReadAccess.OwnerOrPublic(Guid.NewGuid()).Result,pocoModel.Result).Result;
        var hidden=await Timed("poco-component-foreign",()=>foreign.Linq().Result.Where(x=>x.Id==plainId).ToCosmicListAsync());
        Assert.IsFalse(hidden.IsError,hidden.Message+hidden.Exception);Assert.AreEqual(0,hidden.Result.Count);
        return new NativeFixtureJourneyProof(9,4,new Dictionary<string,bool>{["nestedCompositeElementNative"]=true,["xmlCompositeBagMapping"]=true,["completeReflectedShape"]=true,
            ["orderedDuplicateObjects"]=true,["detachedCallerObjectGraphs"]=true,["acknowledgedNestedCollectionUpdate"]=true,
            ["ordinaryClassSharedCodec"]=true,["atomicInvalidImportPreservesModel"]=true,["foreignCallerIsolation"]=true});
    }
}
