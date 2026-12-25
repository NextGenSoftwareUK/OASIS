using System.Net.Http;
using System.Text;
using System.Text.Json;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using NextGenSoftware.OASIS.API.Core.Enums;
using NextGenSoftware.OASIS.API.Core.Holons;
using NextGenSoftware.OASIS.API.Core.Interfaces;
using NextGenSoftware.OASIS.API.Core.Queries;
using NextGenSoftware.OASIS.Common;

namespace NextGenSoftware.OASIS.API.Providers.MilvusOASIS.IntegrationTests;

/// <summary>Milvus CQL content queries on a disposable CI engine. The test replaces oasis_holons with the original
/// six-field schema, proves it keeps working, adds the content field the way an operator would, then runs the breadth
/// data set. Never point it at a Milvus that holds data.</summary>
[TestClass, DoNotParallelize]
public class MilvusCqlBreadthNativeTests
{
    [TestMethod]
    [TestCategory("CosmicNativeCql")]
    public async Task ContentQueriesAreNativeAndRowsWithoutContentAreRefusedNotMissed()
    {
        var host = Environment.GetEnvironmentVariable("COSMIC_MILVUS_NATIVE_URL")
            ?? throw new InvalidOperationException("COSMIC_MILVUS_NATIVE_URL is required.");
        using var http = new HttpClient();
        async Task<JsonElement> Post(string path, object body)
        {
            using var response = await http.PostAsync(host.TrimEnd('/') + "/v2/vectordb/collections/" + path,
                new StringContent(JsonSerializer.Serialize(body), Encoding.UTF8, "application/json"));
            var text = await response.Content.ReadAsStringAsync();
            using var document = JsonDocument.Parse(text);
            Assert.AreEqual(0, document.RootElement.GetProperty("code").GetInt32(), path + ": " + text);
            return document.RootElement.Clone();
        }
        object Text(string name, int length, bool primary = false) => new
        {
            fieldName = name, dataType = "VarChar", isPrimary = primary,
            elementTypeParams = new Dictionary<string, object> { ["max_length"] = length.ToString() }
        };

        const string collection = "oasis_holons";
        await Post("drop", new { collectionName = collection });
        await Post("create", new
        {
            collectionName = collection,
            @params = new { consistencyLevel = "Strong" },
            schema = new
            {
                autoId = false,
                enableDynamicField = false,
                fields = new[] { Text("id", 64, true), Text("doc", 65535), Text("username", 512), Text("email", 512), Text("parent_holon_id", 64),
                    new { fieldName = "vector", dataType = "FloatVector", elementTypeParams = new { dim = "2" } } }
            },
            indexParams = new[] { new { fieldName = "vector", indexName = "vector_idx", metricType = "L2", @params = new { index_type = "FLAT" } } }
        });
        async Task<MilvusOASIS> Activate()
        {
            for (var attempt = 1; ; attempt++)
            {
                var candidate = new MilvusOASIS(host);
                var activated = await candidate.ActivateProviderAsync();
                if (!activated.IsError) return candidate;
                Assert.IsTrue(attempt < 30, activated.Message);
                await Task.Delay(TimeSpan.FromSeconds(2));
            }
        }
        var provider = await Activate();

        var actor = Guid.NewGuid();
        CosmicQuery<Holon> Query(Guid[] catalogue) => CosmicQuery<Holon>.Create(CosmicQueryScope.Named(ProviderType.MilvusOASIS).Result)
            .WithReadAccess(CosmicQueryReadAccess.AuthoritativeRecords(actor, ProviderType.MilvusOASIS, catalogue).Result).Result;
        async Task<OASISResult<IReadOnlyList<IHolon>>> Execute(OASISResult<CosmicQuery<Holon>> query)
        {
            Assert.IsFalse(query.IsError, query.Message);
            var planned = CosmicQueryPlanner.Plan(query.Result, ProviderType.MilvusOASIS,
                new[] { new CosmicQueryTarget(ProviderType.MilvusOASIS, provider.QueryCapabilities) });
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

        var legacy = Guid.NewGuid();
        var legacyHolon = new Holon { Id = legacy, Name = "Legacy", CreatedByAvatarId = actor, IsNewHolon = true };
        var legacySaved = await provider.SaveHolonAsync(legacyHolon, saveChildren: false);
        Assert.IsFalse(legacySaved.IsError, legacySaved.Message);
        await Set(Query(new[] { legacy }).Where(h => h.Id == legacy), "Legacy");
        var unindexed = await Execute(Query(new[] { legacy }).Where(h => h.Name == "Legacy"));
        Assert.AreEqual("CQL_CONTENT_INDEX_INCOMPLETE", unindexed.ErrorCode, unindexed.Message);

        await Post("fields/add", new { collectionName = collection, schema = new { fieldName = "cql", dataType = "JSON", nullable = true } });
        provider = await Activate();
        unindexed = await Execute(Query(new[] { legacy }).Where(h => h.Name == "Legacy"));
        Assert.AreEqual("CQL_CONTENT_INDEX_INCOMPLETE", unindexed.ErrorCode, unindexed.Message);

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

        await Set(Query(ids).Where(h => h.Name == "Cherry"), "Cherry");
        await Set(Query(ids).Where(h => h.Name != "Apple"), "Banana", "Cherry", "apple", "Damson");
        await Set(Query(ids).Where(h => h.Name.StartsWith("Ap", StringComparison.Ordinal)), "Apple");
        await Set(Query(ids).Where(h => h.Name.EndsWith("na", StringComparison.Ordinal)), "Banana");
        await Set(Query(ids).Where(h => h.Description.Contains("t*1", StringComparison.Ordinal)), "Banana");
        await Set(Query(ids).Where(h => !h.Description.Contains("fruit", StringComparison.Ordinal)), "Cherry");
        await Set(Query(ids).Where(h => !(h.Name == "Apple" || h.Name == "Banana")), "Cherry", "apple", "Damson");
        var firstId = ids[0];
        await Set(Query(ids).Where(h => h.Id != firstId), "Banana", "Cherry", "apple", "Damson");
        // Milvus queries have no ORDER BY: ordering is refused, and paging follows identity order.
        Assert.IsTrue(MilvusCqlCompiler.CompileFilter(Query(ids).OrderBy(h => h.Name).Result, ProviderType.MilvusOASIS).IsError);
        var byIdentity = ids.Select((id, index) => (id, name: names[index])).OrderBy(row => row.id.ToString("D"), StringComparer.Ordinal)
            .Select(row => row.name).ToArray();
        await Ordered(Query(ids).Skip(1).Result.Take(2), byIdentity[1], byIdentity[2]);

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

        // Wildcard characters in an operand are ordinary text.
        await Set(Query(ids).Where(h => h.Name.Contains("%", StringComparison.Ordinal)));
        await Set(Query(ids).Where(h => h.Name.Contains("_", StringComparison.Ordinal)));
        await Set(Query(ids).Where(h => !(CosmicQueryMetadata.Value<long>(h, "rank") > 10)), "Apple", "Banana", "Cherry", "Damson");

        // The row written before the content field still blocks content queries until it is saved again.
        var withLegacy = ids.Append(legacy).ToArray();
        var refused = await Execute(Query(withLegacy).Where(h => h.Name != "Apple"));
        Assert.AreEqual("CQL_CONTENT_INDEX_INCOMPLETE", refused.ErrorCode, refused.Message);
        await Set(Query(withLegacy).Where(h => h.Id == legacy), "Legacy");
        var resaved = await provider.SaveHolonAsync(legacyHolon, saveChildren: false);
        Assert.IsFalse(resaved.IsError, resaved.Message);
        await Set(Query(withLegacy).Where(h => h.Name.StartsWith("Leg", StringComparison.Ordinal)), "Legacy");
    }
}
