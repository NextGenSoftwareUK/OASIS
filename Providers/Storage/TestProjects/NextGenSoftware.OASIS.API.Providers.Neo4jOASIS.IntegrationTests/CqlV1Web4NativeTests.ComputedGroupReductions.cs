using Microsoft.VisualStudio.TestTools.UnitTesting;
using NextGenSoftware.OASIS.API.Core.Holons;
using NextGenSoftware.OASIS.API.Core.Interfaces;
using NextGenSoftware.OASIS.API.Core.Queries;

namespace NextGenSoftware.OASIS.API.Providers.Neo4jOASIS.IntegrationTests;

public sealed partial class CqlV1Web4NativeTests
{
    [DataTestMethod]
    [DataRow("MongoDBOASIS")] [DataRow("SQLLiteDBOASIS")] [DataRow("Neo4jOASIS")]
    public Task GroupedComputedReductionsUseRealNativeProvider(string providerName)
        => RunGroupedDistinctNativeFixture(providerName, false, nativeJourney: VerifyGroupedComputedReductions,
            nativeJourneySuffix: "-computed-group-reductions-native.json");

    private static async Task<NativeFixtureJourneyProof> VerifyGroupedComputedReductions(IOASISStorageProvider provider,
        List<Guid> ownedIds, Dictionary<string, long> timings)
    {
        var inputs = new (string Name, object? Stock)[]
        {
            ("switch", "malformed unselected"), ("ordinary", 3), ("ordinary", null), ("ordinary", "malformed selected")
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

        async Task Run(string step, Guid[] ids, bool offPage)
        {
            var group = CosmicQuery<Holon>.Create().Where(h => ids.Contains(h.Id)).GroupBy(h => h.IsActive);
            Assert.IsFalse(group.IsError, group.Message);
            var selection = group.Select(g => new
            {
                g.Key,
                Rows = g.LongCount(),
                Sum = g.Sum(h => h.Name == "switch" ? 7 : CosmicQueryMetadata.Value<int?>(h, "stock")),
                Mean = g.Average(h => h.Name == "switch" ? 7 : CosmicQueryMetadata.Value<int?>(h, "stock")),
                Min = g.Min(h => h.Name == "switch" ? 7 : CosmicQueryMetadata.Value<int?>(h, "stock")),
                Max = g.Max(h => h.Name == "switch" ? 7 : CosmicQueryMetadata.Value<int?>(h, "stock")),
            });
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
            Assert.IsTrue(row.Key);
            Assert.AreEqual(3L, row.Rows);
            Assert.AreEqual((int?)10, row.Sum);
            Assert.AreEqual((decimal?)5m, row.Mean);
            Assert.AreEqual((int?)3, row.Min);
            Assert.AreEqual((int?)7, row.Max);
        }

        await Run("computedReductions", ownedIds.Take(3).ToArray(), false);
        await Run("offPageMalformed", new[] { ownedIds[1], ownedIds[3] }, true);
        return new NativeFixtureJourneyProof(2, ownedIds.Count, new Dictionary<string, bool>
        {
            ["computedInt32ReductionsExact"] = true,
            ["nullInputExcludedFromParticipation"] = true,
            ["unselectedBranchNotEvaluated"] = true,
            ["malformedSelectedBranchRefusedOffPage"] = true
        });
    }
}
