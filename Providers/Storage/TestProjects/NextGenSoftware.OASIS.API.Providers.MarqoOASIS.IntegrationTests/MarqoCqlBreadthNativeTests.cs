using Microsoft.VisualStudio.TestTools.UnitTesting;
using NextGenSoftware.OASIS.API.Core.Enums;
using NextGenSoftware.OASIS.API.Core.Holons;
using NextGenSoftware.OASIS.API.Core.Queries;
using NextGenSoftware.OASIS.Common;

namespace NextGenSoftware.OASIS.API.Providers.MarqoOASIS.IntegrationTests;

/// <summary>Marqo CQL breadth on a real single-machine Marqo (OASIS_MARQO_URL). Includes the typing traps the probe found:
/// numeric strings, doubles and string "true" must never match long and boolean predicates.</summary>
[TestClass, DoNotParallelize]
public class MarqoCqlBreadthNativeTests
{
    [TestMethod, TestCategory("CosmicNativeCql")]
    public async Task ComparisonsStringOperatorsNotTypedMetadataAndTypingTrapsAreNative()
    {
        var url = Environment.GetEnvironmentVariable("OASIS_MARQO_URL") ?? throw new InvalidOperationException("OASIS_MARQO_URL is required.");
        var provider = new MarqoOASIS(url, "cql-breadth-" + Guid.NewGuid().ToString("N")[..8]);
        var activated = await provider.ActivateProviderAsync();
        Assert.IsFalse(activated.IsError, activated.Message);
        var actor = Guid.NewGuid();
        Holon Make(string name, Dictionary<string, object> meta) => new() { Id = Guid.NewGuid(), Name = name, MetaData = meta, CreatedByAvatarId = actor, IsNewHolon = true };
        var apple = Make("Apple", new() { ["rank"] = 0L, ["ripe"] = true, ["tag"] = "t0", ["n10"] = "10" });
        var banana = Make("Banana", new() { ["rank"] = 10L, ["ripe"] = false, ["tag"] = "t1", ["n10"] = 10L });
        var lower = Make("apple", new() { ["rank"] = 10.5, ["ripe"] = "true", ["tag"] = "t3" });
        var odd = Make("Dam_son%", new());
        var all = new[] { apple, banana, lower, odd };
        try
        {
            foreach (var holon in all)
                Assert.IsFalse((await provider.SaveHolonAsync(holon, saveChildren: false)).IsError);
            var ids = all.Select(h => h.Id).ToArray();
            CosmicQuery<Holon> Query() => CosmicQuery<Holon>.Create(CosmicQueryScope.Named(ProviderType.MarqoOASIS).Result)
                .WithReadAccess(CosmicQueryReadAccess.AuthoritativeRecords(actor, ProviderType.MarqoOASIS, ids).Result).Result;
            async Task<string[]> Run(OASISResult<CosmicQuery<Holon>> query)
            {
                Assert.IsFalse(query.IsError, query.Message);
                var plan = CosmicQueryPlanner.Plan(query.Result, ProviderType.MarqoOASIS, new[] { new CosmicQueryTarget(ProviderType.MarqoOASIS, provider.QueryCapabilities) });
                Assert.IsFalse(plan.IsError, plan.Message);
                var result = await provider.ExecuteCosmicQueryAsync(plan.Result);
                Assert.IsFalse(result.IsError, result.ErrorCode + " " + result.Message + result.Exception);
                return result.Result.Select(h => h.Name).ToArray();
            }
            async Task Set(OASISResult<CosmicQuery<Holon>> query, params string[] expected) { var actual = await Run(query); CollectionAssert.AreEquivalent(expected, actual, "Actual: " + string.Join(",", actual)); }
            await Set(Query().OrderBy(h => h.Name), "Apple", "Banana", "Dam_son%", "apple");
            await Set(Query().Where(h => h.Name == "Apple"), "Apple");
            await Set(Query().Where(h => h.Name != "Apple"), "Banana", "Dam_son%", "apple");
            await Set(Query().Where(h => h.Name.StartsWith("App", StringComparison.Ordinal)), "Apple");
            foreach (var refused in new[] { Query().Where(h => h.Name.EndsWith("ple", StringComparison.Ordinal)), Query().Where(h => h.Name.Contains("nan", StringComparison.Ordinal)) })
                Assert.IsTrue(refused.IsError || CosmicQueryPlanner.Plan(refused.Result, ProviderType.MarqoOASIS, new[] { new CosmicQueryTarget(ProviderType.MarqoOASIS, provider.QueryCapabilities) }).IsError);
            await Set(Query().Where(h => h.Name.StartsWith("Dam_", StringComparison.Ordinal)), "Dam_son%");
            await Set(Query().Where(h => h.Name == "Dam_son%"), "Dam_son%");
            await Set(Query().Where(h => !(h.Name == "Apple" || h.Name == "Banana")), "Dam_son%", "apple");
            await Set(Query().Where(h => CosmicQueryMetadata.Value<string>(h, "tag") == "t1"), "Banana");
            await Set(Query().Where(h => CosmicQueryMetadata.Value<long>(h, "rank") == 10), "Banana");          // not the double 10.5
            await Set(Query().Where(h => CosmicQueryMetadata.Value<long>(h, "rank") >= 10), "Banana");
            await Set(Query().Where(h => CosmicQueryMetadata.Value<long>(h, "n10") == 10), "Banana");            // not the string "10"
            await Set(Query().Where(h => CosmicQueryMetadata.Value<string>(h, "n10") == "10"), "Apple");         // not the number 10
            await Set(Query().Where(h => CosmicQueryMetadata.Value<bool>(h, "ripe") == true), "Apple");          // not the string "true"
            await Set(Query().Where(h => CosmicQueryMetadata.Value<bool>(h, "ripe") == false), "Banana");
            await Set(Query().Where(h => CosmicQueryMetadata.Value<bool>(h, "ripe") != true), "Banana", "Dam_son%", "apple");
            var first = ids[0];
            await Set(Query().Where(h => h.Id != first), "Banana", "Dam_son%", "apple");
            CollectionAssert.AreEqual(new[] { "Banana" }, await Run(Query().OrderBy(h => h.Name).Result.Skip(1).Result.Take(1)));
            CollectionAssert.AreEqual(new[] { "apple", "Dam_son%", "Banana", "Apple" }, await Run(Query().OrderByDescending(h => h.Name)));
            // A deleted holon (tombstone row) disappears.
            Assert.IsFalse((await provider.DeleteHolonAsync(banana.Id)).IsError);
            await Set(Query().OrderBy(h => h.Name), "Apple", "Dam_son%", "apple");
        }
        finally
        {
            foreach (var holon in all) await provider.DeleteHolonAsync(holon.Id);
        }
    }
}
