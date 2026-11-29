using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using NextGenSoftware.OASIS.API.Core.Enums;
using NextGenSoftware.OASIS.API.Core.Interfaces;
using NextGenSoftware.OASIS.API.Core.Managers;
using NextGenSoftware.OASIS.API.Core.Queries;
using NextGenSoftware.OASIS.API.DNA;

namespace NextGenSoftware.OASIS.API.Providers.Neo4jOASIS.IntegrationTests;

public sealed partial class CqlV1Web4NativeTests
{
    public sealed class EdmxOrderLine
    {
        public string OrderNumber { get; set; }
        public int LineNumber { get; set; }
        public string Label { get; set; }
        public decimal Amount { get; set; }
    }

    private const string EdmxCompositeFixture = """
    <?xml version="1.0" encoding="utf-8"?>
    <edmx:Edmx Version="3.0" xmlns:edmx="http://schemas.microsoft.com/ado/2009/11/edmx">
      <edmx:Runtime>
        <edmx:StorageModels>
          <Schema Namespace="Orders.Store" Alias="Self" Provider="System.Data.SqlClient" ProviderManifestToken="2012" xmlns="http://schemas.microsoft.com/ado/2009/11/edm/ssdl">
            <EntityType Name="OrderLine">
              <Key><PropertyRef Name="order_no"/><PropertyRef Name="line_no"/></Key>
              <Property Name="order_no" Type="nvarchar" MaxLength="24" Nullable="false"/>
              <Property Name="line_no" Type="int" Nullable="false"/>
              <Property Name="display_label" Type="nvarchar" MaxLength="60" Nullable="false"/>
              <Property Name="line_amount" Type="decimal" Precision="9" Scale="2" Nullable="false"/>
            </EntityType>
            <EntityContainer Name="OrdersStore">
              <EntitySet Name="StoreOrderLines" EntityType="Self.OrderLine" Schema="dbo" Table="OrderLines"/>
            </EntityContainer>
          </Schema>
        </edmx:StorageModels>
        <edmx:ConceptualModels>
          <Schema Namespace="Orders" Alias="Self" xmlns="http://schemas.microsoft.com/ado/2009/11/edm">
            <EntityType Name="Line">
              <Key><PropertyRef Name="OrderNumber"/><PropertyRef Name="LineNumber"/></Key>
              <Property Name="OrderNumber" Type="String" MaxLength="32" Nullable="false"/>
              <Property Name="LineNumber" Type="Int32" Nullable="false"/>
              <Property Name="Label" Type="String" MaxLength="80" Nullable="true"/>
              <Property Name="Amount" Type="Decimal" Precision="8" Scale="4" Nullable="false"/>
            </EntityType>
            <EntityContainer Name="OrdersContext">
              <EntitySet Name="Lines" EntityType="Orders.Line"/>
            </EntityContainer>
          </Schema>
        </edmx:ConceptualModels>
        <edmx:Mappings>
          <Mapping Space="C-S" xmlns="http://schemas.microsoft.com/ado/2009/11/mapping/cs">
            <EntityContainerMapping StorageEntityContainer="OrdersStore" CdmEntityContainer="OrdersContext">
              <EntitySetMapping Name="Lines">
                <EntityTypeMapping TypeName="Orders.Line">
                  <MappingFragment StoreEntitySet="StoreOrderLines">
                    <ScalarProperty Name="Label" ColumnName="display_label"/>
                    <ScalarProperty Name="Amount" ColumnName="line_amount"/>
                    <ScalarProperty Name="LineNumber" ColumnName="line_no"/>
                    <ScalarProperty Name="OrderNumber" ColumnName="order_no"/>
                  </MappingFragment>
                </EntityTypeMapping>
              </EntitySetMapping>
            </EntityContainerMapping>
          </Mapping>
        </edmx:Mappings>
      </edmx:Runtime>
    </edmx:Edmx>
    """;

    [TestMethod]
    public void EdmxScalarModelPreservesKeyOrderAndRejectsIncompatibleStoreSchema()
    {
        var builder = new CosmicPocoModelBuilder<EdmxOrderLine>("EdmxOrderLine");
        var imported = builder.ImportEdmx(EdmxCompositeFixture, "Lines");
        Assert.IsFalse(imported.IsError, imported.Message + imported.Exception);
        var built = builder.Build();
        Assert.IsFalse(built.IsError, built.Message + built.Exception);
        CollectionAssert.AreEqual(new[] { "OrderNumber", "LineNumber" }, built.Result.PrimaryKeyProperties.ToArray());
        CollectionAssert.AreEquivalent(new[] { "OrderNumber", "LineNumber", "Label", "Amount" }, built.Result.Properties.ToArray());

        var wrongType = EdmxCompositeFixture.Replace("Name=\"line_no\" Type=\"int\"", "Name=\"line_no\" Type=\"bit\"");
        Assert.IsTrue(builder.ImportEdmx(wrongType, "Lines").IsError);
        Assert.IsTrue(builder.ImportEdmx(EdmxCompositeFixture, "MissingSet").IsError);
        var unchanged = builder.Build();
        Assert.IsFalse(unchanged.IsError, unchanged.Message + unchanged.Exception);
        CollectionAssert.AreEqual(built.Result.PrimaryKeyProperties.ToArray(), unchanged.Result.PrimaryKeyProperties.ToArray());

        var exported = built.Result.ExportEdmx("Lines", "OrderLines");
        Assert.IsFalse(exported.IsError, exported.Message + exported.Exception);
        var secondBuilder = new CosmicPocoModelBuilder<EdmxOrderLine>("EdmxOrderLine");
        var reimported = secondBuilder.ImportEdmx(exported.Result, "Lines");
        Assert.IsFalse(reimported.IsError, reimported.Message + reimported.Exception);
        var second = secondBuilder.Build();
        Assert.IsFalse(second.IsError, second.Message + second.Exception);
        var reexported = second.Result.ExportEdmx("Lines", "OrderLines");
        Assert.IsFalse(reexported.IsError, reexported.Message + reexported.Exception);
        Assert.AreEqual(exported.Result, reexported.Result);
        StringAssert.Contains(exported.Result, "ColumnName=\"display_label\"");
        StringAssert.Contains(exported.Result, "MaxLength=\"60\"");
        StringAssert.Contains(exported.Result, "Precision=\"6\" Scale=\"2\"");
    }

    [DataTestMethod]
    [DataRow("MongoDBOASIS")]
    [DataRow("SQLLiteDBOASIS")]
    [DataRow("Neo4jOASIS")]
    public Task EdmxScalarModelRunsOnNativeStore(string providerName)
        => RunGroupedDistinctNativeFixture(providerName, false, nativeJourney: VerifyEdmxScalarModel,
            nativeJourneySuffix: "-edmx-scalar-native.json");

    private static async Task<NativeFixtureJourneyProof> VerifyEdmxScalarModel(IOASISStorageProvider provider,
        List<Guid> owned, Dictionary<string, long> timings)
    {
        var adapter = (ICosmicQueryStorageProvider)provider;
        var actor = Guid.NewGuid();
        var dna = new OASISDNA { OASIS = new NextGenSoftware.OASIS.API.DNA.OASIS
        {
            HyperDriveMode = HyperDriveModes.V2,
            StorageProviders = new StorageProviderSettings { LogSwitchingProviders = false }
        } };
        var registry = new ProviderManager(null, dna) { IsAutoFailOverEnabled = false, IsAutoReplicationEnabled = false, IsAutoLoadBalanceEnabled = false };
        var manager = new HolonManager(provider, dna, registry);
        var access = CosmicQueryReadAccess.OwnerOrPublic(actor).Result;
        var builder = new CosmicPocoModelBuilder<EdmxOrderLine>("EdmxOrderLine_" + actor.ToString("N"));
        var imported = builder.ImportEdmx(EdmxCompositeFixture, "Lines");
        Assert.IsFalse(imported.IsError, imported.Message + imported.Exception);
        var built = builder.Build();
        Assert.IsFalse(built.IsError, built.Message + built.Exception);
        var exported = built.Result.ExportEdmx("Lines", "OrderLines");
        Assert.IsFalse(exported.IsError, exported.Message + exported.Exception);
        var roundTripBuilder = new CosmicPocoModelBuilder<EdmxOrderLine>(built.Result.Contract);
        var reimported = roundTripBuilder.ImportEdmx(exported.Result, "Lines");
        Assert.IsFalse(reimported.IsError, reimported.Message + reimported.Exception);
        var roundTrip = roundTripBuilder.Build();
        Assert.IsFalse(roundTrip.IsError, roundTrip.Message + roundTrip.Exception);
        await using var session = CosmicPocoContext<EdmxOrderLine>.Create(manager, adapter, access, roundTrip.Result).Result;
        var item = new EdmxOrderLine { OrderNumber = "edmx-first", LineNumber = 3, Label = "native-value", Amount = 1234.56m };
        var added = session.Add(item);
        Assert.IsFalse(added.IsError, added.Message + added.Exception);
        var identity = session.Identity(item);
        Assert.IsFalse(identity.IsError, identity.Message + identity.Exception);
        owned.Add(identity.Result);
        var saveWatch = System.Diagnostics.Stopwatch.StartNew();
        var saved = await session.SaveChangesAsync(new CosmicWriteOptions(Guid.NewGuid()));
        timings.Add("edmx-save", saveWatch.ElapsedMilliseconds);
        Assert.IsFalse(saved.IsError, saved.Message + saved.Exception);
        Assert.IsTrue(saved.IsSaved);

        var readWatch = System.Diagnostics.Stopwatch.StartNew();
        using var reader = CosmicPocoContext<EdmxOrderLine>.Create(manager, adapter, access, built.Result).Result;
        var read = await reader.Linq(4, CosmicQueryTrackingMode.NoTracking).Result
            .Where(line => line.OrderNumber == "edmx-first" && line.LineNumber == 3).Take(2).ToCosmicListAsync();
        timings.Add("edmx-read", readWatch.ElapsedMilliseconds);
        Assert.IsFalse(read.IsError, read.Message + read.Exception);
        Assert.AreEqual("native-value", read.Result.Single().Label);
        Assert.AreEqual(1234.56m, read.Result.Single().Amount);
        return new NativeFixtureJourneyProof(1, 1, new Dictionary<string, bool> { ["edmxScalarCompositeRoundTrip"] = true });
    }
}
