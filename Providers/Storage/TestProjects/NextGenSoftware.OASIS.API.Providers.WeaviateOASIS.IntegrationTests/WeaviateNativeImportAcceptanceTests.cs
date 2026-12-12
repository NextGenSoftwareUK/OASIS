using System.Text;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using NextGenSoftware.OASIS.API.Core.Interfaces;
using NextGenSoftware.OASIS.API.Core.Objects.NativeData;
using NextGenSoftware.OASIS.API.Core.Queries;

namespace NextGenSoftware.OASIS.API.Providers.WeaviateOASIS.IntegrationTests;

[TestClass]
[DoNotParallelize]
public class WeaviateNativeImportAcceptanceTests
{
    /// <summary>The reader accepts only https public servers; the owned CI container is http on loopback.</summary>
    private sealed class OwnedContainer : DelegatingHandler
    {
        public OwnedContainer() : base(new SocketsHttpHandler()) { }
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            request.RequestUri = new UriBuilder(request.RequestUri!) { Scheme = "http", Host = "127.0.0.1", Port = 18081 }.Uri;
            return base.SendAsync(request, cancellationToken);
        }
    }

    [TestMethod]
    public async Task ImportsAnotherApplicationsDocumentsFromARealServer()
    {
        var key = Environment.GetEnvironmentVariable("OASIS_WEAVIATE_IMPORT_KEY");
        if (key == null) Assert.Inconclusive("Needs the owned container of weaviate-native-import.yml.");
        var index = "NativeImport" + Guid.NewGuid().ToString("N");

        using var http = new HttpClient { BaseAddress = new Uri("http://127.0.0.1:18081") };
        (await http.PostAsync("v1/schema", new StringContent("{\"class\":\"" + index + "\",\"vectorizer\":\"none\",\"properties\":[{\"name\":\"count\",\"dataType\":[\"int\"]}]}",
            Encoding.UTF8, "application/json"))).EnsureSuccessStatusCode();
        var ids = Enumerable.Range(1, 3).Select(n => $"00000000-0000-0000-0000-00000000000{n}").ToArray();
        foreach (var id in ids)
            (await http.PostAsync("v1/objects", new StringContent("{\"class\":\"" + index + "\",\"id\":\"" + id + "\",\"properties\":{\"count\":7}}",
                Encoding.UTF8, "application/json"))).EnsureSuccessStatusCode();

        var reader = new WeaviateOASIS("http://localhost:8080") { NativeConnectionHandler = () => new OwnedContainer() };
        var connection = new NativeConnection(new Dictionary<string, string> { ["url"] = "https://weaviate.invalid/" });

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
        CollectionAssert.AreEquivalent(ids, keys);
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
