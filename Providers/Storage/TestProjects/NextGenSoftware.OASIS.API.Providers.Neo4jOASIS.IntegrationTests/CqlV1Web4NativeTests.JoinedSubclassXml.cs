using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using NextGenSoftware.OASIS.API.Core.Holons;
using NextGenSoftware.OASIS.API.Core.Queries;

namespace NextGenSoftware.OASIS.API.Providers.Neo4jOASIS.IntegrationTests;

public sealed partial class CqlV1Web4NativeTests
{
    public class JoinedXmlRootHolon:Holon {public string Caption {get;set;}="";}
    public class JoinedXmlMidHolon:JoinedXmlRootHolon {public int Score {get;set;}}
    public sealed class JoinedXmlLeafHolon:JoinedXmlMidHolon {public bool Flag {get;set;}}
    public sealed class JoinedXmlUntouchedHolon:Holon {public string Value {get;set;}="";}

    private const string JoinedNestedXml=@"<hibernate-mapping xmlns='urn:nhibernate-mapping-2.2'>
      <class name='xml-root'>
        <id name='Id' type='Guid'/>
        <property name='Caption' column='root_caption' type='String'/>
        <joined-subclass name='xml-mid' table='XmlMidRows'>
          <key><column name='Id'/></key><property name='Score' column='mid_score' type='Int32'/>
          <joined-subclass name='xml-leaf' table='XmlLeafRows'>
            <key><column name='Id'/></key><property name='Flag' column='leaf_flag' type='Boolean'/>
          </joined-subclass>
        </joined-subclass>
      </class>
    </hibernate-mapping>";

    private static Dictionary<string,Type> JoinedNestedContracts()=>new(StringComparer.Ordinal)
    {
        ["xml-root"]=typeof(JoinedXmlRootHolon),["xml-mid"]=typeof(JoinedXmlMidHolon),
        ["xml-leaf"]=typeof(JoinedXmlLeafHolon)
    };

    [TestMethod]
    public void JoinedSubclassXmlCapturesNestedOwnershipAndAliases()
    {
        var builder=new CosmicModelBuilder();
        var imported=builder.ImportNHibernateXml(JoinedNestedXml,JoinedNestedContracts());
        Assert.IsFalse(imported.IsError,imported.Message+imported.Exception);
        var built=builder.Build();Assert.IsFalse(built.IsError,built.Message+built.Exception);
        var model=built.Result;Assert.IsTrue(model.UsesTypeFragments);
        Assert.AreEqual(3,model.EntityTypes.Count);
        Assert.AreEqual(0,model.TypeFragments(typeof(JoinedXmlRootHolon)).Count);
        var mid=model.TypeFragments(typeof(JoinedXmlMidHolon)).Single();
        var leaf=model.TypeFragments(typeof(JoinedXmlLeafHolon));Assert.AreEqual(2,leaf.Count);
        Assert.AreEqual("XmlMidRows",mid.Name);Assert.AreEqual(typeof(JoinedXmlMidHolon),mid.Contract);
        var leafOwn=leaf.Single(part=>part.Contract==typeof(JoinedXmlLeafHolon));
        Assert.AreEqual("XmlLeafRows",leafOwn.Name);
        CollectionAssert.AreEquivalent(new[]{"Score","Flag"},leaf.SelectMany(part=>part.Properties).Select(property=>property.Name).ToArray());
        var scoreQuery=CosmicQuery<JoinedXmlLeafHolon>.Create().WithModel(model).Result.Where(row=>row.Score>0);
        Assert.IsFalse(scoreQuery.IsError,scoreQuery.Message);
        var scorePath=scoreQuery.Result.BusinessPredicates.OfType<CosmicQueryComparison>().Single(predicate=>predicate.Path.Fragment!=null).Path;
        Assert.AreEqual("mid_score",scorePath.Fragment.MetadataKey);Assert.AreEqual(mid.Name,scorePath.Fragment.Part.Name);
        var rootQuery=CosmicQuery<JoinedXmlLeafHolon>.Create().WithModel(model).Result.Where(row=>row.Caption=="caption");
        Assert.IsFalse(rootQuery.IsError,rootQuery.Message);
        var rootPath=rootQuery.Result.BusinessPredicates.OfType<CosmicQueryComparison>().Single(predicate=>predicate.Path.Segments.Contains("root_caption")).Path;
        Assert.IsNull(rootPath.Fragment,"An inherited root slot stays on the root, never a derived fragment.");
        var code=new CosmicModelBuilder();
        code.Entity<JoinedXmlRootHolon>().Property(row=>row.Caption).HasMetadataKey("root_caption");
        code.Entity<JoinedXmlMidHolon>().Property(row=>row.Score).HasMetadataKey("mid_score");
        code.Entity<JoinedXmlLeafHolon>().Property(row=>row.Flag).HasMetadataKey("leaf_flag");
        code.Entity<JoinedXmlRootHolon>().HasDiscriminator().HasValue<JoinedXmlRootHolon>("xml-root")
            .HasValue<JoinedXmlMidHolon>("xml-mid").HasValue<JoinedXmlLeafHolon>("xml-leaf").UseTablePerType();
        var codeBuilt=code.Build();Assert.IsFalse(codeBuilt.IsError,codeBuilt.Message+codeBuilt.Exception);
        var rootId=Guid.NewGuid();
        foreach(var part in leaf)
        {
            var equivalent=codeBuilt.Result.TypeFragments(typeof(JoinedXmlLeafHolon)).Single(candidate=>candidate.Contract==part.Contract);
            Assert.AreEqual(equivalent.TypeIdentityKey,part.TypeIdentityKey);
            Assert.AreEqual(equivalent.PartId(rootId),part.PartId(rootId),"XML table aliases cannot change native type identity.");
        }
    }

    [TestMethod]
    public void JoinedSubclassXmlInvalidImportsRemainAtomic()
    {
        var builder=new CosmicModelBuilder();
        builder.Entity<JoinedXmlUntouchedHolon>().Property(row=>row.Value).HasMetadataKey("kept_alias");
        var invalid=new[]{
            JoinedNestedXml.Replace("table='XmlMidRows'","table='XmlMidRows' optional='true'"),
            JoinedNestedXml.Replace("<key><column name='Id'/></key>","<key><column name='WrongId'/></key>"),
            JoinedNestedXml.Replace("name='xml-leaf'","name='not-allowlisted'"),
            // This reaches complete-model Build after successful XML normalization.
            JoinedNestedXml.Replace("column='root_caption'","column='cosmic_type'")
        };
        foreach(var xml in invalid)
        {
            var refused=builder.ImportNHibernateXml(xml,JoinedNestedContracts());
            Assert.IsTrue(refused.IsError,"Unsupported/inconsistent joined XML must fail, never flatten its segment storage.");
            Assert.AreEqual("COSMIC_XML_MAPPING_INVALID",refused.ErrorCode);
            var preserved=builder.Build();Assert.IsFalse(preserved.IsError,preserved.Message+preserved.Exception);
            CollectionAssert.AreEqual(new[]{typeof(JoinedXmlUntouchedHolon)},preserved.Result.EntityTypes.ToArray());
            Assert.IsFalse(preserved.Result.UsesTypeFragments);
            var query=CosmicQuery<JoinedXmlUntouchedHolon>.Create().WithModel(preserved.Result).Result.Where(row=>row.Value=="kept");
            Assert.IsFalse(query.IsError,query.Message);
            Assert.AreEqual("kept_alias",query.Result.BusinessPredicates.OfType<CosmicQueryComparison>().Single().Path.Segments.Single());
        }
    }

    private static CosmicModel BuildJoinedSubclassJourneyModel()
    {
        const string xml = """
            <hibernate-mapping xmlns='urn:nhibernate-mapping-2.2'>
              <joined-subclass name='score' extends='record' table='XmlScoreRows'>
                <key><column name='Id'/></key><property name='Score' column='tpt_score' type='Int32'/>
              </joined-subclass>
              <class name='record'>
                <id name='Id' type='Guid'/><property name='Caption' column='tpt_caption' type='String'/>
              </class>
              <joined-subclass name='flag' extends='record' table='XmlFlagRows'>
                <key><column name='Id'/></key><property name='Flag' column='tpt_flag' type='Boolean'/>
              </joined-subclass>
            </hibernate-mapping>
            """;
        var builder=new CosmicModelBuilder();
        var imported=builder.ImportNHibernateXml(xml,new Dictionary<string,Type>(StringComparer.Ordinal){
            ["record"]=typeof(TptRecordHolon),["score"]=typeof(TptScoreHolon),["flag"]=typeof(TptFlagHolon)});
        Assert.IsFalse(imported.IsError,imported.Message+imported.Exception);
        var built=builder.Build();Assert.IsFalse(built.IsError,built.Message+built.Exception);
        Assert.IsTrue(built.Result.UsesTypeFragments);
        Assert.AreEqual("XmlScoreRows",built.Result.TypeFragments(typeof(TptScoreHolon)).Single().Name);
        Assert.AreEqual("XmlFlagRows",built.Result.TypeFragments(typeof(TptFlagHolon)).Single().Name);
        return built.Result;
    }

    [DataTestMethod] [DataRow("MongoDBOASIS")] [DataRow("SQLLiteDBOASIS")] [DataRow("Neo4jOASIS")]
    public Task NativeJoinedSubclassXmlPreservesQueriesAndRequiredParts(string providerName)
        =>RunGroupedDistinctNativeFixture(providerName,false,
            nativeJourney:(provider,owned,timings)=>VerifyTypeFragmentJourneyWithModel(provider,owned,timings,BuildJoinedSubclassJourneyModel()),
            nativeJourneySuffix:"-joined-subclass-xml-native.json");
}
