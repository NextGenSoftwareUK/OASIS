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
    public sealed class EdmxReferenceOwner : Holon
    {
        [Newtonsoft.Json.JsonIgnore]
        [System.Text.Json.Serialization.JsonIgnore]
        public EdmxReferenceTarget? Target { get; set; }
    }

    public sealed class EdmxReferenceTarget : Holon
    {
        public string Badge { get; set; } = string.Empty;
        [Newtonsoft.Json.JsonIgnore]
        [System.Text.Json.Serialization.JsonIgnore]
        public List<EdmxReferenceOwner> Members { get; set; } = new();
        [Newtonsoft.Json.JsonIgnore]
        [System.Text.Json.Serialization.JsonIgnore]
        public List<EdmxReferenceOwner> InvalidMembers { get; } = new();
    }

    private const string EdmxReferenceFixture = """
    <edmx:Edmx Version="3.0" xmlns:edmx="http://schemas.microsoft.com/ado/2009/11/edmx">
      <edmx:Runtime>
        <edmx:StorageModels>
          <Schema Namespace="References.Store" Alias="Self" Provider="Microsoft.Data.SqlClient" ProviderManifestToken="2012" xmlns="http://schemas.microsoft.com/ado/2009/11/edm/ssdl">
            <EntityType Name="OwnerRow">
              <Key><PropertyRef Name="owner_id"/></Key>
              <Property Name="owner_id" Type="uniqueidentifier" Nullable="false"/>
              <Property Name="association.targetId" Type="uniqueidentifier" Nullable="true"/>
            </EntityType>
            <EntityType Name="TargetRow">
              <Key><PropertyRef Name="target_id"/></Key>
              <Property Name="target_id" Type="uniqueidentifier" Nullable="false"/>
            </EntityType>
            <EntityContainer Name="ReferenceStore">
              <EntitySet Name="OwnerRows" EntityType="Self.OwnerRow" Schema="dbo"/>
              <EntitySet Name="TargetRows" EntityType="Self.TargetRow" Schema="dbo"/>
            </EntityContainer>
          </Schema>
        </edmx:StorageModels>
        <edmx:ConceptualModels>
          <Schema Namespace="References" Alias="Self" xmlns="http://schemas.microsoft.com/ado/2009/11/edm">
            <EntityType Name="OwnerEntity">
              <Key><PropertyRef Name="Id"/></Key>
              <Property Name="Id" Type="Guid" Nullable="false"/>
              <Property Name="TargetId" Type="Guid" Nullable="true"/>
              <NavigationProperty Name="Target" Relationship="Self.OwnerTarget" FromRole="Owner" ToRole="Target"/>
            </EntityType>
            <EntityType Name="TargetEntity">
              <Key><PropertyRef Name="Id"/></Key>
              <Property Name="Id" Type="Guid" Nullable="false"/>
              <NavigationProperty Name="Members" Relationship="Self.OwnerTarget" FromRole="Target" ToRole="Owner"/>
            </EntityType>
            <Association Name="OwnerTarget">
              <End Type="Self.OwnerEntity" Role="Owner" Multiplicity="*"/>
              <End Type="Self.TargetEntity" Role="Target" Multiplicity="0..1"/>
              <ReferentialConstraint>
                <Principal Role="Target"><PropertyRef Name="Id"/></Principal>
                <Dependent Role="Owner"><PropertyRef Name="TargetId"/></Dependent>
              </ReferentialConstraint>
            </Association>
            <EntityContainer Name="ReferenceContext">
              <EntitySet Name="Owners" EntityType="Self.OwnerEntity"/>
              <EntitySet Name="Targets" EntityType="Self.TargetEntity"/>
              <AssociationSet Name="OwnerTargets" Association="Self.OwnerTarget">
                <End Role="Owner" EntitySet="Owners"/>
                <End Role="Target" EntitySet="Targets"/>
              </AssociationSet>
            </EntityContainer>
          </Schema>
        </edmx:ConceptualModels>
        <edmx:Mappings>
          <Mapping Space="C-S" xmlns="http://schemas.microsoft.com/ado/2009/11/mapping/cs">
            <EntityContainerMapping StorageEntityContainer="ReferenceStore" CdmEntityContainer="ReferenceContext">
              <EntitySetMapping Name="Owners">
                <EntityTypeMapping TypeName="References.OwnerEntity">
                  <MappingFragment StoreEntitySet="OwnerRows">
                    <ScalarProperty Name="Id" ColumnName="owner_id"/>
                    <ScalarProperty Name="TargetId" ColumnName="association.targetId"/>
                  </MappingFragment>
                </EntityTypeMapping>
              </EntitySetMapping>
              <EntitySetMapping Name="Targets">
                <EntityTypeMapping TypeName="References.TargetEntity">
                  <MappingFragment StoreEntitySet="TargetRows">
                    <ScalarProperty Name="Id" ColumnName="target_id"/>
                  </MappingFragment>
                </EntityTypeMapping>
              </EntitySetMapping>
            </EntityContainerMapping>
          </Mapping>
        </edmx:Mappings>
      </edmx:Runtime>
    </edmx:Edmx>
    """;

    private static string RequiredEdmxReferenceFixture()
        => EdmxReferenceFixture
            .Replace("Multiplicity=\"0..1\"", "Multiplicity=\"1\"", StringComparison.Ordinal)
            .Replace("Name=\"association.targetId\" Type=\"uniqueidentifier\" Nullable=\"true\"",
                     "Name=\"association.targetId\" Type=\"uniqueidentifier\" Nullable=\"false\"", StringComparison.Ordinal)
            .Replace("Name=\"TargetId\" Type=\"Guid\" Nullable=\"true\"",
                     "Name=\"TargetId\" Type=\"Guid\" Nullable=\"false\"", StringComparison.Ordinal);

    private static CosmicModelBuilder EdmxReferenceBuilder()
    {
        var builder = new CosmicModelBuilder();
        var target = builder.Entity<EdmxReferenceTarget>();
        target.HasDiscriminator("association.kind").HasValue<EdmxReferenceTarget>("target");
        target.Property(row => row.Badge).HasMetadataKey("association.badge");
        builder.Entity<EdmxReferenceOwner>().HasDiscriminator("association.kind").HasValue<EdmxReferenceOwner>("owner");
        return builder;
    }

    [TestMethod]
    public void EdmxFixedReferenceRejectsInvalidAssociationBeforeAdmission()
    {
        var required = RequiredEdmxReferenceFixture();
        var nullableStore = required.Replace("Name=\"association.targetId\" Type=\"uniqueidentifier\" Nullable=\"false\"",
            "Name=\"association.targetId\" Type=\"uniqueidentifier\" Nullable=\"true\"", StringComparison.Ordinal);
        var nullableConcept = required.Replace("Name=\"TargetId\" Type=\"Guid\" Nullable=\"false\"",
            "Name=\"TargetId\" Type=\"Guid\" Nullable=\"true\"", StringComparison.Ordinal);
        var requiredBuilder = EdmxReferenceBuilder();
        foreach (var invalid in new[] { nullableStore, nullableConcept })
            Assert.IsTrue(requiredBuilder.ImportEdmxFixedReference<EdmxReferenceOwner, EdmxReferenceTarget>(
                invalid, "Owners", "Target", "Targets").IsError);
        Assert.IsFalse(requiredBuilder.ImportEdmxFixedReference<EdmxReferenceOwner, EdmxReferenceTarget>(
            required, "Owners", "Target", "Targets").IsError);
        var builder = EdmxReferenceBuilder();
        var wrongRole = EdmxReferenceFixture.Replace("ToRole=\"Target\"", "ToRole=\"Owner\"");
        var wrongKey = EdmxReferenceFixture.Replace("ColumnName=\"association.targetId\"", "ColumnName=\"owner_id\"");
        foreach (var invalid in new[] { wrongRole, wrongKey })
            Assert.IsTrue(builder.ImportEdmxFixedReference<EdmxReferenceOwner, EdmxReferenceTarget>(
                invalid, "Owners", "Target", "Targets").IsError);
        var imported = builder.ImportEdmxFixedReference<EdmxReferenceOwner, EdmxReferenceTarget>(
            EdmxReferenceFixture, "Owners", "Target", "Targets");
        Assert.IsFalse(imported.IsError, imported.Message + imported.Exception);
        var model = builder.Build();
        Assert.IsFalse(model.IsError, model.Message + model.Exception);

        var inverseBuilder = EdmxReferenceBuilder();
        var wrongInverse = EdmxReferenceFixture.Replace("FromRole=\"Target\" ToRole=\"Owner\"", "FromRole=\"Owner\" ToRole=\"Target\"");
        Assert.IsTrue(inverseBuilder.ImportEdmxInverseCollection<EdmxReferenceOwner, EdmxReferenceTarget>(
            wrongInverse, "Owners", "Target", "Targets", "Members").IsError);
        var serializedInverse = EdmxReferenceFixture.Replace("Name=\"Members\"", "Name=\"InvalidMembers\"");
        Assert.IsTrue(inverseBuilder.ImportEdmxInverseCollection<EdmxReferenceOwner, EdmxReferenceTarget>(
            serializedInverse, "Owners", "Target", "Targets", "InvalidMembers").IsError);
        var inverse = inverseBuilder.ImportEdmxInverseCollection<EdmxReferenceOwner, EdmxReferenceTarget>(
            EdmxReferenceFixture, "Owners", "Target", "Targets", "Members");
        Assert.IsFalse(inverse.IsError, inverse.Message + inverse.Exception);

        var unbound = new CosmicModelBuilder();
        unbound.Entity<EdmxReferenceOwner>();
        var target = unbound.Entity<EdmxReferenceTarget>();
        Assert.IsTrue(unbound.ImportEdmxFixedReference<EdmxReferenceOwner, EdmxReferenceTarget>(
            EdmxReferenceFixture, "Owners", "Target", "Targets").IsError);
        Assert.IsFalse(unbound.Build().IsError);
        target.HasDiscriminator("association.kind").HasValue<EdmxReferenceTarget>("target");
        var retried = unbound.ImportEdmxFixedReference<EdmxReferenceOwner, EdmxReferenceTarget>(
            EdmxReferenceFixture, "Owners", "Target", "Targets");
        Assert.IsFalse(retried.IsError, retried.Message + retried.Exception);
    }

    [DataTestMethod]
    [DataRow("MongoDBOASIS")]
    [DataRow("SQLLiteDBOASIS")]
    [DataRow("Neo4jOASIS")]
    public Task EdmxFixedReferenceUsesAuthorizedNativeReads(string providerName)
        => RunGroupedDistinctNativeFixture(providerName, false, nativeJourney: VerifyEdmxFixedReference,
            nativeJourneySuffix: "-edmx-reference-native.json");

    private static async Task<NativeFixtureJourneyProof> VerifyEdmxFixedReference(IOASISStorageProvider provider,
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
        var builder = EdmxReferenceBuilder();
        var imported = builder.ImportEdmxFixedReference<EdmxReferenceOwner, EdmxReferenceTarget>(
            EdmxReferenceFixture, "Owners", "Target", "Targets");
        Assert.IsFalse(imported.IsError, imported.Message + imported.Exception);
        var built = builder.Build();
        Assert.IsFalse(built.IsError, built.Message + built.Exception);
        var exported = built.Result.ExportEdmxFixedReference<EdmxReferenceOwner, EdmxReferenceTarget>("Target");
        Assert.IsFalse(exported.IsError, exported.Message + exported.Exception);
        StringAssert.Contains(exported.Result, "ColumnName=\"association.targetId\"");
        var secondBuilder = EdmxReferenceBuilder();
        var reimported = secondBuilder.ImportEdmxFixedReference<EdmxReferenceOwner, EdmxReferenceTarget>(
            exported.Result, "Owners", "Target", "Targets");
        Assert.IsFalse(reimported.IsError, reimported.Message + reimported.Exception);
        var roundTrip = secondBuilder.Build();
        Assert.IsFalse(roundTrip.IsError, roundTrip.Message + roundTrip.Exception);
        var referenceModel = roundTrip.Result;
        var reexported = referenceModel.ExportEdmxFixedReference<EdmxReferenceOwner, EdmxReferenceTarget>("Target");
        Assert.IsFalse(reexported.IsError, reexported.Message + reexported.Exception);
        Assert.AreEqual(exported.Result, reexported.Result);
        var inverseBuilder = EdmxReferenceBuilder();
        var inverse = inverseBuilder.ImportEdmxInverseCollection<EdmxReferenceOwner, EdmxReferenceTarget>(
            RequiredEdmxReferenceFixture(), "Owners", "Target", "Targets", "Members");
        Assert.IsFalse(inverse.IsError, inverse.Message + inverse.Exception);
        var inverseModel = inverseBuilder.Build();
        Assert.IsFalse(inverseModel.IsError, inverseModel.Message + inverseModel.Exception);
        var inverseExport = inverseModel.Result.ExportEdmxInverseCollection<EdmxReferenceOwner, EdmxReferenceTarget>("Target", "Members");
        Assert.IsFalse(inverseExport.IsError, inverseExport.Message + inverseExport.Exception);
        StringAssert.Contains(inverseExport.Result, "Role=\"Target\" Multiplicity=\"1\"");
        StringAssert.Contains(inverseExport.Result, "Name=\"TargetId\" Type=\"Guid\" Nullable=\"false\"");
        Assert.IsTrue(inverseModel.Result.ExportEdmxInverseCollection<EdmxReferenceOwner, EdmxReferenceTarget>("Target", "InvalidMembers").IsError);
        var inverseRoundTripBuilder = EdmxReferenceBuilder();
        var inverseImport = inverseRoundTripBuilder.ImportEdmxInverseCollection<EdmxReferenceOwner, EdmxReferenceTarget>(
            inverseExport.Result, "Owners", "Target", "Targets", "Members");
        Assert.IsFalse(inverseImport.IsError, inverseImport.Message + inverseImport.Exception);
        var inverseRoundTrip = inverseRoundTripBuilder.Build();
        Assert.IsFalse(inverseRoundTrip.IsError, inverseRoundTrip.Message + inverseRoundTrip.Exception);
        var model = inverseRoundTrip.Result;
        var inverseReexport = model.ExportEdmxInverseCollection<EdmxReferenceOwner, EdmxReferenceTarget>("Target", "Members");
        Assert.IsFalse(inverseReexport.IsError, inverseReexport.Message + inverseReexport.Exception);
        Assert.AreEqual(inverseExport.Result, inverseReexport.Result);
        var owner = new EdmxReferenceOwner { Id = Guid.NewGuid(), Name = "edmx-public-owner", IsActive = true, IsPublic = true };
        var target = new EdmxReferenceTarget { Id = Guid.NewGuid(), Name = "edmx-private-target", Badge = "native-target", IsActive = true, IsPublic = false };
        owned.Add(owner.Id);
        owned.Add(target.Id);
        using (var writer = CosmicSession.Create(manager, adapter, access, model).Result)
        {
            Assert.IsFalse(writer.Add(owner).IsError);
            Assert.IsFalse(writer.Add(target).IsError);
            var absent = await writer.SaveChangesAsync(new CosmicWriteOptions(Guid.NewGuid()));
            Assert.IsTrue(absent.IsError);
            Assert.AreEqual("COSMIC_FIXED_REFERENCE_INVALID", absent.ErrorCode);
            Assert.IsFalse(absent.IsSaved);
            var bound = writer.SetReference(owner, row => row.Target, target);
            Assert.IsFalse(bound.IsError, bound.Message + bound.Exception);
            var cleared = writer.SetReference<EdmxReferenceOwner, EdmxReferenceTarget>(owner, row => row.Target, null!);
            Assert.IsTrue(cleared.IsError);
            Assert.AreEqual<Guid?>(target.Id, owner.Target?.Id);
            var saved = await writer.SaveChangesAsync(new CosmicWriteOptions(Guid.NewGuid()));
            Assert.IsFalse(saved.IsError, saved.Message + saved.Exception);
            Assert.IsTrue(saved.IsSaved);
        }
        using var reader = CosmicSession.Create(manager, adapter, access, model).Result;
        var loaded = await reader.Linq<EdmxReferenceOwner>().Result.Where(row => row.Id == owner.Id).ToCosmicSingleAsync();
        Assert.IsFalse(loaded.IsError, loaded.Message + loaded.Exception);
        Assert.IsNull(loaded.Result.Target);
        Assert.IsTrue(loaded.Result.MetaData.ContainsKey("association.targetId"));
        var reference = await reader.LoadReferenceAsync(loaded.Result, row => row.Target);
        Assert.IsFalse(reference.IsError, reference.Message + reference.Exception);
        Assert.IsTrue(reference.IsLoaded);
        Assert.AreEqual(target.Id, reference.Result.Id);
        Assert.AreEqual(0, reference.Result.Members.Count);
        var members = await reader.LoadCollectionAsync(reference.Result, row => row.Members, 2);
        Assert.IsFalse(members.IsError, members.Message + members.Exception);
        CollectionAssert.AreEqual(new[] { owner.Id }, members.Result.Select(row => row.Id).ToArray());

        using var foreign = CosmicSession.Create(manager, adapter, CosmicQueryReadAccess.OwnerOrPublic(Guid.NewGuid()).Result, model).Result;
        var publicOwner = await foreign.Linq<EdmxReferenceOwner>().Result.Where(row => row.Id == owner.Id).ToCosmicSingleAsync();
        Assert.IsFalse(publicOwner.IsError, publicOwner.Message + publicOwner.Exception);
        var hidden = await foreign.LoadReferenceAsync(publicOwner.Result, row => row.Target);
        Assert.IsFalse(hidden.IsError, hidden.Message + hidden.Exception);
        Assert.IsFalse(hidden.IsLoaded);
        Assert.IsNull(hidden.Result);
        Assert.IsTrue(publicOwner.Result.MetaData.ContainsKey("association.targetId"));
        return new NativeFixtureJourneyProof(5, 2, new Dictionary<string, bool>
        {
            ["edmxFixedReferenceNativeLoad"] = true,
            ["edmxFixedReferenceStoreAlias"] = true,
            ["edmxFixedReferenceCallerIsolation"] = true,
            ["edmxInverseForeignKeyNativeRoundTrip"] = true,
            ["edmxRequiredForeignKeyEnforced"] = true
        });
    }
}
