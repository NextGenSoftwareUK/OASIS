using System.Text;
using System.Text.Json;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using NextGenSoftware.OASIS.API.Core.Objects.NativeData;
using NextGenSoftware.OASIS.API.Core.Queries;

namespace NextGenSoftware.OASIS.API.Providers.ChromaOASIS.IntegrationTests;

[TestClass]
[DoNotParallelize]
public class ChromaNativeImportAcceptanceTests
{
    /// <summary>The reader accepts only https public servers; the owned CI container is http on loopback.</summary>
    private sealed class OwnedContainer : DelegatingHandler
    {
        public OwnedContainer() : base(new SocketsHttpHandler()) { }
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            request.RequestUri = new UriBuilder(request.RequestUri!) { Scheme = "http", Host = "127.0.0.1", Port = 18002 }.Uri;
            return base.SendAsync(request, cancellationToken);
        }
    }

    [TestMethod]
    public async Task ImportsAnotherApplicationsDocumentsFromARealServer()
    {
        var key = Environment.GetEnvironmentVariable("OASIS_CHROMA_IMPORT_KEY");
        if (key == null) Assert.Inconclusive("Needs the owned container of chroma-native-import.yml.");
        var index = "native_import_" + Guid.NewGuid().ToString("N");

        using var http = new HttpClient { BaseAddress = new Uri("http://127.0.0.1:18002") };
        const string scope = "api/v2/tenants/default_tenant/databases/default_database/collections";
        var created = await http.PostAsync(scope, new StringContent("{\"name\":\"" + index + "\"}", Encoding.UTF8, "application/json"));
        created.EnsureSuccessStatusCode();
        using var made = JsonDocument.Parse(await created.Content.ReadAsStringAsync());
        (await http.PostAsync($"{scope}/{made.RootElement.GetProperty("id").GetString()}/add", new StringContent(
            "{\"ids\":[\"a\",\"b\",\"c\"],\"embeddings\":[[1],[2],[3]],\"metadatas\":[{\"count\":7},{\"count\":7},{\"count\":7}]}",
            Encoding.UTF8, "application/json"))).EnsureSuccessStatusCode();

        var reader = new ChromaOASIS("http://localhost:8000") { NativeConnectionHandler = () => new OwnedContainer() };
        var connection = new NativeConnection(new Dictionary<string, string> { ["url"] = "https://chroma.invalid/" });

        var sources = await reader.ListNativeDataSourcesAsync(connection);
        Assert.IsFalse(sources.IsError, sources.Message);
        Assert.IsTrue(sources.Result.Any(source => source.Name == index));

        var keys = new List<string>();
        string? continuation = null;
        var pages = 0;
        do
        {
            var page = await reader.ReadNativeRecordsAsync(index, continuation, 2, connection);
            Assert.IsFalse(page.IsError, page.Message);
            foreach (var record in page.Result.Records) { keys.Add(record.NativeKey); Assert.AreEqual(7L, record.Fields["count"]); }
            continuation = page.Result.ContinuationToken;
            Assert.IsTrue(++pages < 5, "Paging did not finish.");
        } while (continuation != null);
        CollectionAssert.AreEquivalent(new[] { "a", "b", "c" }, keys);

        // Virtual mappings: Chroma filters the same collection in place.
        using var virtualMade = JsonDocument.Parse(await (await http.PostAsync(scope, new StringContent(
            "{\"name\":\"" + index + "_v\"}", Encoding.UTF8, "application/json"))).Content.ReadAsStringAsync());
        (await http.PostAsync($"{scope}/{virtualMade.RootElement.GetProperty("id").GetString()}/add", new StringContent(
            "{\"ids\":[\"a\",\"b\",\"c\"],\"embeddings\":[[1],[2],[3]],\"documents\":[\"one\",\"two\",\"three\"]," +
            "\"metadatas\":[{\"name\":\"Ada\",\"qty\":1,\"paid\":true},{\"name\":\"Bo\",\"qty\":2,\"paid\":false},{\"name\":\"Cy\",\"qty\":3}]}",
            Encoding.UTF8, "application/json"))).EnsureSuccessStatusCode();
        async Task<string> Keys(string field, CosmicQueryComparisonOperator comparison, object value, int limit = 10)
        {
            var found = await reader.QueryNativePredicateRecordsAsync(index + "_v", new[] { new NativeRecordFilter(field, comparison, value) },
                new[] { "name", "document" }, limit, connection);
            Assert.IsFalse(found.IsError, found.Message);
            return string.Join(",", found.Result.Select(record => record.NativeKey));
        }
        Assert.AreEqual("a", await Keys("name", CosmicQueryComparisonOperator.Equal, "Ada"));
        Assert.AreEqual("", await Keys("name", CosmicQueryComparisonOperator.Equal, "ada"));
        Assert.AreEqual("b,c", await Keys("qty", CosmicQueryComparisonOperator.GreaterThan, 1));
        Assert.AreEqual("b", await Keys("paid", CosmicQueryComparisonOperator.Equal, false));
        Assert.AreEqual("b", await Keys("qty", CosmicQueryComparisonOperator.Equal, 2));
        Assert.AreEqual("a", await Keys("qty", CosmicQueryComparisonOperator.LessThan, 9, 1));
        var one = await reader.QueryNativePredicateRecordsAsync(index + "_v", new[] { new NativeRecordFilter("name", CosmicQueryComparisonOperator.Equal, "Bo") },
            new[] { "document" }, 5, connection);
        Assert.AreEqual("two", one.Result.Single().Fields["document"]);
        var notEqual = await reader.QueryNativePredicateRecordsAsync(index + "_v", new[] { new NativeRecordFilter("name", CosmicQueryComparisonOperator.NotEqual, "Bo") },
            new[] { "name" }, 5, connection);
        Assert.AreEqual("NATIVE_QUERY_INVALID", notEqual.ErrorCode, notEqual.Message);
    }
}
