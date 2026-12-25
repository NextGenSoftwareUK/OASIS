using System.Text;
using System.Text.Json;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using NextGenSoftware.OASIS.API.Core.Enums;
using NextGenSoftware.OASIS.API.Core.Holons;
using NextGenSoftware.OASIS.API.Core.Interfaces;
using NextGenSoftware.OASIS.API.Core.Queries;
using NextGenSoftware.OASIS.Common;

namespace NextGenSoftware.OASIS.API.Providers.QdrantOASIS.IntegrationTests;

/// <summary>Phase 2b: Qdrant CQL content queries (equality, NOT/AND/OR, typed metadata, paging) run as one native
/// payload filter on a disposable CI node. Points written before the content fields are refused for content queries
/// but still served by identity reads. The class name keeps it in the CqlNativeTests family, which the generic
/// provider job excludes.</summary>
[TestClass, DoNotParallelize]
public class QdrantBreadthCqlNativeTests
{
    [TestMethod]
    public async Task ContentQueriesAreNativeAndLegacyPointsAreRefusedNotMissed()
    {
        var host = Environment.GetEnvironmentVariable("OASIS_QDRANT_CQL_BREADTH_URL")
            ?? throw new InvalidOperationException("Disposable CI Qdrant required in OASIS_QDRANT_CQL_BREADTH_URL.");
        var provider = new QdrantOASIS(host);
        var activated = await provider.ActivateProviderAsync();
        Assert.IsFalse(activated.IsError, activated.Message);

        var actor = Guid.NewGuid();
        var names = new[] { "Apple", "Banana", "Cherry", "apple", "Damson" };
        var ids = new Guid[names.Length];
        for (var index = 0; index < names.Length; index++)
        {
            ids[index] = Guid.NewGuid();
            var saved = await provider.SaveHolonAsync(new Holon { Id = ids[index], Name = names[index],
                Description = index == 2 ? null! : "fruit*" + index, CreatedByAvatarId = actor, IsNewHolon = true,
                // Damson has no metadata; Cherry stores rank and ripe as text, which must not match typed comparisons.
                MetaData = index == 4 ? new() : new() { ["colour"] = new[] { "green", "yellow", "red", "Green" }[index],
                    ["rank"] = index == 2 ? "30" : (object)(long)(index * 10), ["ripe"] = index == 2 ? "true" : (object)(index % 2 == 0) } }, saveChildren: false);
            Assert.IsFalse(saved.IsError, saved.Message);
        }

        CosmicQuery<Holon> Query(Guid[] catalogue) => CosmicQuery<Holon>.Create(CosmicQueryScope.Named(ProviderType.QdrantOASIS).Result)
            .WithReadAccess(CosmicQueryReadAccess.AuthoritativeRecords(actor, ProviderType.QdrantOASIS, catalogue).Result).Result;
        OASISResult<CosmicQueryPlan<Holon>> Plan(OASISResult<CosmicQuery<Holon>> query)
        {
            Assert.IsFalse(query.IsError, query.Message);
            return CosmicQueryPlanner.Plan(query.Result, ProviderType.QdrantOASIS,
                new[] { new CosmicQueryTarget(ProviderType.QdrantOASIS, provider.QueryCapabilities) });
        }
        async Task<OASISResult<IReadOnlyList<IHolon>>> Execute(OASISResult<CosmicQuery<Holon>> query)
        {
            var planned = Plan(query);
            Assert.IsFalse(planned.IsError, planned.Message);
            return await provider.ExecuteCosmicQueryAsync(planned.Result);
        }
        async Task<string[]> Run(OASISResult<CosmicQuery<Holon>> query)
        {
            var loaded = await Execute(query);
            Assert.IsFalse(loaded.IsError, loaded.ErrorCode + " " + loaded.Message + loaded.Exception);
            return loaded.Result.Select(holon => holon.Name).ToArray();
        }
        async Task Set(OASISResult<CosmicQuery<Holon>> query, params string[] expected) { var actual = await Run(query); CollectionAssert.AreEquivalent(expected, actual, "Actual: " + string.Join(",", actual)); }

        await Set(Query(ids).Where(h => h.Name == "Cherry"), "Cherry");
        await Set(Query(ids).Where(h => h.Name == "apple"), "apple");
        await Set(Query(ids).Where(h => h.Name != "Apple"), "Banana", "Cherry", "apple", "Damson");
        await Set(Query(ids).Where(h => h.Description == "fruit*1"), "Banana");
        await Set(Query(ids).Where(h => h.Description != "fruit*1"), "Apple", "Cherry", "apple", "Damson");
        await Set(Query(ids).Where(h => !(h.Name == "Apple" || h.Name == "Banana")), "Cherry", "apple", "Damson");
        await Set(Query(ids).Where(h => h.Name != "Apple" && h.Name != "Banana"), "Cherry", "apple", "Damson");
        var firstId = ids[0];
        await Set(Query(ids).Where(h => h.Id != firstId), "Banana", "Cherry", "apple", "Damson");
        await Set(Query(ids.Take(2).ToArray()).Where(h => h.Name != "Banana"), "Apple");

        // Pages are ordered by identity.
        var byIdentity = ids.Select((id, index) => (Id: id.ToString("D"), Name: names[index]))
            .Where(row => row.Name != "Apple").OrderBy(row => row.Id, StringComparer.Ordinal).Select(row => row.Name).ToArray();
        var page = await Run(Query(ids).Where(h => h.Name != "Apple").Result.Skip(1).Result.Take(2));
        CollectionAssert.AreEqual(byIdentity.Skip(1).Take(2).ToArray(), page, "Actual: " + string.Join(",", page));

        await Set(Query(ids).Where(h => CosmicQueryMetadata.Value<string>(h, "colour") == "green"), "Apple");
        await Set(Query(ids).Where(h => CosmicQueryMetadata.Value<string>(h, "colour") != "green"), "Banana", "Cherry", "apple", "Damson");
        await Set(Query(ids).Where(h => CosmicQueryMetadata.Value<long>(h, "rank") == 10), "Banana");
        await Set(Query(ids).Where(h => CosmicQueryMetadata.Value<long>(h, "rank") == 30), "apple");
        await Set(Query(ids).Where(h => CosmicQueryMetadata.Value<long>(h, "rank") != 10), "Apple", "apple");
        await Set(Query(ids).Where(h => CosmicQueryMetadata.Value<bool>(h, "ripe") == true), "Apple");
        await Set(Query(ids).Where(h => CosmicQueryMetadata.Value<bool>(h, "ripe") != true), "Banana", "apple");

        // Operations Qdrant cannot run with exact CQL semantics are refused at planning.
        Assert.IsTrue(Plan(Query(ids).Where(h => h.Name.Contains("pp", StringComparison.Ordinal))).IsError);
        Assert.IsTrue(Plan(Query(ids).Where(h => h.Name.StartsWith("Ap", StringComparison.Ordinal))).IsError);
        Assert.IsTrue(Plan(Query(ids).OrderBy(h => h.Name)).IsError);
        Assert.IsTrue(Plan(Query(ids).Where(h => CosmicQueryMetadata.Value<long>(h, "rank") > 10)).IsError);

        // Soft deletion rewrites the point with its content fields, so it is excluded rather than refused.
        var deleted = await provider.DeleteHolonAsync(ids[4]);
        Assert.IsFalse(deleted.IsError, deleted.Message);
        await Set(Query(ids).Where(h => h.Name != "Apple"), "Banana", "Cherry", "apple");

        // A point written before the CQL content fields: content queries refuse, identity reads still serve it.
        var legacy = Guid.NewGuid();
        var legacyJson = "{\"id\":\"" + legacy.ToString("D") + "\",\"name\":\"Legacy\",\"createdByAvatarId\":\"" + actor.ToString("D") + "\"}";
        using (var http = new HttpClient())
        {
            var body = JsonSerializer.Serialize(new { points = new[] { new {
                id = legacy.ToString("D"), vector = new { },
                payload = new { parent_holon_id = Guid.Empty.ToString("D"), holon_type = 0, is_deleted = false, data_json = legacyJson } } } });
            using var put = await http.PutAsync(host.TrimEnd('/') + "/collections/oasis_holons/points?wait=true",
                new StringContent(body, Encoding.UTF8, "application/json"));
            Assert.IsTrue(put.IsSuccessStatusCode, await put.Content.ReadAsStringAsync());
        }
        var withLegacy = ids.Append(legacy).ToArray();
        var refused = await Execute(Query(withLegacy).Where(h => h.Name != "Apple"));
        Assert.AreEqual("CQL_CONTENT_INDEX_INCOMPLETE", refused.ErrorCode, refused.Message);
        await Set(Query(withLegacy).Where(h => h.Id == legacy), "Legacy");
    }
}
