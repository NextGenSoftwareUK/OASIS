using NextGenSoftware.OASIS.API.Core.Enums;
using NextGenSoftware.OASIS.API.Core.Holons;
using NextGenSoftware.OASIS.API.Core.Queries;
using NextGenSoftware.OASIS.Common;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using NextGenSoftware.OASIS.Providers.Shared.KeyValueStorage;

namespace NextGenSoftware.OASIS.API.Providers.TursoOASIS.UnitTests;

/// <summary>Real validation, planning and compilation paths of the Turso native CQL entry point. Nothing here
/// reaches a database: each case stops at the exact guard under test, before or after the real SQL compile.</summary>
[TestClass]
public class TursoNativeCqlTests
{
    private static readonly Guid Actor = Guid.NewGuid();
    private static readonly Guid Row = Guid.NewGuid();

    private static TursoOASIS Provider() => new("https://turso.invalid", "token");

    private static CosmicQuery<Holon> Query(ProviderType provider = ProviderType.TursoOASIS) =>
        CosmicQuery<Holon>.Create(CosmicQueryScope.Named(provider).Result)
            .WithReadAccess(CosmicQueryReadAccess.AuthoritativeRecords(Actor, provider, new[] { Row }).Result).Result;

    private static CosmicQueryPlan<Holon> Plan(TursoOASIS provider, OASISResult<CosmicQuery<Holon>> query, ProviderType target = ProviderType.TursoOASIS)
    {
        Assert.IsFalse(query.IsError, query.Message);
        var planned = CosmicQueryPlanner.Plan(query.Result, target,
            new[] { new CosmicQueryTarget(target, provider.QueryCapabilities) });
        Assert.IsFalse(planned.IsError, planned.Message);
        return planned.Result;
    }

    [TestMethod]
    public void ProviderReportsTursoAndTheSqliteDialectCapabilities()
    {
        var provider = Provider();
        Assert.AreEqual(ProviderType.TursoOASIS, provider.QueryProviderType);
        Assert.AreSame(SqliteDialectCqlCompiler.Capabilities, provider.QueryCapabilities);
    }

    [TestMethod]
    public async Task ANullPlanIsRejected()
    {
        var result = await Provider().ExecuteCosmicQueryAsync<Holon>(null!);
        Assert.IsTrue(result.IsError);
        Assert.AreEqual("CQL_PLAN_TARGET_UNAVAILABLE", result.ErrorCode);
    }

    [TestMethod]
    public async Task APlanTargetingAnotherProviderIsRejected()
    {
        var provider = Provider();
        var plan = Plan(provider, Query(ProviderType.SupabaseOASIS).Where(h => h.Name == "a"), ProviderType.SupabaseOASIS);
        var result = await provider.ExecuteCosmicQueryAsync(plan);
        Assert.AreEqual("CQL_PLAN_TARGET_UNAVAILABLE", result.ErrorCode);
    }

    [TestMethod]
    [DataRow(0)]
    [DataRow(-1)]
    [DataRow(10001)]
    public async Task AResultBudgetOutsideOneToTenThousandIsRejected(int budget)
    {
        var provider = Provider();
        var result = await provider.ExecuteCosmicQueryAsync(Plan(provider, Query().Where(h => h.Name == "a")), budget);
        Assert.AreEqual("CQL_QUERY_LIMIT", result.ErrorCode);
    }

    [TestMethod]
    public async Task AnInactiveProviderIsRejectedAfterTheStatementCompiles()
    {
        var provider = Provider();
        Assert.IsFalse(provider.IsProviderActivated);
        var firstId = Row;
        var queries = new[]
        {
            Query().Where(h => h.Name == "a"),
            Query().Where(h => h.Name != "a"),
            Query().Where(h => h.Name.StartsWith("Ap", StringComparison.Ordinal)),
            Query().Where(h => h.Name.EndsWith("na", StringComparison.Ordinal)),
            Query().Where(h => !(h.Name == "a" || h.Name == "b")),
            Query().Where(h => !h.Description.Contains("fruit")),
            Query().Where(h => CosmicQueryMetadata.Value<long>(h, "rank") >= 20),
            Query().Where(h => CosmicQueryMetadata.Value<bool>(h, "ripe") == true),
            Query().Where(h => CosmicQueryMetadata.Value<string>(h, "tag").StartsWith("t1", StringComparison.Ordinal)),
            Query().Where(h => h.Id != firstId),
            Query().OrderBy(h => h.Name),
            Query().OrderByDescending(h => h.Name),
            Query().OrderBy(h => h.Description).Result.ThenBy(h => h.Name),
            Query().OrderBy(h => h.Name).Result.Skip(1).Result.Take(2),
        };
        foreach (var query in queries)
        {
            var result = await provider.ExecuteCosmicQueryAsync(Plan(provider, query));
            Assert.IsTrue(result.IsError);
            Assert.AreEqual("CQL_PROVIDER_INACTIVE", result.ErrorCode, result.Message);
        }
    }

    [TestMethod]
    public async Task AnUnreachableEngineFailsWithoutPublishingRows()
    {
        var provider = Provider();
        typeof(TursoOASIS).GetProperty("IsProviderActivated")!.SetValue(provider, true);
        var result = await provider.ExecuteCosmicQueryAsync(Plan(provider, Query().Where(h => h.Name == "a")));
        Assert.IsTrue(result.IsError);
        Assert.AreEqual("CQL_QUERY_FAILED", result.ErrorCode);
        Assert.IsNotNull(result.Exception);
    }

    [TestMethod]
    public async Task ACancelledTokenAgainstAnActiveProviderReportsCancellation()
    {
        var provider = Provider();
        typeof(TursoOASIS).GetProperty("IsProviderActivated")!.SetValue(provider, true);
        using var cancelled = new CancellationTokenSource();
        cancelled.Cancel();
        var result = await provider.ExecuteCosmicQueryAsync(Plan(provider, Query().Where(h => h.Name == "a")), 100, cancelled.Token);
        Assert.IsTrue(result.IsError);
        Assert.AreEqual("CQL_QUERY_CANCELLED", result.ErrorCode);
    }
}
