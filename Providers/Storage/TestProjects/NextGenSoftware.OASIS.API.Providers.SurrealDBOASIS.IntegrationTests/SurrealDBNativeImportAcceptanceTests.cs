using System.Net.Http.Headers;
using System.Text;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using NextGenSoftware.OASIS.API.Core.Objects.NativeData;

namespace NextGenSoftware.OASIS.API.Providers.SurrealDBOASIS.IntegrationTests;

[TestClass]
[DoNotParallelize]
public class SurrealDBNativeImportAcceptanceTests
{
    /// <summary>The reader accepts only https public servers; the owned CI container is http on loopback.</summary>
    private sealed class OwnedContainer : DelegatingHandler
    {
        public OwnedContainer() : base(new SocketsHttpHandler()) { }
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            request.RequestUri = new UriBuilder(request.RequestUri!) { Scheme = "http", Host = "127.0.0.1", Port = 18001 }.Uri;
            return base.SendAsync(request, cancellationToken);
        }
    }

    [TestMethod]
    public async Task ImportsAnotherApplicationsDocumentsFromARealServer()
    {
        var key = Environment.GetEnvironmentVariable("OASIS_SURREALDB_IMPORT_KEY");
        if (key == null) Assert.Inconclusive("Needs the owned container of surrealdb-native-import.yml.");
        var index = "native_import_" + Guid.NewGuid().ToString("N");

        using var http = new HttpClient { BaseAddress = new Uri("http://127.0.0.1:18001") };
        http.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Basic", Convert.ToBase64String(Encoding.UTF8.GetBytes("root:" + key)));
        http.DefaultRequestHeaders.Accept.Add(new MediaTypeWithQualityHeaderValue("application/json"));
        http.DefaultRequestHeaders.Add("surreal-ns", "import");
        http.DefaultRequestHeaders.Add("surreal-db", "import");
        var seeded = await http.PostAsync("sql", new StringContent(
            $"DEFINE NAMESPACE IF NOT EXISTS import; DEFINE DATABASE IF NOT EXISTS import; CREATE {index}:a SET count = 7; CREATE {index}:b SET count = 7; CREATE {index}:c SET count = 7;",
            Encoding.UTF8, "text/plain"));
        seeded.EnsureSuccessStatusCode();
        StringAssert.DoesNotMatch(await seeded.Content.ReadAsStringAsync(), new System.Text.RegularExpressions.Regex("\"ERR\""));

        var reader = new SurrealDBOASIS("http://localhost:8000", "u", "p") { NativeConnectionHandler = () => new OwnedContainer() };
        var connection = new NativeConnection(new Dictionary<string, string> { ["url"] = "https://surreal.invalid/", ["namespace"] = "import", ["database"] = "import", ["username"] = "root", ["password"] = key! });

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
        CollectionAssert.AreEquivalent(new[] { index + ":a", index + ":b", index + ":c" }, keys);
    }
}
