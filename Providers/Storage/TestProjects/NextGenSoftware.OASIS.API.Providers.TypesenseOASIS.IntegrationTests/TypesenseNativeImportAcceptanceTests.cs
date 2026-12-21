using System.Text;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using NextGenSoftware.OASIS.API.Core.Interfaces;
using NextGenSoftware.OASIS.API.Core.Objects.NativeData;
using NextGenSoftware.OASIS.API.Core.Queries;

namespace NextGenSoftware.OASIS.API.Providers.TypesenseOASIS.IntegrationTests;

[TestClass]
[DoNotParallelize]
public class TypesenseNativeImportAcceptanceTests
{
    /// <summary>The reader accepts only https public servers; the owned CI container is http on loopback.</summary>
    private sealed class OwnedContainer : DelegatingHandler
    {
        public OwnedContainer() : base(new SocketsHttpHandler()) { }
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            request.RequestUri = new UriBuilder(request.RequestUri!) { Scheme = "http", Host = "127.0.0.1", Port = 18109 }.Uri;
            return base.SendAsync(request, cancellationToken);
        }
    }

    [TestMethod]
    public async Task ImportsAnotherApplicationsDocumentsFromARealServer()
    {
        var key = Environment.GetEnvironmentVariable("OASIS_TYPESENSE_IMPORT_KEY");
        if (key == null) Assert.Inconclusive("Needs the owned container of typesense-native-import.yml.");
        var index = "native_import_" + Guid.NewGuid().ToString("N");

        using var http = new HttpClient { BaseAddress = new Uri("http://127.0.0.1:18109") };
        http.DefaultRequestHeaders.Add("X-TYPESENSE-API-KEY", key);
        (await http.PostAsync("collections", new StringContent("{\"name\":\"" + index + "\",\"fields\":[{\"name\":\"count\",\"type\":\"int32\"}]}",
            Encoding.UTF8, "application/json"))).EnsureSuccessStatusCode();
        foreach (var id in new[] { "a", "b", "c" })
            (await http.PostAsync($"collections/{index}/documents",
                new StringContent("{\"id\":\"" + id + "\",\"count\":7}", Encoding.UTF8, "application/json"))).EnsureSuccessStatusCode();

        var reader = new TypesenseOASIS("http://localhost:8108", "unused") { NativeConnectionHandler = () => new OwnedContainer() };
        var connection = new NativeConnection(new Dictionary<string, string> { ["url"] = "https://typesense.invalid/", ["apiKey"] = key! });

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
