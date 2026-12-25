using Microsoft.VisualStudio.TestTools.UnitTesting;
using NextGenSoftware.OASIS.API.Core.Enums;
using NextGenSoftware.OASIS.API.Core.Holons;
using NextGenSoftware.OASIS.API.Core.Queries;
using NextGenSoftware.OASIS.API.Providers.SurrealDBOASIS;

namespace NextGenSoftware.OASIS.API.Providers.SurrealDBOASIS.UnitTests;

[TestClass]
public class SurrealDBCqlTests
{
    private static CosmicQuery<Holon> Query(Guid[] ids)
        => CosmicQuery<Holon>.Create(CosmicQueryScope.Named(ProviderType.SurrealDBOASIS).Result)
            .WithReadAccess(CosmicQueryReadAccess.AuthoritativeRecords(
                Guid.NewGuid(), ProviderType.SurrealDBOASIS, ids).Result).Result;

    [TestMethod]
    public void CapturedBusinessKeysCannotEscapeOrMutateAuthorityCatalogue()
    {
        var ids = new[] { Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid() };
        var expected = ids[0];
        var selected = new[] { ids[0], ids[2] };
        var query = Query(ids.Take(2).ToArray()).Where(h => selected.Contains(h.Id)).Result;
        selected[0] = Guid.NewGuid();
        ids[0] = Guid.NewGuid();

        var result = SurrealDbCqlCompiler.Compile(query, ProviderType.SurrealDBOASIS);
        Assert.IsFalse(result.IsError, result.Message);
        CollectionAssert.AreEqual(new[] { expected }, result.Result.ToArray());
        Assert.IsTrue(SurrealDbCqlCompiler.Compile(query, ProviderType.EthereumOASIS).IsError);
        Assert.AreEqual(0, SurrealDbCqlCompiler.Compile(Query(Array.Empty<Guid>()), ProviderType.SurrealDBOASIS).Result.Count);
    }

    [TestMethod]
    public void MetadataFieldsKeepOneNamePerTypeAndLeaveOutWhatNoComparisonCanMatch()
    {
        var fields = SurrealDbCqlCompiler.MetadataFields(
            "{\"MetaData\":{\"a\":\"xy\",\"n\":5,\"d\":1.5,\"b\":false,\"o\":{\"k\":2},\"l\":[1],\"z\":null}}");
        CollectionAssert.AreEquivalent(new[] { "s_61", "n_6E", "b_62", "n_6F_6B" }, fields.Keys.ToArray());
        Assert.AreEqual("xy", fields["s_61"]); Assert.AreEqual(5L, fields["n_6E"]); Assert.AreEqual(false, fields["b_62"]);
        Assert.AreEqual(0, SurrealDbCqlCompiler.MetadataFields("{}").Count);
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

        var result = SurrealDbCqlCompiler.Compile(query, ProviderType.SurrealDBOASIS);
        Assert.IsTrue(result.IsError);
        Assert.IsNull(result.Result);
    }

    [TestMethod]
    public async Task AdapterRejectsUnsupportedQueryBeforeActivationAndHonoursPreCancellation()
    {
        var provider = new SurrealDBOASIS("http://127.0.0.1:1", "test", "test");
        var query = Query(new[] { Guid.NewGuid() });
        var plan = CosmicQueryPlanner.Plan(query, ProviderType.SurrealDBOASIS,
            new[] { new CosmicQueryTarget(ProviderType.SurrealDBOASIS, provider.QueryCapabilities) });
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
        var provider = new SurrealDBOASIS("http://127.0.0.1:1", "test", "test")
        { IsProviderActivated = true };

        var result = await provider.DeActivateProviderAsync();

        Assert.IsFalse(result.IsError);
        Assert.IsTrue(result.Result);
        Assert.IsFalse(provider.IsProviderActivated);
    }

    [TestMethod]
    public async Task FailedActivationCannotLeaveStaleActiveState()
    {
        var provider = new SurrealDBOASIS("invalid://not-a-supported-endpoint", "test", "test")
        { IsProviderActivated = true };

        var result = await provider.ActivateProviderAsync();

        Assert.IsTrue(result.IsError);
        Assert.IsFalse(provider.IsProviderActivated);
    }

    [TestMethod]
    public async Task MissingPlanAndInvalidBudgetsRejectWithoutConnection()
    {
        var provider = new SurrealDBOASIS("http://127.0.0.1:1", "test", "test");
        var missing = await provider.ExecuteCosmicQueryAsync<Holon>(null!);
        Assert.AreEqual("CQL_PLAN_TARGET_UNAVAILABLE", missing.ErrorCode);
        var plan = CosmicQueryPlanner.Plan(Query(new[] { Guid.NewGuid() }),
            ProviderType.SurrealDBOASIS,
            new[] { new CosmicQueryTarget(ProviderType.SurrealDBOASIS, provider.QueryCapabilities) });
        foreach (var budget in new[] { 0, -1, 10001 })
        {
            var result = await provider.ExecuteCosmicQueryAsync(plan.Result, budget);
            Assert.AreEqual("CQL_QUERY_LIMIT", result.ErrorCode);
            Assert.IsNull(result.Result);
        }
    }
}
