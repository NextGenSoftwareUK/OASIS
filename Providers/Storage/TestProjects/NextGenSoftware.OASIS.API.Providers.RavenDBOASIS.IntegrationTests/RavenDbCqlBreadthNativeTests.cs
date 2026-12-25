using Microsoft.VisualStudio.TestTools.UnitTesting;
using NextGenSoftware.OASIS.API.Core.Enums;
using NextGenSoftware.OASIS.API.Core.Holons;
using NextGenSoftware.OASIS.API.Core.Queries;
using NextGenSoftware.OASIS.Common;

namespace NextGenSoftware.OASIS.API.Providers.RavenDBOASIS.IntegrationTests;

/// <summary>Phase 2b: RavenDB CQL content queries (exact equality, NOT, exact prefix/suffix, identity paging) run as one
/// native RQL query with non-stale waits. Contains, Name ordering and metadata must be refused, not emulated.</summary>
[TestClass, DoNotParallelize]
public class RavenDbCqlBreadthNativeTests
{
    [TestMethod]
    public async Task ExactContentQueriesAreNativeAndUnsupportedShapesRefuse()
    {
        var url = Environment.GetEnvironmentVariable("OASIS_RAVENDB_CQL_BREADTH_URL");
        if (string.IsNullOrEmpty(url)) Assert.Inconclusive("Disposable CI RavenDB required.");
        var provider = new RavenDBOASIS(new[] { url }, "oasis_cql_breadth");
        var activated = await provider.ActivateProviderAsync();
        Assert.IsFalse(activated.IsError, activated.Message);

        var actor = Guid.NewGuid();
        var names = new[] { "Apple", "Banana", "Cherry", "apple", "Damson" };
        var ids = new Guid[names.Length];
        for (var index = 0; index < names.Length; index++)
        {
            ids[index] = Guid.NewGuid();
            var saved = await provider.SaveHolonAsync(new Holon { Id = ids[index], Name = names[index],
                Description = index == 2 ? null! : "fruit " + index, CreatedByAvatarId = actor, IsNewHolon = true,
                // Damson has no metadata; Cherry stores rank and ripe as text, which must not match typed comparisons.
                MetaData = index == 4 ? new() : new() { ["colour"] = new[] { "green", "yellow", "red", "Green" }[index],
                    ["rank"] = index == 2 ? "30" : (object)(long)(index * 10), ["ripe"] = index == 2 ? "true" : (object)(index % 2 == 0) } }, saveChildren: false);
            Assert.IsFalse(saved.IsError, saved.Message);
        }

        CosmicQuery<Holon> Query() => CosmicQuery<Holon>.Create(CosmicQueryScope.Named(ProviderType.RavenDBOASIS).Result)
            .WithReadAccess(CosmicQueryReadAccess.AuthoritativeRecords(actor, ProviderType.RavenDBOASIS, ids).Result).Result;
        async Task<string[]> Run(OASISResult<CosmicQuery<Holon>> query)
        {
            Assert.IsFalse(query.IsError, query.Message);
            var planned = CosmicQueryPlanner.Plan(query.Result, ProviderType.RavenDBOASIS,
                new[] { new CosmicQueryTarget(ProviderType.RavenDBOASIS, provider.QueryCapabilities) });
            Assert.IsFalse(planned.IsError, planned.Message);
            var loaded = await provider.ExecuteCosmicQueryAsync(planned.Result);
            Assert.IsFalse(loaded.IsError, loaded.ErrorCode + " " + loaded.Message + loaded.Exception);
            return loaded.Result.Select(holon => holon.Name).ToArray();
        }
        async Task Set(OASISResult<CosmicQuery<Holon>> query, params string[] expected) { var actual = await Run(query); CollectionAssert.AreEquivalent(expected, actual, "Actual: " + string.Join(",", actual)); }

        await Set(Query().Where(h => h.Name == "Apple"), "Apple");
        await Set(Query().Where(h => h.Name != "Apple"), "Banana", "Cherry", "apple", "Damson");
        await Set(Query().Where(h => h.Name.StartsWith("Ap", StringComparison.Ordinal)), "Apple");
        await Set(Query().Where(h => h.Name.EndsWith("na", StringComparison.Ordinal)), "Banana");
        await Set(Query().Where(h => !(h.Name == "Apple" || h.Name == "Banana")), "Cherry", "apple", "Damson");
        await Set(Query().Where(h => h.Description != "fruit 0"), "Banana", "Cherry", "apple", "Damson");
        var firstId = ids[0];
        await Set(Query().Where(h => h.Id != firstId), "Banana", "Cherry", "apple", "Damson");
        var byId = names.Zip(ids).OrderBy(pair => pair.Second.ToString("D"), StringComparer.Ordinal).Select(pair => pair.First).ToArray();
        CollectionAssert.AreEqual(new[] { byId[1], byId[2] }, await Run(Query().Skip(1).Result.Take(2)));
        await Set(Query().Where(h => CosmicQueryMetadata.Value<string>(h, "colour") == "green"), "Apple");
        await Set(Query().Where(h => CosmicQueryMetadata.Value<string>(h, "colour") != "green"), "Banana", "Cherry", "apple", "Damson");
        await Set(Query().Where(h => CosmicQueryMetadata.Value<string>(h, "colour").StartsWith("G", StringComparison.Ordinal)), "apple");
        await Set(Query().Where(h => CosmicQueryMetadata.Value<string>(h, "colour").EndsWith("low", StringComparison.Ordinal)), "Banana");
        await Set(Query().Where(h => CosmicQueryMetadata.Value<long>(h, "rank") == 10), "Banana");
        await Set(Query().Where(h => CosmicQueryMetadata.Value<long>(h, "rank") != 10), "Apple", "apple");
        await Set(Query().Where(h => CosmicQueryMetadata.Value<long>(h, "rank") > 10), "apple");
        await Set(Query().Where(h => CosmicQueryMetadata.Value<long>(h, "rank") >= 10), "Banana", "apple");
        await Set(Query().Where(h => CosmicQueryMetadata.Value<long>(h, "rank") < 10), "Apple");
        await Set(Query().Where(h => CosmicQueryMetadata.Value<long>(h, "rank") <= 10), "Apple", "Banana");
        await Set(Query().Where(h => CosmicQueryMetadata.Value<bool>(h, "ripe") == true), "Apple");
        await Set(Query().Where(h => CosmicQueryMetadata.Value<bool>(h, "ripe") != true), "Banana", "apple");
        foreach (var refused in new[] { Query().OrderBy(h => h.Name), Query().Where(h => h.Name.Contains("pp", StringComparison.Ordinal)) })
        {
            Assert.IsFalse(refused.IsError, refused.Message);
            Assert.IsTrue(CosmicQueryPlanner.Plan(refused.Result, ProviderType.RavenDBOASIS,
                new[] { new CosmicQueryTarget(ProviderType.RavenDBOASIS, provider.QueryCapabilities) }).IsError, "Must be refused, not emulated.");
        }
    }
}
