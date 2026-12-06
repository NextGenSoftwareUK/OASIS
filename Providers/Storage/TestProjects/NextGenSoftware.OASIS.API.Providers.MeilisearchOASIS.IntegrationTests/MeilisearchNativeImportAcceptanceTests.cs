using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using NextGenSoftware.OASIS.API.Core.Interfaces;
using NextGenSoftware.OASIS.API.Core.Objects.NativeData;
using NextGenSoftware.OASIS.API.Core.Queries;

namespace NextGenSoftware.OASIS.API.Providers.MeilisearchOASIS.IntegrationTests;

[TestClass]
[DoNotParallelize]
public class MeilisearchNativeImportAcceptanceTests
{
    /// <summary>The reader accepts only https public servers; the owned CI container is http on loopback.</summary>
    private sealed class OwnedContainer : DelegatingHandler
    {
        public OwnedContainer() : base(new SocketsHttpHandler()) { }
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            request.RequestUri = new UriBuilder(request.RequestUri!) { Scheme = "http", Host = "127.0.0.1", Port = 17702 }.Uri;
            return base.SendAsync(request, cancellationToken);
        }
    }

    [TestMethod]
    public async Task ImportsAnotherApplicationsDocumentsFromARealServer()
    {
        var key = Environment.GetEnvironmentVariable("OASIS_MEILISEARCH_IMPORT_KEY");
        if (key == null) Assert.Inconclusive("Needs the owned container of meilisearch-native-import.yml.");
        var index = "native_import_" + Guid.NewGuid().ToString("N");

        using var http = new HttpClient { BaseAddress = new Uri("http://127.0.0.1:17702") };
        http.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", key);
        var added = await http.PostAsync($"indexes/{index}/documents?primaryKey=sku",
            new StringContent("[{\"sku\":\"a\",\"count\":7},{\"sku\":\"b\",\"count\":7},{\"sku\":\"c\",\"count\":7}]", Encoding.UTF8, "application/json"));
        added.EnsureSuccessStatusCode();
        using var task = JsonDocument.Parse(await added.Content.ReadAsStringAsync());
        var taskId = task.RootElement.GetProperty("taskUid").GetInt64();
        string? status = null;
        for (var attempt = 0; attempt < 60 && status != "succeeded" && status != "failed"; attempt++)
        {
            await Task.Delay(250);
            using var state = JsonDocument.Parse(await http.GetStringAsync("tasks/" + taskId));
            status = state.RootElement.GetProperty("status").GetString();
        }
        Assert.AreEqual("succeeded", status);

        var reader = new MeilisearchOASIS("http://localhost:7700") { NativeConnectionHandler = () => new OwnedContainer() };
        var connection = new NativeConnection(new Dictionary<string, string> { ["url"] = "https://meili.invalid/", ["apiKey"] = key! });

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
        // Virtual mappings: the same source is read in import order and filtered exactly.
        async Task<string[]> Found(string name, CosmicQueryComparisonOperator comparison, object value, int limit = 10)
        {
            var found = await ((INativeDataQueryProvider)reader).QueryNativePredicateRecordsAsync(index,
                new[] { new NativeRecordFilter(name, comparison, value) }, new[] { "count" }, limit, connection);
            Assert.IsFalse(found.IsError, found.Message);
            return found.Result.Select(record => record.NativeKey).ToArray();
        }
        CollectionAssert.AreEqual(keys.ToArray(), await Found("count", CosmicQueryComparisonOperator.Equal, 7));
        CollectionAssert.AreEqual(keys.Take(2).ToArray(), await Found("count", CosmicQueryComparisonOperator.GreaterThan, 6, 2));
        Assert.AreEqual(0, (await Found("count", CosmicQueryComparisonOperator.Equal, 8)).Length);
        CollectionAssert.AreEqual(keys.ToArray(), await Found("count", CosmicQueryComparisonOperator.NotEqual, 8));
        CollectionAssert.AreEqual(keys.ToArray(), await Found("absent", CosmicQueryComparisonOperator.NotEqual, "x"));
    }
}
