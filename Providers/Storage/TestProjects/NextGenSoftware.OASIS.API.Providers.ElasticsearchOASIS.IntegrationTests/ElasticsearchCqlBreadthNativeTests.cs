using System.Net.Http;
using System.Text;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using NextGenSoftware.OASIS.API.Core.Enums;
using NextGenSoftware.OASIS.API.Core.Holons;
using NextGenSoftware.OASIS.API.Core.Interfaces;
using NextGenSoftware.OASIS.API.Core.Queries;
using NextGenSoftware.OASIS.Common;

namespace NextGenSoftware.OASIS.API.Providers.ElasticsearchOASIS.IntegrationTests;

/// <summary>Phase 2b: Elasticsearch CQL content queries (equality, NOT, ordinal prefix/suffix/contains,
/// ordering, paging) run as one native search on a disposable CI node. Documents written before the content
/// fields are refused for content queries but still served by identity reads.</summary>
[TestClass, DoNotParallelize]
public class ElasticsearchCqlBreadthNativeTests
{
    [TestMethod]
    public async Task ContentQueriesAreNativeAndLegacyDocumentsAreRefusedNotMissed()
    {
        var host = Environment.GetEnvironmentVariable("OASIS_ELASTICSEARCH_CQL_BREADTH_URL");
        if (string.IsNullOrEmpty(host)) Assert.Inconclusive("Disposable CI Elasticsearch required.");
        var provider = new ElasticsearchOASIS(host);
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

        CosmicQuery<Holon> Query(Guid[] catalogue) => CosmicQuery<Holon>.Create(CosmicQueryScope.Named(ProviderType.ElasticsearchOASIS).Result)
            .WithReadAccess(CosmicQueryReadAccess.AuthoritativeRecords(actor, ProviderType.ElasticsearchOASIS, catalogue).Result).Result;
        async Task<OASISResult<IReadOnlyList<IHolon>>> Execute(OASISResult<CosmicQuery<Holon>> query)
        {
            Assert.IsFalse(query.IsError, query.Message);
            var planned = CosmicQueryPlanner.Plan(query.Result, ProviderType.ElasticsearchOASIS,
                new[] { new CosmicQueryTarget(ProviderType.ElasticsearchOASIS, provider.QueryCapabilities) });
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
        async Task Ordered(OASISResult<CosmicQuery<Holon>> query, params string[] expected) { var actual = await Run(query); CollectionAssert.AreEqual(expected, actual, "Actual: " + string.Join(",", actual)); }

        await Set(Query(ids).Where(h => h.Name == "Cherry"), "Cherry");
        await Set(Query(ids).Where(h => h.Name != "Apple"), "Banana", "Cherry", "apple", "Damson");
        await Set(Query(ids).Where(h => h.Name.StartsWith("Ap", StringComparison.Ordinal)), "Apple");
        await Set(Query(ids).Where(h => h.Name.EndsWith("na", StringComparison.Ordinal)), "Banana");
        await Set(Query(ids).Where(h => h.Description.Contains("t*1", StringComparison.Ordinal)), "Banana");
        await Set(Query(ids).Where(h => !h.Description.Contains("fruit", StringComparison.Ordinal)), "Cherry");
        await Set(Query(ids).Where(h => !(h.Name == "Apple" || h.Name == "Banana")), "Cherry", "apple", "Damson");
        var firstId = ids[0];
        await Set(Query(ids).Where(h => h.Id != firstId), "Banana", "Cherry", "apple", "Damson");
        await Ordered(Query(ids).OrderBy(h => h.Name), "Apple", "Banana", "Cherry", "Damson", "apple");
        await Ordered(Query(ids).OrderByDescending(h => h.Name), "apple", "Damson", "Cherry", "Banana", "Apple");
        await Ordered(Query(ids).OrderBy(h => h.Description).Result.ThenBy(h => h.Name), "Cherry", "Apple", "Banana", "apple", "Damson");
        await Ordered(Query(ids).OrderBy(h => h.Name).Result.Skip(1).Result.Take(2), "Banana", "Cherry");

        await Set(Query(ids).Where(h => CosmicQueryMetadata.Value<string>(h, "colour") == "green"), "Apple");
        await Set(Query(ids).Where(h => CosmicQueryMetadata.Value<string>(h, "colour") != "green"), "Banana", "Cherry", "apple", "Damson");
        await Set(Query(ids).Where(h => CosmicQueryMetadata.Value<string>(h, "colour").Contains("ree")), "Apple", "apple");
        await Set(Query(ids).Where(h => CosmicQueryMetadata.Value<string>(h, "colour").StartsWith("G", StringComparison.Ordinal)), "apple");
        await Set(Query(ids).Where(h => CosmicQueryMetadata.Value<string>(h, "colour").EndsWith("low", StringComparison.Ordinal)), "Banana");
        await Set(Query(ids).Where(h => CosmicQueryMetadata.Value<long>(h, "rank") == 10), "Banana");
        await Set(Query(ids).Where(h => CosmicQueryMetadata.Value<long>(h, "rank") != 10), "Apple", "apple");
        await Set(Query(ids).Where(h => CosmicQueryMetadata.Value<long>(h, "rank") > 10), "apple");
        await Set(Query(ids).Where(h => CosmicQueryMetadata.Value<long>(h, "rank") >= 10), "Banana", "apple");
        await Set(Query(ids).Where(h => CosmicQueryMetadata.Value<long>(h, "rank") < 10), "Apple");
        await Set(Query(ids).Where(h => CosmicQueryMetadata.Value<long>(h, "rank") <= 10), "Apple", "Banana");
        await Set(Query(ids).Where(h => CosmicQueryMetadata.Value<bool>(h, "ripe") == true), "Apple");
        await Set(Query(ids).Where(h => CosmicQueryMetadata.Value<bool>(h, "ripe") != true), "Banana", "apple");

        // A document written before the CQL content fields: content queries refuse, identity reads still serve it.
        var legacy = Guid.NewGuid();
        var legacyJson = "{\"Id\":\"" + legacy.ToString("D") + "\",\"Name\":\"Legacy\",\"CreatedByAvatarId\":\"" + actor.ToString("D") + "\"}";
        using (var http = new HttpClient())
        {
            var body = "{\"parentHolonId\":\"" + Guid.Empty.ToString("D") + "\",\"holonType\":0,\"isDeleted\":false,\"dataJson\":" +
                System.Text.Json.JsonSerializer.Serialize(legacyJson) + "}";
            using var put = await http.PutAsync(host.TrimEnd('/') + "/oasis-holons/_doc/" + legacy.ToString("D") + "?refresh=wait_for",
                new StringContent(body, Encoding.UTF8, "application/json"));
            Assert.IsTrue(put.IsSuccessStatusCode);
        }
        var withLegacy = ids.Append(legacy).ToArray();
        var refused = await Execute(Query(withLegacy).Where(h => h.Name != "Apple"));
        Assert.AreEqual("CQL_CONTENT_INDEX_INCOMPLETE", refused.ErrorCode, refused.Message);
        await Set(Query(withLegacy).Where(h => h.Id == legacy), "Legacy");
    }
}
