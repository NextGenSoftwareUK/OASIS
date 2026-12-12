using NextGenSoftware.OASIS.API.Core.Holons;
using NextGenSoftware.OASIS.API.Core.Queries;
using NextGenSoftware.OASIS.Common;
using Xunit;

namespace NextGenSoftware.OASIS.API.Core.UnitTests;

/// <summary>The NHibernate XML import's admission rules, through the public CosmicModelBuilder surface. Signed: Tess (Claude).</summary>
public class CosmicNhMappingImportTests
{
    private static readonly IReadOnlyDictionary<string, Type> Contracts = new Dictionary<string, Type> { ["Holon"] = typeof(Holon) };

    private static string Mapping(string body, string classAttributes = "name=\"Holon\"") =>
        $"<hibernate-mapping xmlns=\"urn:nhibernate-mapping-2.2\"><class {classAttributes}>{body}</class></hibernate-mapping>";

    private static OASISResult<bool> Import(string xml, IReadOnlyDictionary<string, Type>? contracts = null) =>
        new CosmicModelBuilder().ImportNHibernateXml(xml, contracts ?? Contracts);

    [Fact]
    public void AdmittedMapping_ImportsAndBuildsAModelWithTheEntity()
    {
        CosmicModelBuilder builder = new();
        OASISResult<bool> imported = builder.ImportNHibernateXml(
            Mapping("<property name=\"Name\"/><property name=\"Description\"/>"), Contracts);

        Assert.False(imported.IsError, imported.Message);
        OASISResult<CosmicModel> built = builder.Build();
        Assert.False(built.IsError, built.Message);
        Assert.Contains(typeof(Holon), built.Result.EntityTypes);
    }

    [Fact]
    public void ReadOnlyEntity_IsAccepted()
    {
        Assert.False(Import(Mapping("<property name=\"Name\"/>", "name=\"Holon\" mutable=\"false\"")).IsError);
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    public void EmptyXml_IsRejected(string xml) => Assert.True(Import(xml).IsError);

    [Fact]
    public void OversizedXml_IsRejected() =>
        Assert.True(Import(new string('x', 1048577)).IsError);

    [Fact]
    public void EmptyOrNullAllowlist_IsRejected()
    {
        Assert.True(Import(Mapping(""), new Dictionary<string, Type>()).IsError);
        Assert.True(new CosmicModelBuilder().ImportNHibernateXml(Mapping(""), null!).IsError);
    }

    [Fact]
    public void ClassOutsideTheAllowlist_IsRejected() =>
        Assert.True(Import(Mapping("", "name=\"Other\"")).IsError);

    [Fact]
    public void NonHolonOrAbstractContracts_AreRejected()
    {
        Assert.True(Import(Mapping("", "name=\"X\""), new Dictionary<string, Type> { ["X"] = typeof(string) }).IsError);
        Assert.True(Import(Mapping("", "name=\"X\""), new Dictionary<string, Type> { ["X"] = typeof(HolonBase) }).IsError);
    }

    [Fact]
    public void MalformedXmlOrUnknownAttributesAndElements_AreRejected()
    {
        Assert.True(Import("<hibernate-mapping").IsError);
        Assert.True(Import(Mapping("", "name=\"Holon\" surprise=\"1\"")).IsError);
        Assert.True(Import(Mapping("<property name=\"Name\" bogus=\"1\"/>")).IsError);
        Assert.True(Import(Mapping("<property name=\"NoSuchProperty\"/>")).IsError);
        Assert.True(Import(Mapping("<property name=\"Name\"/><property name=\"Name\"/>")).IsError);
    }

    [Fact]
    public void OptimisticLockOtherThanVersion_IsNotSupported() =>
        Assert.True(Import(Mapping("", "name=\"Holon\" optimistic-lock=\"all\"")).IsError);

    [Fact]
    public void SubclassOrDiscriminatorValueWithoutADiscriminator_IsRejected() =>
        Assert.True(Import(Mapping("", "name=\"Holon\" discriminator-value=\"h\"")).IsError);

    [Fact]
    public void SecondImportOfTheSameEntity_ConflictsAndLeavesTheFirstIntact()
    {
        CosmicModelBuilder builder = new();
        Assert.False(builder.ImportNHibernateXml(Mapping("<property name=\"Name\"/>"), Contracts).IsError);

        OASISResult<bool> again = builder.ImportNHibernateXml(Mapping("<property name=\"Name\"/>"), Contracts);

        Assert.True(again.IsError);
        Assert.Equal("COSMIC_XML_MAPPING_CONFLICT", again.ErrorCode);
        Assert.False(builder.Build().IsError);
    }
}
