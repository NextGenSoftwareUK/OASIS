using Microsoft.VisualStudio.TestTools.UnitTesting;
using NextGenSoftware.OASIS.API.Core.Enums;
using NextGenSoftware.OASIS.API.Core.Holons;
using NextGenSoftware.OASIS.API.Core.Queries;
using NextGenSoftware.OASIS.Common;

namespace NextGenSoftware.OASIS.API.Providers.ZillizOASIS.IntegrationTests;

/// <summary>Zilliz CQL breadth on a real single-machine Zilliz (OASIS_DRUID_CQL_URL). Includes the typing traps the probe found:
/// numeric strings, doubles and string "true" must never match long and boolean predicates.</summary>
[TestClass, DoNotParallelize]
public class ZillizCqlBreadthNativeTests
{
    [TestMethod, TestCategory("CosmicNativeCql")]
    public async Task ComparisonsStringOperatorsNotTypedMetadataAndTypingTrapsAreNative()
    {
        var url = Environment.GetEnvironmentVariable("OASIS_ZILLIZ_NATIVE_ENDPOINT") ?? throw new InvalidOperationException("OASIS_ZILLIZ_NATIVE_ENDPOINT is required.");
        var token = Environment.GetEnvironmentVariable("OASIS_ZILLIZ_CI_TOKEN") ?? throw new InvalidOperationException("OASIS_ZILLIZ_CI_TOKEN is required.");
        var provider = new ZillizOASIS(url, token);
        var activated = await provider.ActivateProviderAsync();
        Assert.IsFalse(activated.IsError, activated.Message);
        var actor = Guid.NewGuid();
        Holon Make(string name, Dictionary<string, object> meta) => new() { Id = Guid.NewGuid(), Name = name, MetaData = meta, CreatedByAvatarId = actor, IsNewHolon = true };
        var apple = Make("Apple", new() { ["rank"] = 0L, ["ripe"] = true, ["tag"] = "t0", ["n10"] = "10" });
        var banana = Make("Banana", new() { ["rank"] = 10L, ["ripe"] = false, ["tag"] = "t1", ["n10"] = 10L });
        var lower = Make("apple", new() { ["rank"] = 10.5, ["ripe"] = "true", ["tag"] = "t3" });
        var odd = Make("Dam_son%", new());
        var decoy = Make("DamXson", new());
        var all = new[] { apple, banana, lower, odd, decoy };
        try
        {
            foreach (var holon in all)
                Assert.IsFalse((await provider.SaveHolonAsync(holon, saveChildren: false)).IsError);
            var ids = all.Select(h => h.Id).ToArray();
            CosmicQuery<Holon> Query() => CosmicQuery<Holon>.Create(CosmicQueryScope.Named(ProviderType.ZillizOASIS).Result)
                .WithReadAccess(CosmicQueryReadAccess.AuthoritativeRecords(actor, ProviderType.ZillizOASIS, ids).Result).Result;
            async Task<string[]> Run(OASISResult<CosmicQuery<Holon>> query)
            {
                Assert.IsFalse(query.IsError, query.Message);
                var plan = CosmicQueryPlanner.Plan(query.Result, ProviderType.ZillizOASIS, new[] { new CosmicQueryTarget(ProviderType.ZillizOASIS, provider.QueryCapabilities) });
                Assert.IsFalse(plan.IsError, plan.Message);
                var result = await provider.ExecuteCosmicQueryAsync(plan.Result);
                Assert.IsFalse(result.IsError, result.ErrorCode + " " + result.Message + result.Exception);
                return result.Result.Select(h => h.Name).ToArray();
            }
            async Task Set(OASISResult<CosmicQuery<Holon>> query, params string[] expected) { var actual = await Run(query); CollectionAssert.AreEquivalent(expected, actual, "Actual: " + string.Join(",", actual)); }
            await Set(Query().OrderBy(h => h.Name), "Apple", "Banana", "DamXson", "Dam_son%", "apple");
            await Set(Query().Where(h => h.Name == "Apple"), "Apple");
            await Set(Query().Where(h => h.Name != "Apple"), "Banana", "DamXson", "Dam_son%", "apple");
            await Set(Query().Where(h => h.Name.StartsWith("App", StringComparison.Ordinal)), "Apple");
            await Set(Query().Where(h => h.Name.EndsWith("ple", StringComparison.Ordinal)), "Apple", "apple");
            await Set(Query().Where(h => h.Name.Contains("nan", StringComparison.Ordinal)), "Banana");
            await Set(Query().Where(h => h.Name.StartsWith("Dam_", StringComparison.Ordinal)), "Dam_son%");
            Assert.IsTrue(CosmicQueryPlanner.Plan(Query().Where(h => h.Name.EndsWith("n%", StringComparison.Ordinal)).Result, ProviderType.ZillizOASIS, new[] { new CosmicQueryTarget(ProviderType.ZillizOASIS, provider.QueryCapabilities) }).IsError
                || (await provider.ExecuteCosmicQueryAsync(CosmicQueryPlanner.Plan(Query().Where(h => h.Name.EndsWith("n%", StringComparison.Ordinal)).Result, ProviderType.ZillizOASIS, new[] { new CosmicQueryTarget(ProviderType.ZillizOASIS, provider.QueryCapabilities) }).Result)).IsError,
                "A literal percent in a Milvus like pattern is refused, never guessed.");
            await Set(Query().Where(h => !(h.Name == "Apple" || h.Name == "Banana")), "DamXson", "Dam_son%", "apple");
            await Set(Query().Where(h => CosmicQueryMetadata.Value<string>(h, "tag") == "t1"), "Banana");
            await Set(Query().Where(h => CosmicQueryMetadata.Value<long>(h, "rank") == 10), "Banana");          // not the double 10.5
            Assert.IsTrue(CosmicQueryPlanner.Plan(Query().Where(h => CosmicQueryMetadata.Value<long>(h, "rank") >= 10).Result, ProviderType.ZillizOASIS, new[] { new CosmicQueryTarget(ProviderType.ZillizOASIS, provider.QueryCapabilities) }).IsError,
                "Milvus compares JSON ints and floats together, so long ranges must be refused.");
            await Set(Query().Where(h => CosmicQueryMetadata.Value<long>(h, "n10") == 10), "Banana");            // not the string "10"
            await Set(Query().Where(h => CosmicQueryMetadata.Value<string>(h, "n10") == "10"), "Apple");         // not the number 10
            await Set(Query().Where(h => CosmicQueryMetadata.Value<bool>(h, "ripe") == true), "Apple");          // not the string "true"
            await Set(Query().Where(h => CosmicQueryMetadata.Value<bool>(h, "ripe") == false), "Banana");
            await Set(Query().Where(h => CosmicQueryMetadata.Value<bool>(h, "ripe") != true), "Banana");
            var first = ids[0];
            await Set(Query().Where(h => h.Id != first), "Banana", "DamXson", "Dam_son%", "apple");
            CollectionAssert.AreEqual(new[] { "Banana" }, await Run(Query().OrderBy(h => h.Name).Result.Skip(1).Result.Take(1)));
            CollectionAssert.AreEqual(new[] { "apple", "Dam_son%", "DamXson", "Banana", "Apple" }, await Run(Query().OrderByDescending(h => h.Name)));
            // A deleted holon (tombstone row) disappears.
            Assert.IsFalse((await provider.DeleteHolonAsync(banana.Id)).IsError);
            await Set(Query().OrderBy(h => h.Name), "Apple", "DamXson", "Dam_son%", "apple");
        }
        finally
        {
            foreach (var holon in all) await provider.DeleteHolonSoftAsync(holon.Id, false);
        }
    }
}
