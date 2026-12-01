using Microsoft.VisualStudio.TestTools.UnitTesting;
using NextGenSoftware.OASIS.API.Core.Enums;
using NextGenSoftware.OASIS.API.Core.Holons;
using NextGenSoftware.OASIS.API.Core.Queries;
using NextGenSoftware.OASIS.Common;

namespace NextGenSoftware.OASIS.API.Providers.LitestreamOASIS.IntegrationTests;

/// <summary>Phase 2b: Litestream (SQLite) CQL breadth (comparisons, string operators, NOT, typed metadata, ordering)
/// on an owned in-process Litestream (SQLite) file. Every predicate and order is native SQL over the authorized catalogue.</summary>
[TestClass, DoNotParallelize]
public class LitestreamCqlBreadthNativeTests
{
    [TestMethod]
    public async Task ComparisonsStringOperatorsNotTypedMetadataAndOrderingAreNative()
    {
        // Litestream (SQLite) is embedded: the native engine runs in-process over a disposable owned file.
        var directory = Path.Combine(Path.GetTempPath(), "oasis-litestream-cql-breadth-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(directory);
        try
        {
        var provider = new LitestreamOASIS(Path.Combine(directory, "breadth.db"));
        var activated = await provider.ActivateProviderAsync();
        Assert.IsFalse(activated.IsError, activated.Message);

        var actor = Guid.NewGuid();
        var names = new[] { "Apple", "Banana", "Cherry", "apple", "Damson" };
        var ids = new Guid[names.Length];
        for (var index = 0; index < names.Length; index++)
        {
            var metadata = new Dictionary<string, object> { ["rank"] = (long)(index * 10), ["ripe"] = index % 2 == 0, ["tag"] = "t" + index };
            if (index == 4) metadata["rank"] = 2.5; // a double never matches a long path
            ids[index] = Guid.NewGuid();
            var saved = await provider.SaveHolonAsync(new Holon { Id = ids[index], Name = names[index],
                Description = index == 2 ? null! : "fruit " + index, MetaData = metadata, CreatedByAvatarId = actor, IsNewHolon = true }, saveChildren: false);
            Assert.IsFalse(saved.IsError, saved.Message);
        }

        CosmicQuery<Holon> Query() => CosmicQuery<Holon>.Create(CosmicQueryScope.Named(ProviderType.LitestreamOASIS).Result)
            .WithReadAccess(CosmicQueryReadAccess.AuthoritativeRecords(actor, ProviderType.LitestreamOASIS, ids).Result).Result;
        async Task<string[]> Run(OASISResult<CosmicQuery<Holon>> query)
        {
            Assert.IsFalse(query.IsError, query.Message);
            var planned = CosmicQueryPlanner.Plan(query.Result, ProviderType.LitestreamOASIS,
                new[] { new CosmicQueryTarget(ProviderType.LitestreamOASIS, provider.QueryCapabilities) });
            Assert.IsFalse(planned.IsError, planned.Message);
            var loaded = await provider.ExecuteCosmicQueryAsync(planned.Result);
            Assert.IsFalse(loaded.IsError, loaded.Message + loaded.Exception);
            return loaded.Result.Select(holon => holon.Name).ToArray();
        }
        async Task Set(OASISResult<CosmicQuery<Holon>> query, params string[] expected) { var actual = await Run(query); CollectionAssert.AreEquivalent(expected, actual, "Actual: " + string.Join(",", actual)); }
        async Task Ordered(OASISResult<CosmicQuery<Holon>> query, params string[] expected) { var actual = await Run(query); CollectionAssert.AreEqual(expected, actual, "Actual: " + string.Join(",", actual)); }

        await Set(Query().Where(h => h.Name != "Apple"), "Banana", "Cherry", "apple", "Damson");
        await Set(Query().Where(h => h.Name.StartsWith("Ap", StringComparison.Ordinal)), "Apple");
        await Set(Query().Where(h => h.Name.EndsWith("an", StringComparison.Ordinal)), Array.Empty<string>());
        await Set(Query().Where(h => h.Name.EndsWith("na", StringComparison.Ordinal)), "Banana");
        await Set(Query().Where(h => !(h.Name == "Apple" || h.Name == "Banana")), "Cherry", "apple", "Damson");
        await Set(Query().Where(h => h.Description != "fruit 0"), "Banana", "Cherry", "apple", "Damson");
        await Set(Query().Where(h => !h.Description.Contains("fruit")), "Cherry");
        await Set(Query().Where(h => CosmicQueryMetadata.Value<long>(h, "rank") >= 20), "Cherry", "apple");
        await Set(Query().Where(h => CosmicQueryMetadata.Value<long>(h, "rank") != 0), "Banana", "Cherry", "apple");
        await Set(Query().Where(h => CosmicQueryMetadata.Value<bool>(h, "ripe") == true), "Apple", "Cherry", "Damson");
        await Set(Query().Where(h => CosmicQueryMetadata.Value<string>(h, "tag").StartsWith("t1", StringComparison.Ordinal)), "Banana");
        var firstId = ids[0];
        await Set(Query().Where(h => h.Id != firstId), "Banana", "Cherry", "apple", "Damson");
        await Ordered(Query().OrderBy(h => h.Name), "Apple", "Banana", "Cherry", "Damson", "apple");
        await Ordered(Query().OrderByDescending(h => h.Name), "apple", "Damson", "Cherry", "Banana", "Apple");
        await Ordered(Query().OrderBy(h => h.Description).Result.ThenBy(h => h.Name), "Cherry", "Apple", "Banana", "apple", "Damson");
        await Ordered(Query().OrderBy(h => h.Name).Result.Skip(1).Result.Take(2), "Banana", "Cherry");
        await provider.DeActivateProviderAsync();
        }
        finally { Microsoft.Data.Sqlite.SqliteConnection.ClearAllPools(); if (Directory.Exists(directory)) Directory.Delete(directory, true); }
    }
}
