using System.Text.Json;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using NextGenSoftware.OASIS.API.Core.Enums;
using NextGenSoftware.OASIS.API.Core.Holons;
using NextGenSoftware.OASIS.API.Core.Queries;
using NextGenSoftware.OASIS.Common;

namespace NextGenSoftware.OASIS.API.Providers.SupabaseOASIS.IntegrationTests;

/// <summary>Phase 2b: Supabase CQL breadth through PostgREST. Two phases around the additive migration:
/// rows written on the UNMIGRATED table must stay readable, then queryable natively after
/// Migrations/001_cql_breadth.sql is applied to the table that already holds them.</summary>
[TestClass, DoNotParallelize]
public class SupabaseCqlBreadthNativeTests
{
    private static string Env(string name) => Environment.GetEnvironmentVariable(name) ?? "";

    private static SupabaseOASIS Create(HttpClient http) =>
        new(Env("OASIS_SUPABASE_CQL_BREADTH_URL"), File.ReadAllText(Env("OASIS_SUPABASE_CQL_BREADTH_TOKEN_FILE")).Trim(), http, restApiPath: "");

    private static string StatePath => Env("OASIS_SUPABASE_CQL_BREADTH_STATE");

    private static CosmicQuery<Holon> Query(Guid actor, Guid[] ids) =>
        CosmicQuery<Holon>.Create(CosmicQueryScope.Named(ProviderType.SupabaseOASIS).Result)
            .WithReadAccess(CosmicQueryReadAccess.AuthoritativeRecords(actor, ProviderType.SupabaseOASIS, ids).Result).Result;

    private static async Task<string[]> Run(SupabaseOASIS provider, OASISResult<CosmicQuery<Holon>> query)
    {
        Assert.IsFalse(query.IsError, query.Message);
        var planned = CosmicQueryPlanner.Plan(query.Result, ProviderType.SupabaseOASIS,
            new[] { new CosmicQueryTarget(ProviderType.SupabaseOASIS, provider.QueryCapabilities) });
        Assert.IsFalse(planned.IsError, planned.Message);
        var loaded = await provider.ExecuteCosmicQueryAsync(planned.Result);
        Assert.IsFalse(loaded.IsError, loaded.Message + loaded.Exception);
        return loaded.Result.Select(holon => holon.Name).ToArray();
    }

    [TestMethod]
    public async Task Phase1_RowsWrittenBeforeTheMigrationAreSavedAndIdentityOnly()
    {
        if (string.IsNullOrEmpty(StatePath)) Assert.Inconclusive("Disposable CI PostgREST required.");
        using var http = new HttpClient { Timeout = TimeSpan.FromSeconds(30) };
        var provider = Create(http);
        var activated = await provider.ActivateProviderAsync();
        Assert.IsFalse(activated.IsError, activated.Message + activated.Exception);
        Assert.IsFalse(provider.QueryCapabilities.CanonicalFields.Any(field => field.Name == "Name"),
            "An unmigrated table must stay identity-only.");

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
            Assert.IsFalse(saved.IsError, saved.Message + saved.Exception);
        }
        var everything = await Run(provider, new OASISResult<CosmicQuery<Holon>>(Query(actor, ids)));
        CollectionAssert.AreEquivalent(names, everything, "Rows written before the migration must read back by identity.");
        await File.WriteAllTextAsync(StatePath, JsonSerializer.Serialize(new { actor, ids }));
    }

    [TestMethod]
    public async Task Phase2_AfterTheMigrationOldRowsAnswerComparisonsStringOperatorsNotMetadataAndOrdering()
    {
        if (string.IsNullOrEmpty(StatePath) || !File.Exists(StatePath)) Assert.Inconclusive("Run phase 1 first.");
        using var state = JsonDocument.Parse(await File.ReadAllTextAsync(StatePath));
        var actor = state.RootElement.GetProperty("actor").GetGuid();
        var ids = state.RootElement.GetProperty("ids").EnumerateArray().Select(v => v.GetGuid()).ToArray();
        using var http = new HttpClient { Timeout = TimeSpan.FromSeconds(30) };
        var provider = Create(http);
        var activated = await provider.ActivateProviderAsync();
        Assert.IsFalse(activated.IsError, activated.Message + activated.Exception);
        Assert.IsTrue(provider.QueryCapabilities.CanonicalFields.Any(field => field.Name == "Name"),
            "The migrated table must advertise breadth.");

        CosmicQuery<Holon> Q() => Query(actor, ids);
        async Task Set(OASISResult<CosmicQuery<Holon>> query, params string[] expected) { var actual = await Run(provider, query); CollectionAssert.AreEquivalent(expected, actual, "Actual: " + string.Join(",", actual)); }
        async Task Ordered(OASISResult<CosmicQuery<Holon>> query, params string[] expected) { var actual = await Run(provider, query); CollectionAssert.AreEqual(expected, actual, "Actual: " + string.Join(",", actual)); }

        await Set(Q().Where(h => h.Name != "Apple"), "Banana", "Cherry", "apple", "Damson");
        await Set(Q().Where(h => h.Name.StartsWith("Ap", StringComparison.Ordinal)), "Apple");
        await Set(Q().Where(h => h.Name.EndsWith("an", StringComparison.Ordinal)), Array.Empty<string>());
        await Set(Q().Where(h => h.Name.EndsWith("na", StringComparison.Ordinal)), "Banana");
        await Set(Q().Where(h => h.Name.Contains("pp")), "Apple", "apple");
        await Set(Q().Where(h => !(h.Name == "Apple" || h.Name == "Banana")), "Cherry", "apple", "Damson");
        await Set(Q().Where(h => !h.Name.StartsWith("A", StringComparison.Ordinal)), "Banana", "Cherry", "apple", "Damson");
        await Set(Q().Where(h => h.Description != "fruit 0"), "Banana", "Cherry", "apple", "Damson");
        await Set(Q().Where(h => !h.Description.Contains("fruit")), "Cherry");
        await Set(Q().Where(h => CosmicQueryMetadata.Value<long>(h, "rank") == 20), "Cherry");
        await Set(Q().Where(h => !(CosmicQueryMetadata.Value<long>(h, "rank") == 20)), "Apple", "Banana", "apple", "Damson");
        await Set(Q().Where(h => CosmicQueryMetadata.Value<bool>(h, "ripe") == true), "Apple", "Cherry", "Damson");
        await Set(Q().Where(h => CosmicQueryMetadata.Value<bool>(h, "ripe") != true), "Banana", "apple");
        await Set(Q().Where(h => CosmicQueryMetadata.Value<string>(h, "tag") == "t1"), "Banana");
        var firstId = ids[0];
        await Set(Q().Where(h => h.Id != firstId), "Banana", "Cherry", "apple", "Damson");
        await Ordered(Q().OrderBy(h => h.Name), "Apple", "Banana", "Cherry", "Damson", "apple");
        await Ordered(Q().OrderByDescending(h => h.Name), "apple", "Damson", "Cherry", "Banana", "Apple");
        await Ordered(Q().OrderBy(h => h.Description).Result.ThenBy(h => h.Name), "Cherry", "Apple", "Banana", "apple", "Damson");
        await Ordered(Q().OrderBy(h => h.Name).Result.Skip(1).Result.Take(2), "Banana", "Cherry");

        // Writes keep working after the migration (generated columns are never written) and are queryable at once.
        var added = Guid.NewGuid();
        var saved = await provider.SaveHolonAsync(new Holon { Id = added, Name = "Elder", CreatedByAvatarId = actor, IsNewHolon = true }, saveChildren: false);
        Assert.IsFalse(saved.IsError, saved.Message + saved.Exception);
        await Set(Query(actor, ids.Append(added).ToArray()).Where(h => h.Name.StartsWith("El", StringComparison.Ordinal)), "Elder");
        var renamed = await provider.SaveHolonAsync(new Holon { Id = added, Name = "Elderberry", CreatedByAvatarId = actor, IsNewHolon = false }, saveChildren: false);
        Assert.IsFalse(renamed.IsError, renamed.Message + renamed.Exception);
        await Set(Query(actor, ids.Append(added).ToArray()).Where(h => h.Name == "Elderberry"), "Elderberry");

        // Operators PostgREST cannot evaluate exactly are refused, never emulated in managed code.
        var refused = CosmicQueryPlanner.Plan(Q().Where(h => CosmicQueryMetadata.Value<long>(h, "rank") >= 20).Result,
            ProviderType.SupabaseOASIS, new[] { new CosmicQueryTarget(ProviderType.SupabaseOASIS, provider.QueryCapabilities) });
        Assert.IsTrue(refused.IsError);
    }
}
