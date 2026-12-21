using Microsoft.VisualStudio.TestTools.UnitTesting;
using NextGenSoftware.OASIS.API.Core.Enums;
using NextGenSoftware.OASIS.API.Core.Holons;
using NextGenSoftware.OASIS.API.Core.Queries;
using NextGenSoftware.OASIS.Common;

namespace NextGenSoftware.OASIS.API.Providers.SupabaseOASIS.UnitTests;

[TestClass]
public class SupabaseNativeCqlCompilerTests
{
    private static CosmicQuery<Holon> Query() =>
        CosmicQuery<Holon>.Create(CosmicQueryScope.Named(ProviderType.SupabaseOASIS).Result)
            .WithReadAccess(CosmicQueryReadAccess.AuthoritativeRecords(Guid.NewGuid(), ProviderType.SupabaseOASIS, new[] { Guid.NewGuid() }).Result).Result;

    private static string Filter(OASISResult<CosmicQuery<Holon>> query)
    {
        Assert.IsFalse(query.IsError, query.Message);
        var compiled = SupabaseNativeCqlCompiler.Compile(query.Result, ProviderType.SupabaseOASIS);
        Assert.IsFalse(compiled.IsError, compiled.Message);
        return Uri.UnescapeDataString(compiled.Result.Filter);
    }

    private static string Failure(OASISResult<CosmicQuery<Holon>> query)
    {
        var compiled = SupabaseNativeCqlCompiler.Compile(query.Result, ProviderType.SupabaseOASIS);
        Assert.IsTrue(compiled.IsError);
        return compiled.ErrorCode;
    }

    [TestMethod]
    public void StartsWithBecomesAByteRangeWithNoWildcards()
        => StringAssert.Contains(Filter(Query().Where(h => h.Name.StartsWith("Ap", StringComparison.Ordinal))),
            "and(cql_name.gte.\"Ap\",cql_name.lt.\"Aq\")");

    [TestMethod]
    public void StartsWithAtTheLastCodePointCarriesIntoThePreviousOne()
        => StringAssert.Contains(Filter(Query().Where(h => h.Name.StartsWith("a\U0010FFFF", StringComparison.Ordinal))),
            "cql_name.lt.\"b\"");

    [TestMethod]
    public void NegationKeepsNullRows()
    {
        StringAssert.Contains(Filter(Query().Where(h => h.Description != "x")), "or(cql_description.is.null,cql_description.neq.\"x\")");
        StringAssert.Contains(Filter(Query().Where(h => !h.Description.Contains("x"))), "or(cql_description.is.null,cql_description.not.like.\"*x*\")");
    }

    [TestMethod]
    public void LikeMetacharactersAreEscapedAndStarIsRefused()
    {
        StringAssert.Contains(Filter(Query().Where(h => h.Name.Contains("100%_"))), "cql_name.like.\"*100\\\\%\\\\_*\"");
        Assert.AreEqual("CQL_CAPABILITY_UNSUPPORTED", Failure(Query().Where(h => h.Name.Contains("a*b"))));
    }

    [TestMethod]
    public void MetadataEqualityIsExactAndOtherOperatorsAreRefused()
    {
        StringAssert.Contains(Filter(Query().Where(h => CosmicQueryMetadata.Value<long>(h, "rank") == 20)), "cql_doc->metaData->rank.eq.\"20\"");
        StringAssert.Contains(Filter(Query().Where(h => CosmicQueryMetadata.Value<bool>(h, "ripe") != true)), "cql_doc->metaData->ripe.eq.\"false\"");
        Assert.IsTrue(CosmicQueryPlanner.Plan(Query().Where(h => CosmicQueryMetadata.Value<long>(h, "rank") >= 20).Result, ProviderType.SupabaseOASIS,
            new[] { new CosmicQueryTarget(ProviderType.SupabaseOASIS, SupabaseNativeCqlCompiler.Capabilities) }).IsError);
    }

    [TestMethod]
    public void UnsafeMetadataSegmentsAreRefused()
    {
        Assert.AreEqual("CQL_CAPABILITY_UNSUPPORTED", Failure(Query().Where(h => CosmicQueryMetadata.Value<bool>(h, "a,b") == true)));
        Assert.AreEqual("CQL_CAPABILITY_UNSUPPORTED", Failure(Query().Where(h => CosmicQueryMetadata.Value<bool>(h, "0") == true)));
    }

    [TestMethod]
    public void OrderingIsCollatedWithNullsAndAnIdTieBreak()
    {
        var compiled = SupabaseNativeCqlCompiler.Compile(Query().OrderBy(h => h.Description).Result.ThenByDescending(h => h.Name).Result, ProviderType.SupabaseOASIS);
        Assert.AreEqual("order=cql_description.asc.nullsfirst,cql_name.desc.nullslast,id.asc", compiled.Result.Order);
    }

    [TestMethod]
    public void AnotherAuthorityIsRefused()
        => Assert.IsTrue(SupabaseNativeCqlCompiler.Compile(Query(), ProviderType.PostgreSQLOASIS).IsError);
}
