using System.Text;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using NextGenSoftware.OASIS.API.Core.Objects.NativeData;
using NextGenSoftware.OASIS.API.Core.Queries;

namespace NextGenSoftware.OASIS.API.Providers.QdrantOASIS.IntegrationTests;

[TestClass]
[DoNotParallelize]
public class QdrantNativeImportAcceptanceTests
{
    /// <summary>The reader accepts only https public servers; the owned CI container is http on loopback.</summary>
    private sealed class OwnedContainer : DelegatingHandler
    {
        public OwnedContainer() : base(new SocketsHttpHandler()) { }
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            request.RequestUri = new UriBuilder(request.RequestUri!) { Scheme = "http", Host = "127.0.0.1", Port = 16334 }.Uri;
            return base.SendAsync(request, cancellationToken);
        }
    }

    [TestMethod]
    public async Task ImportsAnotherApplicationsDocumentsFromARealServer()
    {
        var key = Environment.GetEnvironmentVariable("OASIS_QDRANT_IMPORT_KEY");
        if (key == null) Assert.Inconclusive("Needs the owned container of qdrant-native-import.yml.");
        var index = "native_import_" + Guid.NewGuid().ToString("N");

        using var http = new HttpClient { BaseAddress = new Uri("http://127.0.0.1:16334") };
        http.DefaultRequestHeaders.Add("api-key", key);
        (await http.PutAsync("collections/" + index, new StringContent("{\"vectors\":{\"size\":2,\"distance\":\"Dot\"}}", Encoding.UTF8, "application/json")))
            .EnsureSuccessStatusCode();
        (await http.PutAsync($"collections/{index}/points?wait=true", new StringContent(
            "{\"points\":[{\"id\":1,\"vector\":[0,1],\"payload\":{\"count\":7}},{\"id\":2,\"vector\":[1,0],\"payload\":{\"count\":7}},{\"id\":3,\"vector\":[1,1],\"payload\":{\"count\":7}}]}",
            Encoding.UTF8, "application/json"))).EnsureSuccessStatusCode();

        var reader = new QdrantOASIS("http://localhost:6333") { NativeConnectionHandler = () => new OwnedContainer() };
        var connection = new NativeConnection(new Dictionary<string, string> { ["url"] = "https://qdrant.invalid/", ["apiKey"] = key! });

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
        CollectionAssert.AreEquivalent(new[] { "1", "2", "3" }, keys);

        // Virtual mappings: Qdrant filters the same payload in place, in point id order.
        (await http.PutAsync($"collections/{index}/points?wait=true", new StringContent(
            "{\"points\":[{\"id\":1,\"vector\":[0,1],\"payload\":{\"name\":\"one\",\"qty\":1,\"paid\":true,\"tags\":[\"x\"]}}," +
            "{\"id\":2,\"vector\":[1,0],\"payload\":{\"name\":\"Two\",\"qty\":2.5,\"paid\":false}}," +
            "{\"id\":3,\"vector\":[1,1],\"payload\":{\"qty\":\"2\"}}]}", Encoding.UTF8, "application/json"))).EnsureSuccessStatusCode();
        async Task<string> Keys(string field, CosmicQueryComparisonOperator comparison, object value, int limit = 10)
        {
            var found = await reader.QueryNativePredicateRecordsAsync(index, new[] { new NativeRecordFilter(field, comparison, value) },
                new[] { "name" }, limit, connection);
            Assert.IsFalse(found.IsError, found.Message);
            return string.Join(",", found.Result.Select(record => record.NativeKey));
        }
        Assert.AreEqual("1", await Keys("name", CosmicQueryComparisonOperator.Equal, "one"));
        Assert.AreEqual("", await Keys("name", CosmicQueryComparisonOperator.Equal, "two"));
        Assert.AreEqual("1,3", await Keys("name", CosmicQueryComparisonOperator.NotEqual, "Two"));
        Assert.AreEqual("1", await Keys("paid", CosmicQueryComparisonOperator.Equal, true));
        Assert.AreEqual("1", await Keys("qty", CosmicQueryComparisonOperator.Equal, 1));
        Assert.AreEqual("2", await Keys("qty", CosmicQueryComparisonOperator.GreaterThan, 1));
        Assert.AreEqual("1,3", await Keys("qty", CosmicQueryComparisonOperator.NotEqual, 2.5));
        Assert.AreEqual("3", await Keys("qty", CosmicQueryComparisonOperator.Equal, "2"));
        Assert.AreEqual("1", await Keys("qty", CosmicQueryComparisonOperator.LessThan, 9, 1));
        var arrays = await reader.QueryNativeRecordsAsync(index, "tags", "x", new[] { "name" }, 5, connection);
        Assert.AreEqual("NATIVE_QUERY_INVALID", arrays.ErrorCode, arrays.Message);
    }
}
