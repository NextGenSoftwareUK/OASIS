using Microsoft.VisualStudio.TestTools.UnitTesting;
using NextGenSoftware.OASIS.API.Core.Enums;
using NextGenSoftware.OASIS.API.Core.Holons;
using NextGenSoftware.OASIS.API.Core.Queries;
using NextGenSoftware.OASIS.Common;

namespace NextGenSoftware.OASIS.API.Providers.PouchDBOASIS.IntegrationTests;

/// <summary>Phase 2b: PouchDB CQL breadth (equality, string operators, NOT, typed metadata, identity paging)
/// on a disposable CI PouchDB. Every predicate is one native Mango selector over the authorized catalogue;
/// field ordering is refused because Mango drops documents that lack an indexed sort field.</summary>
[TestClass, DoNotParallelize]
public class PouchDbCqlBreadthNativeTests
{
    [TestMethod]
    public async Task ComparisonsStringOperatorsNotTypedMetadataAndOrderingAreNative()
    {
        var url = Environment.GetEnvironmentVariable("OASIS_POUCHDB_CQL_BREADTH_URL");
        var password = Environment.GetEnvironmentVariable("OASIS_POUCHDB_CQL_BREADTH_PASSWORD");
        if (string.IsNullOrEmpty(url) || string.IsNullOrEmpty(password)) Assert.Inconclusive("Disposable CI PouchDB required.");
        var provider = new PouchDBOASIS(url, "admin", password);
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

        CosmicQuery<Holon> Query() => CosmicQuery<Holon>.Create(CosmicQueryScope.Named(ProviderType.PouchDBOASIS).Result)
            .WithReadAccess(CosmicQueryReadAccess.AuthoritativeRecords(actor, ProviderType.PouchDBOASIS, ids).Result).Result;
        async Task<string[]> Run(OASISResult<CosmicQuery<Holon>> query)
        {
            Assert.IsFalse(query.IsError, query.Message);
            var planned = CosmicQueryPlanner.Plan(query.Result, ProviderType.PouchDBOASIS,
                new[] { new CosmicQueryTarget(ProviderType.PouchDBOASIS, provider.QueryCapabilities) });
            Assert.IsFalse(planned.IsError, planned.Message);
            var loaded = await provider.ExecuteCosmicQueryAsync(planned.Result);
            Assert.IsFalse(loaded.IsError, loaded.Message + loaded.Exception);
            return loaded.Result.Select(holon => holon.Name).ToArray();
        }
        async Task Set(OASISResult<CosmicQuery<Holon>> query, params string[] expected) { var actual = await Run(query); CollectionAssert.AreEquivalent(expected, actual, "Actual: " + string.Join(",", actual)); }
        async Task Ordered(OASISResult<CosmicQuery<Holon>> query, params string[] expected) { var actual = await Run(query); CollectionAssert.AreEqual(expected, actual, "Actual: " + string.Join(",", actual)); }

        await Set(Query().Where(h => true), "Apple", "Banana", "Cherry", "apple", "Damson");
        await Set(Query().Where(h => h.Name == "Cherry"), "Cherry");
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
        var ordered = Query().OrderBy(h => h.Name);
        Assert.IsFalse(ordered.IsError, ordered.Message);
        var refused = CosmicQueryPlanner.Plan(ordered.Result, ProviderType.PouchDBOASIS,
            new[] { new CosmicQueryTarget(ProviderType.PouchDBOASIS, provider.QueryCapabilities) });
        Assert.IsTrue(refused.IsError, "Field ordering must be refused, not evaluated in memory.");
        var byId = names.Zip(ids).OrderBy(pair => pair.Second.ToString("D"), StringComparer.Ordinal).Select(pair => pair.First).ToArray();
        await Ordered(Query().Skip(1).Result.Take(2), byId[1], byId[2]);
    }
}
