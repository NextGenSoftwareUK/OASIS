using System.Text;
using System.Text.Json;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using NextGenSoftware.OASIS.API.Core.Objects.NativeData;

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
    }
}
