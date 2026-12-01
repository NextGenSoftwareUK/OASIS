using System.Linq.Expressions;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using NextGenSoftware.OASIS.API.Core.Holons;
using NextGenSoftware.OASIS.API.Core.Interfaces;
using NextGenSoftware.OASIS.API.Core.Queries;

namespace NextGenSoftware.OASIS.API.Providers.Neo4jOASIS.IntegrationTests;

public sealed partial class CqlV1Web4NativeTests
{
    [DataTestMethod]
    [DataRow("MongoDBOASIS")] [DataRow("SQLLiteDBOASIS")] [DataRow("Neo4jOASIS")]
    public Task GroupedComputedCountsUseRealNativeProvider(string providerName)
        => RunGroupedDistinctNativeFixture(providerName, false, nativeJourney: VerifyGroupedComputedCounts,
            nativeJourneySuffix: "-computed-group-counts-native.json");

    private static async Task<NativeFixtureJourneyProof> VerifyGroupedComputedCounts(IOASISStorageProvider provider,
        List<Guid> ownedIds, Dictionary<string, long> timings)
    {
        var inputs = new (string Name, object? Stock)[]
        {
            ("switch", "malformed unselected"), ("ordinary", 7), ("ordinary", null), ("ordinary", "malformed selected")
        };
        foreach (var input in inputs)
        {
            var id = Guid.NewGuid();
            ownedIds.Add(id);
            var metadata = new Dictionary<string, object>();
            if (input.Stock != null) metadata.Add("stock", input.Stock);
            var saved = await provider.SaveHolonAsync(new Holon
            {
                Id = id, Name = input.Name, IsActive = true, MetaData = metadata
            }, saveChildren: false);
            Assert.IsFalse(saved.IsError, saved.Message + saved.Exception);
        }

        var adapter = (ICosmicQueryGroupedStorageProvider)provider;
        var target = new CosmicGroupedTarget(adapter.QueryProviderType, adapter.QueryCapabilities, adapter.GroupedCapabilities);
        Expression<Func<Holon, int?>> inputSelector = h => h.Name == "switch" ? 7 : CosmicQueryMetadata.Value<int?>(h, "stock");

        async Task Run(string step, Guid[] ids, bool offPage)
        {
            var resultGroup = CosmicQuery<Holon>.Create().Where(h => ids.Contains(h.Id)).GroupBy(h => h.IsActive);
            Assert.IsFalse(resultGroup.IsError, resultGroup.Message);
            var group = resultGroup.Result;
            var present = CosmicGroupedBinding<Holon, bool>.CountValues(group, "Present", inputSelector);
            var unique = CosmicGroupedBinding<Holon, bool>.CountValues(group, "Unique", inputSelector, distinct: true);
            Assert.IsFalse(present.IsError, present.Message);
            Assert.IsFalse(unique.IsError, unique.Message);
            var selection = group.SelectColumns(new[] { present.Result, unique.Result });
            Assert.IsFalse(selection.IsError, selection.Message);
            var query = offPage ? selection.Take(0).Result : selection.Result;
            var plan = CosmicGroupedPlanner.Plan(query, adapter.QueryProviderType, new[] { target });
            Assert.IsFalse(plan.IsError, plan.Message);
            var watch = System.Diagnostics.Stopwatch.StartNew();
            var result = await CosmicGroupedExecutor.ExecuteAsync(plan.Result, new[] { (ICosmicQueryStorageProvider)adapter });
            timings.Add(step, watch.ElapsedMilliseconds);
            if (offPage)
            {
                Assert.IsTrue(result.IsError);
                Assert.AreEqual("CQL_DATA_INVALID", result.ErrorCode);
                return;
            }
            Assert.IsFalse(result.IsError, result.Message + result.Exception);
            var row = result.Result.Providers.Single().Rows.Single();
            Assert.AreEqual(2L, (long)row["Present"]);
            Assert.AreEqual(1L, (long)row["Unique"]);
        }

        await Run("computedCounts", ownedIds.Take(3).ToArray(), false);
        await Run("offPageMalformed", new[] { ownedIds[1], ownedIds[3] }, true);
        return new NativeFixtureJourneyProof(2, ownedIds.Count, new Dictionary<string, bool>
        {
            ["computedDistinctCountExact"] = true,
            ["nullInputExcludedFromParticipation"] = true,
            ["unselectedBranchNotEvaluated"] = true,
            ["malformedSelectedBranchRefusedOffPage"] = true
        });
    }
}
