using Microsoft.VisualStudio.TestTools.UnitTesting;
using NextGenSoftware.OASIS.API.Core.Holons;
using NextGenSoftware.OASIS.API.Core.Interfaces;
using NextGenSoftware.OASIS.API.Core.Queries;

namespace NextGenSoftware.OASIS.API.Providers.Neo4jOASIS.IntegrationTests;

public sealed partial class CqlV1Web4NativeTests
{
    [DataTestMethod]
    [DataRow("MongoDBOASIS")] [DataRow("SQLLiteDBOASIS")] [DataRow("Neo4jOASIS")]
    public Task GroupedComputedKeysUseRealNativeProvider(string providerName)
        => RunGroupedDistinctNativeFixture(providerName, false, nativeJourney: VerifyGroupedComputedKeys,
            nativeJourneySuffix: "-computed-group-keys-native.json");

    private static async Task<NativeFixtureJourneyProof> VerifyGroupedComputedKeys(IOASISStorageProvider provider,
        List<Guid> ownedIds, Dictionary<string, long> timings)
    {
        async Task<Guid> Save(string name, object? stock)
        {
            var id = Guid.NewGuid();
            ownedIds.Add(id);
            var metadata = new Dictionary<string, object>();
            if (stock != null) metadata.Add("stock", stock);
            var saved = await provider.SaveHolonAsync(new Holon
            {
                Id = id, Name = name, IsActive = true, MetaData = metadata
            }, saveChildren: false);
            Assert.IsFalse(saved.IsError, saved.Message + saved.Exception);
            return id;
        }

        var skipped = await Save("switch", "invalid unselected branch");
        var seven = await Save("ordinary", 7);
        var missing = await Save("ordinary", null);
        var malformed = await Save("ordinary", "invalid selected branch");
        var adapter = (ICosmicQueryGroupedStorageProvider)provider;
        var target = new CosmicGroupedTarget(adapter.QueryProviderType, adapter.QueryCapabilities, adapter.GroupedCapabilities);

        async Task Run(string step, Guid[] ids, bool offPage)
        {
            var group = CosmicQuery<Holon>.Create().Where(h => ids.Contains(h.Id)).GroupBy(h =>
                h.Name == "switch" ? 7 : CosmicQueryMetadata.Value<int?>(h, "stock"));
            Assert.IsFalse(group.IsError, group.Message);
            var selection = group.Select(g => new { g.Key, Count = g.LongCount() });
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
            var rows = result.Result.Providers.Single().Rows;
            Assert.AreEqual(2, rows.Count);
            Assert.AreEqual(2L, rows.Single(row => row.Key == 7).Count);
            Assert.AreEqual(1L, rows.Single(row => row.Key == null).Count);
        }

        await Run("computedIdentity", new[] { skipped, seven, missing }, false);
        await Run("offPageMalformed", new[] { seven, malformed }, true);
        return new NativeFixtureJourneyProof(2, ownedIds.Count, new Dictionary<string, bool>
        {
            ["computedAndDirectValuesGroupedTogether"] = true,
            ["nullKeyPreserved"] = true,
            ["unselectedBranchNotEvaluated"] = true,
            ["malformedSelectedBranchRefusedOffPage"] = true
        });
    }
}
