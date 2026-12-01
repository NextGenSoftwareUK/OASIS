using System.Diagnostics;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using NextGenSoftware.OASIS.API.Core.Enums;
using NextGenSoftware.OASIS.API.Core.Interfaces;
using NextGenSoftware.OASIS.API.Core.Managers;
using NextGenSoftware.OASIS.API.Core.Queries;
using NextGenSoftware.OASIS.API.DNA;

namespace NextGenSoftware.OASIS.API.Providers.Neo4jOASIS.IntegrationTests;

public sealed partial class CqlV1Web4NativeTests
{
    private const string UnionSubclassXml = """
        <hibernate-mapping xmlns="urn:nhibernate-mapping-2.2">
          <class name="Root" abstract="true">
            <id name="Id" type="Guid" generator="assigned"/>
            <property name="Score" column="union_score" type="Int64"/>
            <union-subclass name="Text" table="UnionText">
              <property name="Code" column="union_code" type="String"/>
            </union-subclass>
            <union-subclass name="Flag" table="UnionFlag">
              <property name="Enabled" column="union_enabled" type="Boolean"/>
            </union-subclass>
          </class>
        </hibernate-mapping>
        """;

    private const string TopLevelUnionSubclassXml = """
        <hibernate-mapping xmlns="urn:nhibernate-mapping-2.2">
          <union-subclass name="Text" extends="Root" table="UnionText">
            <property name="Code" column="union_code" type="String"/>
          </union-subclass>
          <class name="Root" abstract="true">
            <id name="Id" type="Guid" generator="assigned"/>
            <property name="Score" column="union_score" type="Int64"/>
          </class>
          <union-subclass name="Flag" extends="Root" table="UnionFlag">
            <property name="Enabled" column="union_enabled" type="Boolean"/>
          </union-subclass>
        </hibernate-mapping>
        """;


    private static IReadOnlyDictionary<string, Type> UnionSubclassContracts() => new Dictionary<string, Type>
    {
        ["Root"] = typeof(ConcreteJourneyRoot),
        ["Text"] = typeof(ConcreteJourneyText),
        ["Flag"] = typeof(ConcreteJourneyFlag)
    };

    [TestMethod]
    public void XmlUnionSubclassRejectsAliasConflictsAtomically()
    {
        var builder = new CosmicModelBuilder();
        var conflicted = UnionSubclassXml.Replace("UnionFlag", "UnionText", StringComparison.Ordinal);
        var detached = TopLevelUnionSubclassXml.Replace(
            "extends=\"Root\"", "extends=\"Flag\"", StringComparison.Ordinal);
        Assert.IsTrue(builder.ImportNHibernateXml(detached, UnionSubclassContracts()).IsError);
        Assert.IsTrue(builder.ImportNHibernateXml(conflicted, UnionSubclassContracts()).IsError);
        var imported = builder.ImportNHibernateXml(UnionSubclassXml, UnionSubclassContracts());
        Assert.IsFalse(imported.IsError, imported.Message + imported.Exception);
        var built = builder.Build();
        Assert.IsFalse(built.IsError, built.Message + built.Exception);
        Assert.IsTrue(built.Result.UsesConcreteTypePartitions);
        var manifest = built.Result.ConcreteTypeHierarchies.Single().Manifest;
        Assert.AreEqual("cosmic_type", manifest.DiscriminatorMetadataKey);
        CollectionAssert.AreEquivalent(new[] { "UnionText", "UnionFlag" },
            manifest.Partitions.Select(partition => partition.DiscriminatorValue).ToArray());
    }

    [DataTestMethod]
    [DataRow("MongoDBOASIS")]
    [DataRow("SQLLiteDBOASIS")]
    [DataRow("Neo4jOASIS")]
    public Task NativeXmlUnionSubclassBuildsAndQueriesPhysicalPartitions(string providerName)
        => RunGroupedDistinctNativeFixture(providerName, false, nativeJourney: VerifyNativeXmlUnionSubclass,
            nativeJourneySuffix: "-xml-union-subclass-native.json");

    private static async Task<NativeFixtureJourneyProof> VerifyNativeXmlUnionSubclass(IOASISStorageProvider provider,
        List<Guid> owned, Dictionary<string, long> timings)
    {
        Assert.AreEqual("true", Environment.GetEnvironmentVariable("GITHUB_ACTIONS"));
        var builder = new CosmicModelBuilder();
        var imported = builder.ImportNHibernateXml(TopLevelUnionSubclassXml, UnionSubclassContracts());
        Assert.IsFalse(imported.IsError, imported.Message + imported.Exception);
        var model = builder.Build();
        Assert.IsFalse(model.IsError, model.Message + model.Exception);
        Assert.IsTrue(model.Result.UsesConcreteTypePartitions);

        var storage = (ICosmicConcreteTypeStorageProvider)provider;
        var catalogue = await storage.RegisterConcreteTypeManifestAsync(model.Result.ConcreteTypeHierarchies.Single().Manifest);
        Assert.IsFalse(catalogue.IsError, catalogue.Message + catalogue.Exception);
        Assert.IsTrue(catalogue.IsLoaded);

        var adapter = (ICosmicQueryStorageProvider)provider;
        var owner = Guid.NewGuid();
        var access = CosmicQueryReadAccess.OwnerOrPublic(owner).Result;
        var dna = new OASISDNA { OASIS = new NextGenSoftware.OASIS.API.DNA.OASIS
        {
            HyperDriveMode = HyperDriveModes.V2, StorageProviders = new StorageProviderSettings { LogSwitchingProviders = false }
        } };
        var registry = new ProviderManager(null, dna)
        {
            IsAutoFailOverEnabled = false, IsAutoReplicationEnabled = false, IsAutoLoadBalanceEnabled = false
        };
        var manager = new HolonManager(provider, dna, registry);
        var text = new ConcreteJourneyText
        {
            Id = Guid.NewGuid(), Name = "union text", Score = 3, Code = "xml", IsActive = true, IsPublic = false
        };
        var flag = new ConcreteJourneyFlag
        {
            Id = Guid.NewGuid(), Name = "union flag", Score = 7, Enabled = true, IsActive = true, IsPublic = false
        };
        var ids = new[] { text.Id, flag.Id };
        owned.AddRange(ids);
        var elapsed = Stopwatch.StartNew();
        using (var writer = CosmicSession.Create(manager, adapter, access, model.Result).Result)
        {
            Assert.IsFalse(writer.Add(text).IsError);
            Assert.IsFalse(writer.Add(flag).IsError);
            var saved = await writer.SaveChangesAsync(new CosmicWriteOptions(Guid.NewGuid()));
            Assert.IsFalse(saved.IsError, saved.Message + saved.Exception);
            Assert.IsTrue(saved.IsSaved);
        }
        timings.Add("xml-union-acknowledged-save", elapsed.ElapsedMilliseconds);

        using var reader = CosmicSession.Create(manager, adapter, access, model.Result).Result;
        elapsed.Restart();
        var query = await reader.Linq<ConcreteJourneyRoot>().Result.Where(row => ids.Contains(row.Id))
            .OrderBy(row => row.Score).ToCosmicListAsync();
        timings.Add("xml-union-native-base-read", elapsed.ElapsedMilliseconds);
        Assert.IsFalse(query.IsError, query.Message + query.Exception);
        Assert.AreEqual(2, query.Result.Count);
        Assert.AreEqual("xml", ((ConcreteJourneyText)query.Result[0]).Code);
        Assert.AreEqual(3L, query.Result[0].Score);
        Assert.IsTrue(((ConcreteJourneyFlag)query.Result[1]).Enabled);
        Assert.AreEqual(7L, query.Result[1].Score);
        foreach (var id in ids)
        {
            var point = await provider.LoadHolonAsync(id, loadChildren: false);
            Assert.IsFalse(point.IsError, point.Message + point.Exception);
            Assert.IsTrue(point.MetaData.ContainsKey(CosmicConcreteTypeRoute.StorageBindingResultKey));
        }
        return new NativeFixtureJourneyProof(4, 2, new Dictionary<string, bool>
        {
            ["topLevelExtendsBuildsPhysicalManifest"] = true, ["realNativeCatalogueRegistered"] = true,
            ["abstractQueryMaterializesInheritedAndLeafProperties"] = true, ["nativePointReceiptsRetainStorageBinding"] = true
        });
    }
}
