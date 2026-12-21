using System.Text;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using NextGenSoftware.OASIS.API.Core.Interfaces;
using NextGenSoftware.OASIS.API.Core.Objects.NativeData;
using NextGenSoftware.OASIS.API.Core.Queries;

namespace NextGenSoftware.OASIS.API.Providers.PineconeOASIS.IntegrationTests;

/// <summary>Native data import against a disposable Pinecone Local index (OASIS_PINECONE_NATIVE_IMPORT=1, 127.0.0.1:15081).</summary>
[TestClass]
[DoNotParallelize]
public class PineconeNativeDataImportTests
{
    private const string Index = "http://127.0.0.1:15081/";
    private readonly string _namespace = "native" + Guid.NewGuid().ToString("N");

    private NativeConnection Connection() => new() { ["indexHost"] = Index, ["apiKey"] = "pclocal", ["namespaces"] = _namespace };

    [TestMethod]
    public async Task ImportsAnotherApplicationsVectorsMetadata()
    {
        if (Environment.GetEnvironmentVariable("OASIS_PINECONE_NATIVE_IMPORT") != "1") Assert.Inconclusive("No disposable Pinecone Local configured.");
        using var admin = new HttpClient { BaseAddress = new Uri(Index) };
        admin.DefaultRequestHeaders.Add("Api-Key", "pclocal");
        admin.DefaultRequestHeaders.Add("X-Pinecone-API-Version", PineconeKeyValueBackend.ApiVersion);
        async Task Post(string path, string body)
        {
            using var response = await admin.PostAsync(path, new StringContent(body, Encoding.UTF8, "application/json"));
            Assert.IsTrue(response.IsSuccessStatusCode, await response.Content.ReadAsStringAsync());
        }
        var previous = NativeConnectionGuard.AllowPrivateOverride;
        NativeConnectionGuard.AllowPrivateOverride = true;
        try
        {
            await Post("vectors/upsert", "{\"namespace\":\"" + _namespace + "\",\"vectors\":[" +
                "{\"id\":\"a\",\"values\":[1],\"metadata\":{\"title\":\"Ada\",\"age\":36}}," +
                "{\"id\":\"b\",\"values\":[1],\"metadata\":{\"title\":\"Bo\",\"active\":true,\"tags\":[\"x\"]}}," +
                "{\"id\":\"c\",\"values\":[1]}]}");

            var reader = new PineconeOASIS("https://reader.invalid", "unused");
            var sources = await reader.ListNativeDataSourcesAsync(Connection());
            Assert.IsFalse(sources.IsError, sources.Message);
            Assert.AreEqual(_namespace, sources.Result.Single().Name);

            var records = new List<NativeRecord>();
            string token = null!;
            var pages = 0;
            do
            {
                var page = await reader.ReadNativeRecordsAsync(_namespace, token, 2, Connection());
                Assert.IsFalse(page.IsError, page.Message);
                Assert.IsTrue(page.Result.Records.Count <= 2);
                records.AddRange(page.Result.Records);
                token = page.Result.ContinuationToken;
                Assert.IsTrue(++pages <= 4, "paging did not advance");
            } while (token != null);
            var byId = records.ToDictionary(record => record.NativeKey);
            CollectionAssert.AreEquivalent(new[] { "a", "b", "c" }, byId.Keys.ToArray());
            Assert.AreEqual("Ada", byId["a"].Fields["title"]);
            Assert.AreEqual(36L, Convert.ToInt64(byId["a"].Fields["age"]));
            Assert.AreEqual(true, byId["b"].Fields["active"]);
            Assert.AreEqual("[\"x\"]", ((string)byId["b"].Fields["tags"]).Replace(" ", ""));
            Assert.AreEqual(0, byId["c"].Fields.Count);
            // Virtual mappings: the same source is read in import order and filtered exactly.
            async Task<string[]> Found(string name, CosmicQueryComparisonOperator comparison, object value, int limit = 10)
            {
                var found = await ((INativeDataQueryProvider)reader).QueryNativePredicateRecordsAsync(_namespace,
                    new[] { new NativeRecordFilter(name, comparison, value) }, new[] { "title" }, limit, Connection());
                Assert.IsFalse(found.IsError, found.Message);
                return found.Result.Select(record => record.NativeKey).ToArray();
            }
            CollectionAssert.AreEqual(new[] { "a" }, await Found("title", CosmicQueryComparisonOperator.Equal, "Ada"));
            CollectionAssert.AreEqual(records.Where(record => record.NativeKey != "a").Select(record => record.NativeKey).ToArray(),
                await Found("title", CosmicQueryComparisonOperator.NotEqual, "Ada"));
            CollectionAssert.AreEqual(new[] { "a" }, await Found("age", CosmicQueryComparisonOperator.GreaterThan, 30));
            CollectionAssert.AreEqual(new[] { "b" }, await Found("active", CosmicQueryComparisonOperator.Equal, true));

            Assert.AreEqual("NATIVE_IMPORT_READ_FAILED", (await reader.ReadNativeRecordsAsync("oasis", null!, 5, Connection())).ErrorCode);
            Assert.AreEqual("NATIVE_IMPORT_CONNECTION_REFUSED", (await reader.ListNativeDataSourcesAsync()).ErrorCode);
            NativeConnectionGuard.AllowPrivateOverride = false;
            Assert.AreEqual("NATIVE_IMPORT_CONNECTION_REFUSED", (await reader.ListNativeDataSourcesAsync(Connection())).ErrorCode);
        }
        finally
        {
            NativeConnectionGuard.AllowPrivateOverride = previous;
            await Post("vectors/delete", "{\"namespace\":\"" + _namespace + "\",\"deleteAll\":true}");
        }
    }
}
