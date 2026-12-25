using Microsoft.VisualStudio.TestTools.UnitTesting;
using NextGenSoftware.OASIS.API.Core.Enums;
using NextGenSoftware.OASIS.API.Core.Holons;
using NextGenSoftware.OASIS.API.Core.Queries;

namespace NextGenSoftware.OASIS.API.Providers.LanceDBOASIS.IntegrationTests;

[TestClass, DoNotParallelize]
public sealed class LanceDbCqlBreadthNativeTests
{
    // The real backend is mandatory: a missing variable fails the test instead of skipping it.
    [TestMethod]
    [TestCategory("CosmicNativeCql")]
    public async Task ContentPredicatesAreFilteredByTheRealEngine()
    {
        var target = Environment.GetEnvironmentVariable("COSMIC_LANCEDB_NATIVE_STORE")
            ?? throw new InvalidOperationException("COSMIC_LANCEDB_NATIVE_STORE is required.");
        using var provider = new LanceDBOASIS(Path.Combine(target, "breadth"));
        Assert.IsFalse((await provider.ActivateProviderAsync()).IsError);
        var owner = Guid.NewGuid();
        var a = new Holon { Id = Guid.NewGuid(), Name = "Alpha_%'", Description = "first", CreatedByAvatarId = owner,
            MetaData = new() { ["rank"] = -5L, ["open"] = true, ["shop"] = new Dictionary<string, object> { ["city"] = "York" } } };
        var b = new Holon { Id = Guid.NewGuid(), Name = "beta", Description = "Alpha", CreatedByAvatarId = owner,
            MetaData = new() { ["rank"] = 7L, ["open"] = false } };
        var c = new Holon { Id = Guid.NewGuid(), Name = "gamma", CreatedByAvatarId = owner,
            MetaData = new() { ["rank"] = "7" } };
        var ids = new[] { a.Id, b.Id, c.Id };
        foreach (var holon in new[] { a, b, c })
        {
            var saved = await provider.SaveHolonAsync(holon, saveChildren: false);
            Assert.IsFalse(saved.IsError, saved.Message);
        }

        CosmicQuery<Holon> Query() => CosmicQuery<Holon>.Create(CosmicQueryScope.Named(ProviderType.LanceDBOASIS).Result)
            .WithReadAccess(CosmicQueryReadAccess.AuthoritativeRecords(owner, ProviderType.LanceDBOASIS, ids).Result).Result;

        async Task Expect(CosmicQuery<Holon> query, params Holon[] expected)
        {
            var plan = CosmicQueryPlanner.Plan(query, ProviderType.LanceDBOASIS,
                new[] { new CosmicQueryTarget(ProviderType.LanceDBOASIS, provider.QueryCapabilities) });
            Assert.IsFalse(plan.IsError, plan.Message);
            var found = await provider.ExecuteCosmicQueryAsync(plan.Result);
            Assert.IsFalse(found.IsError, found.Message + found.Exception);
            CollectionAssert.AreEquivalent(expected.Select(h => h.Id).ToArray(), found.Result.Select(h => h.Id).ToArray());
        }

        await Expect(Query().Where(h => h.Name == "beta").Result, b);
        await Expect(Query().Where(h => h.Name == "Beta").Result);
        await Expect(Query().Where(h => h.Name != "beta").Result, a, c);
        await Expect(Query().Where(h => h.Name.Contains("_%'")).Result, a);
        await Expect(Query().Where(h => h.Name.StartsWith("Al", StringComparison.Ordinal)).Result, a);
        await Expect(Query().Where(h => h.Name.EndsWith("ta", StringComparison.Ordinal)).Result, b);
        await Expect(Query().Where(h => h.Name.Contains("first")).Result);
        await Expect(Query().Where(h => h.Description != "first").Result, b, c);
        await Expect(Query().Where(h => !h.Description.Contains("ph")).Result, a, c);
        await Expect(Query().Where(h => CosmicQueryMetadata.Value<long>(h, "rank") == -5L).Result, a);
        await Expect(Query().Where(h => CosmicQueryMetadata.Value<long>(h, "rank") != -5L).Result, b);
        await Expect(Query().Where(h => CosmicQueryMetadata.Value<long>(h, "rank") > -5L).Result, b);
        await Expect(Query().Where(h => CosmicQueryMetadata.Value<long>(h, "rank") >= -5L).Result, a, b);
        await Expect(Query().Where(h => CosmicQueryMetadata.Value<long>(h, "rank") < 7L).Result, a);
        await Expect(Query().Where(h => CosmicQueryMetadata.Value<long>(h, "rank") <= 7L).Result, a, b);
        await Expect(Query().Where(h => !(CosmicQueryMetadata.Value<long>(h, "rank") > 0L)).Result, a, c);
        await Expect(Query().Where(h => CosmicQueryMetadata.Value<bool>(h, "open") != true).Result, b);
        await Expect(Query().Where(h => CosmicQueryMetadata.Value<string>(h, "rank") == "7").Result, c);
        await Expect(Query().Where(h => CosmicQueryMetadata.Value<string>(h, "rank") != "7").Result, a, b);
        await Expect(Query().Where(h => h.Name == "gamma" || h.Id == a.Id).Result, a, c);

        // A re-save replaces the content row, and a delete removes it.
        b.Name = "delta";
        Assert.IsFalse((await provider.SaveHolonAsync(b, saveChildren: false)).IsError);
        await Expect(Query().Where(h => h.Name == "delta").Result, b);
        foreach (var id in ids) Assert.IsFalse((await provider.DeleteHolonAsync(id)).IsError);
        await Expect(Query().Where(h => h.Name != "delta").Result);
        Assert.IsFalse((await provider.DeActivateProviderAsync()).IsError);
    }
}
