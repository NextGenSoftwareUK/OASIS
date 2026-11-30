#nullable enable
using System.Text;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using NextGenSoftware.OASIS.API.Core.Objects.NativeData;

namespace NextGenSoftware.OASIS.API.Providers.SolrOASIS.IntegrationTests;

[TestClass]
[DoNotParallelize]
public class SolrNativeImportAcceptanceTests
{
    /// <summary>The reader accepts only https public servers; the owned CI container is http on loopback.</summary>
    private sealed class OwnedContainer : DelegatingHandler
    {
        public OwnedContainer() : base(new SocketsHttpHandler()) { }
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            request.RequestUri = new UriBuilder(request.RequestUri!) { Scheme = "http", Host = "127.0.0.1", Port = 18985 }.Uri;
            return base.SendAsync(request, cancellationToken);
        }
    }

    [TestMethod]
    public async Task ImportsAnotherApplicationsDocumentsFromARealServer()
    {
        var core = Environment.GetEnvironmentVariable("OASIS_SOLR_IMPORT_CORE");
        if (core == null) Assert.Inconclusive("Needs the owned container of solr-native-import.yml.");

        using var http = new HttpClient { BaseAddress = new Uri("http://127.0.0.1:18985") };
        (await http.PostAsync($"solr/{core}/update?commit=true",
            new StringContent("[{\"id\":\"a\",\"count_i\":7},{\"id\":\"b\",\"count_i\":7},{\"id\":\"c\",\"count_i\":7}]", Encoding.UTF8, "application/json")))
            .EnsureSuccessStatusCode();

        var reader = new SolrOASIS { NativeConnectionHandler = () => new OwnedContainer() };
        var connection = new NativeConnection(new Dictionary<string, string> { ["url"] = "https://solr.invalid/" });

        var sources = await reader.ListNativeDataSourcesAsync(connection);
        Assert.IsFalse(sources.IsError, sources.Message);
        Assert.IsTrue(sources.Result.Any(source => source.Name == core));

        var keys = new List<string>();
        string? continuation = null;
        var pages = 0;
        do
        {
            var page = await reader.ReadNativeRecordsAsync(core!, continuation, 2, connection);
            Assert.IsFalse(page.IsError, page.Message);
            foreach (var record in page.Result.Records) { keys.Add(record.NativeKey); Assert.IsTrue(record.Fields.ContainsKey("count_i")); }
            continuation = page.Result.ContinuationToken;
            Assert.IsTrue(++pages < 6, "Paging did not finish.");
        } while (continuation != null);
        CollectionAssert.AreEquivalent(new[] { "a", "b", "c" }, keys);
    }
}
