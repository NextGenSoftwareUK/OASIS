using System.Text;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using NextGenSoftware.OASIS.API.Core.Objects.NativeData;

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
    }
}
