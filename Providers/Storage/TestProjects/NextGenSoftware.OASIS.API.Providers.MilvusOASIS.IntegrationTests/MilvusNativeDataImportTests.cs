using System.Text;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using NextGenSoftware.OASIS.API.Core.Interfaces;
using NextGenSoftware.OASIS.API.Core.Interfaces;
using NextGenSoftware.OASIS.API.Core.Objects.NativeData;
using NextGenSoftware.OASIS.API.Core.Queries;

namespace NextGenSoftware.OASIS.API.Providers.MilvusOASIS.IntegrationTests;

/// <summary>
/// Native data import against a disposable Milvus (OASIS_MILVUS_NATIVE_IMPORT=1, REST on 127.0.0.1:19531).
/// OASIS_MILVUS_NATIVE_IMPORT_PRODUCT=Zilliz runs the same reader through the Zilliz provider identity.
/// </summary>
[TestClass]
[DoNotParallelize]
public class MilvusNativeDataImportTests
{
    private const string Endpoint = "http://127.0.0.1:19531/";
    private readonly string _collection = "native" + Guid.NewGuid().ToString("N");

    private NativeConnection Connection() => new() { ["endpoint"] = Endpoint, ["collections"] = _collection };

    [TestMethod]
    public async Task ImportsAnotherApplicationsEntities()
    {
        if (Environment.GetEnvironmentVariable("OASIS_MILVUS_NATIVE_IMPORT") != "1") Assert.Inconclusive("No disposable Milvus configured.");
        using var admin = new HttpClient { BaseAddress = new Uri(Endpoint) };
        async Task<string> Post(string path, string body)
        {
            using var response = await admin.PostAsync("v2/vectordb/" + path, new StringContent(body, Encoding.UTF8, "application/json"));
            var text = await response.Content.ReadAsStringAsync();
            Assert.IsTrue(response.IsSuccessStatusCode && text.Contains("\"code\":0"), text);
            return text;
        }
        await Post("collections/create", "{\"collectionName\":\"" + _collection + "\",\"params\":{\"consistencyLevel\":\"Strong\"}," +
            "\"schema\":{\"autoId\":false,\"enableDynamicField\":true,\"fields\":[" +
            "{\"fieldName\":\"id\",\"dataType\":\"Int64\",\"isPrimary\":true}," +
            "{\"fieldName\":\"title\",\"dataType\":\"VarChar\",\"elementTypeParams\":{\"max_length\":\"64\"}}," +
            "{\"fieldName\":\"vector\",\"dataType\":\"FloatVector\",\"elementTypeParams\":{\"dim\":\"2\"}}]}," +
            "\"indexParams\":[{\"fieldName\":\"vector\",\"indexName\":\"v\",\"metricType\":\"L2\",\"params\":{\"index_type\":\"FLAT\"}}]}");
        var previous = NativeConnectionGuard.AllowPrivateOverride;
        NativeConnectionGuard.AllowPrivateOverride = true;
        try
        {
            await Post("entities/insert", "{\"collectionName\":\"" + _collection + "\",\"data\":[" +
                "{\"id\":10,\"title\":\"c\",\"vector\":[0.1,0.2]}," +
                "{\"id\":-5,\"title\":\"a\",\"vector\":[0.1,0.2],\"age\":36}," +
                "{\"id\":2,\"title\":\"b\",\"vector\":[0.1,0.2],\"active\":true}]}");

            var product = Environment.GetEnvironmentVariable("OASIS_MILVUS_NATIVE_IMPORT_PRODUCT") ?? "Milvus";
            INativeDataImportProvider reader = product == "Zilliz"
                ? new global::NextGenSoftware.OASIS.API.Providers.ZillizOASIS.ZillizOASIS("https://reader.invalid", "unused")
                : new MilvusOASIS("http://reader.invalid:19530");
            Assert.AreEqual(product + "OASIS", reader.NativeDataProviderType.ToString());

            var sources = await reader.ListNativeDataSourcesAsync(Connection());
            Assert.IsFalse(sources.IsError, sources.Message);
            Assert.AreEqual(_collection, sources.Result.Single().Name);

            var records = new List<NativeRecord>();
            string token = null!;
            do
            {
                var page = await reader.ReadNativeRecordsAsync(_collection, token, 1, Connection());
                Assert.IsFalse(page.IsError, page.Message);
                records.AddRange(page.Result.Records);
                token = page.Result.ContinuationToken;
                Assert.IsTrue(records.Count <= 3, "paging did not advance");
            } while (token != null);
            CollectionAssert.AreEqual(new[] { "-5", "2", "10" }, records.Select(record => record.NativeKey).ToArray());
            Assert.AreEqual("a", records[0].Fields["title"]);
            Assert.AreEqual(36L, records[0].Fields["age"]);
            Assert.AreEqual(true, records[1].Fields["active"]);
            Assert.IsFalse(records[0].Fields.ContainsKey("vector"));
            // Virtual mappings: the same source is read in import order and filtered exactly.
            async Task<string[]> Found(string name, CosmicQueryComparisonOperator comparison, object value, int limit = 10)
            {
                var found = await ((INativeDataQueryProvider)reader).QueryNativePredicateRecordsAsync(_collection,
                    new[] { new NativeRecordFilter(name, comparison, value) }, new[] { "title" }, limit, Connection());
                Assert.IsFalse(found.IsError, found.Message);
                return found.Result.Select(record => record.NativeKey).ToArray();
            }
            CollectionAssert.AreEqual(new[] { "-5" }, await Found("title", CosmicQueryComparisonOperator.Equal, "a"));
            CollectionAssert.AreEqual(new[] { "2", "10" }, await Found("title", CosmicQueryComparisonOperator.NotEqual, "a"));
            CollectionAssert.AreEqual(new[] { "-5" }, await Found("age", CosmicQueryComparisonOperator.GreaterThan, 30));
            CollectionAssert.AreEqual(new[] { "2" }, await Found("active", CosmicQueryComparisonOperator.Equal, true));

            Assert.AreEqual("NATIVE_IMPORT_READ_FAILED", (await reader.ReadNativeRecordsAsync("oasis_holons", null!, 5, Connection())).ErrorCode);
            Assert.AreEqual("NATIVE_IMPORT_CONNECTION_REFUSED", (await reader.ListNativeDataSourcesAsync()).ErrorCode);
            NativeConnectionGuard.AllowPrivateOverride = false;
            Assert.AreEqual("NATIVE_IMPORT_CONNECTION_REFUSED", (await reader.ListNativeDataSourcesAsync(Connection())).ErrorCode);
        }
        finally
        {
            NativeConnectionGuard.AllowPrivateOverride = previous;
            await Post("collections/drop", "{\"collectionName\":\"" + _collection + "\"}");
        }
    }
}
