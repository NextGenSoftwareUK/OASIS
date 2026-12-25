using Microsoft.VisualStudio.TestTools.UnitTesting;
using NextGenSoftware.OASIS.API.Core.Enums;
using NextGenSoftware.OASIS.API.Core.Holons;
using NextGenSoftware.OASIS.API.Core.Queries;

namespace NextGenSoftware.OASIS.API.Providers.ElasticsearchOASIS.UnitTests;

/// <summary>Phase 2b: content predicates compile into one native bool query over the authorized catalogue.</summary>
[TestClass]
public class ElasticsearchCqlSearchTests
{
    private static CosmicQuery<Holon> Query(Guid[] ids)
        => CosmicQuery<Holon>.Create(CosmicQueryScope.Named(ProviderType.ElasticsearchOASIS).Result)
            .WithReadAccess(CosmicQueryReadAccess.AuthoritativeRecords(Guid.NewGuid(), ProviderType.ElasticsearchOASIS, ids).Result).Result;

    [TestMethod]
    public void ContentPredicatesOrderingAndWindowCompileNatively()
    {
        var ids = new[] { Guid.NewGuid(), Guid.NewGuid() };
        var query = Query(ids).Where(h => h.Name.StartsWith("Ap", StringComparison.Ordinal) && !h.Description.EndsWith("*x?", StringComparison.Ordinal)
                && h.Name != "Apple" && h.Description.Contains("ruit", StringComparison.Ordinal)).Result
            .OrderByDescending(h => h.Name).Result.Skip(1).Result.Take(1).Result;
        var body = ElasticsearchCqlCompiler.CompileSearch(query, ProviderType.ElasticsearchOASIS, ids);
        Assert.IsFalse(body.IsError, body.Message);
        var json = body.Result.ToJsonString();
        StringAssert.Contains(json, "\"prefix\":{\"name\":{\"value\":\"Ap\",\"case_insensitive\":false}}");
        StringAssert.Contains(json, "\"must_not\"");
        StringAssert.Contains(json, "\"term\":{\"name\":\"Apple\"}");
        StringAssert.Contains(json, "\"term\":{\"isDeleted\":false}");
        StringAssert.Contains(json, "\"name\":{\"order\":\"desc\",\"missing\":\"_last\"");
        StringAssert.Contains(json, "\"holonId\":{\"order\":\"asc\"");
        Assert.AreEqual(1, body.Result["from"]!.GetValue<int>());
        Assert.AreEqual(1, body.Result["size"]!.GetValue<int>());
        // Wildcard syntax in the operand is escaped so it matches literally.
        StringAssert.Contains(json, @"\\*x\\?");
    }

    [TestMethod]
    public void MetadataCompilesToTypedNestedEntries()
    {
        var query = Query(new[] { Guid.NewGuid() }).Where(h => CosmicQueryMetadata.Value<string>(h, "category") == "coffee");
        Assert.IsFalse(query.IsError, query.Message);
        var body = ElasticsearchCqlCompiler.CompileSearch(query.Result, ProviderType.ElasticsearchOASIS, new[] { Guid.NewGuid() });
        Assert.IsFalse(body.IsError, body.Message);
        var json = body.Result.ToJsonString();
        StringAssert.Contains(json, "\"nested\":{\"path\":\"cqlMeta\"");
        // category = 63617465676F7279.
        StringAssert.Contains(json, "\"term\":{\"cqlMeta.k\":\"63617465676F7279\"}");
        StringAssert.Contains(json, "\"term\":{\"cqlMeta.s\":\"coffee\"}");
    }

    [TestMethod]
    public void ReadinessCountFindsDocumentsWithoutContentFieldsOrWithUnindexedText()
    {
        var json = ElasticsearchCqlCompiler.CompileReadinessCount(new[] { Guid.NewGuid() }).ToJsonString();
        StringAssert.Contains(json, "\"cqlContentVersion\":" + ElasticsearchCqlCompiler.ContentVersion);
        StringAssert.Contains(json, "\"cqlTextTruncated\":true");
        StringAssert.Contains(json, "\"minimum_should_match\":1");
        Assert.IsTrue(ElasticsearchCqlCompiler.ExceedsIndexedText(new string('x', ElasticsearchCqlCompiler.MaximumIndexedTextLength + 1), null));
        Assert.IsFalse(ElasticsearchCqlCompiler.ExceedsIndexedText("short", null));
    }
}
