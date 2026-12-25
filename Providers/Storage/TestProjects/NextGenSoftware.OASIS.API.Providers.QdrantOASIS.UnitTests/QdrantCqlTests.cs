using Microsoft.VisualStudio.TestTools.UnitTesting;
using NextGenSoftware.OASIS.API.Core.Enums;
using NextGenSoftware.OASIS.API.Core.Holons;
using NextGenSoftware.OASIS.API.Core.Queries;
using NextGenSoftware.OASIS.API.Providers.QdrantOASIS;

namespace NextGenSoftware.OASIS.API.Providers.QdrantOASIS.UnitTests;

[TestClass]
public class QdrantCqlTests
{
    private static CosmicQuery<Holon> Query(Guid[] ids)
        => CosmicQuery<Holon>.Create(CosmicQueryScope.Named(ProviderType.QdrantOASIS).Result)
            .WithReadAccess(CosmicQueryReadAccess.AuthoritativeRecords(
                Guid.NewGuid(), ProviderType.QdrantOASIS, ids).Result).Result;

    [TestMethod]
    public void CapturedBusinessKeysCannotEscapeOrMutateAuthorityCatalogue()
    {
        var ids = new[] { Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid() };
        var expected = ids[0];
        var selected = new[] { ids[0], ids[2] };
        var query = Query(ids.Take(2).ToArray()).Where(h => selected.Contains(h.Id)).Result;
        selected[0] = Guid.NewGuid();
        ids[0] = Guid.NewGuid();

        var result = QdrantCqlCompiler.Compile(query, ProviderType.QdrantOASIS);
        Assert.IsFalse(result.IsError, result.Message);
        CollectionAssert.AreEqual(new[] { expected }, result.Result.ToArray());
        Assert.IsTrue(QdrantCqlCompiler.Compile(query, ProviderType.EthereumOASIS).IsError);
        Assert.AreEqual(0, QdrantCqlCompiler.Compile(Query(Array.Empty<Guid>()), ProviderType.QdrantOASIS).Result.Count);
    }

    [DataTestMethod]
    [DataRow("name")]
    [DataRow("metadata")]
    [DataRow("order")]
    [DataRow("graph")]
    [DataRow("bound")]
    public void UnsupportedShapesRejectInsteadOfScanningNativeRecords(string shape)
    {
        var query = Query(Enumerable.Range(0, shape == "bound" ? 101 : 3).Select(_ => Guid.NewGuid()).ToArray());
        query = shape switch
        {
            "name" => query.Where(h => h.Name == "coffee").Result,
            "metadata" => query.Where(h => CosmicQueryMetadata.Value<string>(h, "category") == "coffee").Result,
            "order" => query.OrderBy(h => h.Id).Result,
            "graph" => query.WithChildren(CosmicQueryGraphOptions.Create(maxChildDepth: 1).Result).Result,
            _ => query
        };

        var result = QdrantCqlCompiler.Compile(query, ProviderType.QdrantOASIS);
        Assert.IsTrue(result.IsError);
        Assert.IsNull(result.Result);
    }

    [TestMethod]
    public async Task AdapterRejectsUnsupportedQueryBeforeActivationAndHonoursPreCancellation()
    {
        var provider = new QdrantOASIS("http://127.0.0.1:1");
        var query = Query(new[] { Guid.NewGuid() });
        var plan = CosmicQueryPlanner.Plan(query, ProviderType.QdrantOASIS,
            new[] { new CosmicQueryTarget(ProviderType.QdrantOASIS, provider.QueryCapabilities) });
        Assert.IsFalse(plan.IsError, plan.Message);

        var inactive = await provider.ExecuteCosmicQueryAsync(plan.Result);
        Assert.AreEqual("CQL_PROVIDER_INACTIVE", inactive.ErrorCode);
        using var cancelled = new CancellationTokenSource();
        cancelled.Cancel();
        var stopped = await provider.ExecuteCosmicQueryAsync(plan.Result, cancellationToken: cancelled.Token);
        Assert.AreEqual("CQL_QUERY_CANCELLED", stopped.ErrorCode);
        Assert.IsFalse(provider.IsProviderActivated);
    }

    [TestMethod]
    public async Task DeactivationClearsPreviouslyActiveState()
    {
        var provider = new QdrantOASIS("http://127.0.0.1:1")
        { IsProviderActivated = true };

        var result = await provider.DeActivateProviderAsync();

        Assert.IsFalse(result.IsError);
        Assert.IsTrue(result.Result);
        Assert.IsFalse(provider.IsProviderActivated);
    }

    [TestMethod]
    public async Task MissingPlanAndInvalidBudgetsRejectWithoutConnection()
    {
        var provider = new QdrantOASIS("http://127.0.0.1:1");
        var missing = await provider.ExecuteCosmicQueryAsync<Holon>(null!);
        Assert.AreEqual("CQL_PLAN_TARGET_UNAVAILABLE", missing.ErrorCode);
        var plan = CosmicQueryPlanner.Plan(Query(new[] { Guid.NewGuid() }),
            ProviderType.QdrantOASIS,
            new[] { new CosmicQueryTarget(ProviderType.QdrantOASIS, provider.QueryCapabilities) });
        foreach (var budget in new[] { 0, -1, 10001 })
        {
            var result = await provider.ExecuteCosmicQueryAsync(plan.Result, budget);
            Assert.AreEqual("CQL_QUERY_LIMIT", result.ErrorCode);
            Assert.IsNull(result.Result);
        }
    }

    [TestMethod]
    public void ContentFieldsKeepTypedMetadataApart()
    {
        var payload = QdrantCqlCompiler.ContentPayload(
            "{\"name\":\"Tea\",\"metaData\":{\"colour\":\"green\",\"rank\":30,\"ripe\":true,\"weight\":1.5}}");
        Assert.AreEqual(QdrantCqlCompiler.ContentVersion, payload[QdrantCqlCompiler.VersionField]);
        Assert.AreEqual("Tea", payload[QdrantCqlCompiler.NameField]);
        Assert.IsNull(payload[QdrantCqlCompiler.DescriptionField]);
        var metadata = (Dictionary<string, object>)payload[QdrantCqlCompiler.MetadataField]!;
        Assert.AreEqual("green", ((Dictionary<string, object>)metadata["s"]).Values.Single());
        Assert.AreEqual(30L, ((Dictionary<string, object>)metadata["n"]).Values.Single());
        Assert.AreEqual(true, ((Dictionary<string, object>)metadata["b"]).Values.Single());
    }

    [TestMethod]
    public void ContentPredicatesCompileToOnePayloadFilter()
    {
        var ids = new[] { Guid.NewGuid() };
        var query = Query(ids).Where(h => h.Name != "Tea" && CosmicQueryMetadata.Value<long>(h, "rank") != 3).Result;
        var filter = QdrantCqlCompiler.CompileFilter(query, ProviderType.QdrantOASIS, ids);
        Assert.IsFalse(filter.IsError, filter.Message);
        var json = filter.Result.ToJsonString();
        StringAssert.Contains(json, "\"has_id\":[\"" + ids[0].ToString("D") + "\"]");
        StringAssert.Contains(json, "\"key\":\"is_deleted\",\"match\":{\"value\":false}");
        StringAssert.Contains(json, "{\"must_not\":[{\"key\":\"cql_name\",\"match\":{\"value\":\"Tea\"}}]}");
        // rank = 72616E6B; a number != needs a number to be present.
        StringAssert.Contains(json, "{\"is_empty\":{\"key\":\"cql_meta.n.m72616E6B\"}}");
        Assert.IsTrue(QdrantCqlCompiler.CompileFilter(query, ProviderType.EthereumOASIS, ids).IsError);
    }

    [TestMethod]
    public void TextMatchingOrderingAndRangesAreRefused()
    {
        var ids = new[] { Guid.NewGuid() };
        foreach (var query in new[]
        {
            Query(ids).Where(h => h.Name.Contains("ea", StringComparison.Ordinal)).Result,
            Query(ids).Where(h => h.Name.StartsWith("T", StringComparison.Ordinal)).Result,
            Query(ids).OrderBy(h => h.Name).Result,
            Query(ids).Where(h => CosmicQueryMetadata.Value<long>(h, "rank") > 3).Result
        })
            Assert.IsTrue(QdrantCqlCompiler.CompileFilter(query, ProviderType.QdrantOASIS, ids).IsError);
    }
}
