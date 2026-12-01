using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using NextGenSoftware.OASIS.API.Core.Objects.NativeData;

namespace NextGenSoftware.OASIS.API.Providers.CouchDBOASIS.IntegrationTests;

[TestClass]
[DoNotParallelize]
public class CouchDbNativeImportAcceptanceTests
{
    /// <summary>The reader accepts only https public servers; the owned CI container is http on loopback.</summary>
    private sealed class OwnedContainer : DelegatingHandler
    {
        public OwnedContainer() : base(new SocketsHttpHandler()) { }
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            request.RequestUri = new UriBuilder(request.RequestUri!) { Scheme = "http", Host = "127.0.0.1", Port = 15984 }.Uri;
            return base.SendAsync(request, cancellationToken);
        }
    }

    [TestMethod]
    public async Task ImportsAnotherApplicationsDocumentsFromARealServer()
    {
        var state = Environment.GetEnvironmentVariable("COSMIC_COUCHDB_ROOT") ?? throw new InvalidOperationException("Use retained native runner.");
        using var credentials = JsonDocument.Parse(File.ReadAllText(Path.Combine(state, "credentials.json")));
        var user = credentials.RootElement.GetProperty("username").GetString()!;
        var password = credentials.RootElement.GetProperty("password").GetString()!;
        var database = "native_import_" + Guid.NewGuid().ToString("N");

        using var http = new HttpClient { BaseAddress = new Uri("http://127.0.0.1:15984") };
        http.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Basic", Convert.ToBase64String(Encoding.UTF8.GetBytes(user + ":" + password)));
        (await http.PutAsync(database, null)).EnsureSuccessStatusCode();
        try
        {
            foreach (var id in new[] { "a", "b", "c", "_design/app" })
                (await http.PutAsync(database + "/" + id, new StringContent("{\"name\":\"" + id.Replace("/", "-") + "\",\"count\":7}", Encoding.UTF8, "application/json"))).EnsureSuccessStatusCode();

            var reader = new CouchDBOASIS { NativeConnectionHandler = () => new OwnedContainer() };
            var connection = new NativeConnection(new Dictionary<string, string> { ["url"] = "https://couch.invalid/", ["username"] = user, ["password"] = password });

            var sources = await reader.ListNativeDataSourcesAsync(connection);
            Assert.IsFalse(sources.IsError, sources.Message);
            Assert.IsTrue(sources.Result.Any(source => source.Name == database));
            Assert.IsFalse(sources.Result.Any(source => source.Name.StartsWith('_')));

            var keys = new List<string>();
            string? continuation = null;
            var pages = 0;
            do
            {
                var page = await reader.ReadNativeRecordsAsync(database, continuation, 2, connection);
                Assert.IsFalse(page.IsError, page.Message);
                foreach (var record in page.Result.Records) { keys.Add(record.NativeKey); Assert.AreEqual(7L, record.Fields["count"]); }
                continuation = page.Result.ContinuationToken;
                Assert.IsTrue(++pages < 5, "Paging did not finish.");
            } while (continuation != null);
            CollectionAssert.AreEquivalent(new[] { "a", "b", "c" }, keys);
        }
        finally { (await http.DeleteAsync(database)).EnsureSuccessStatusCode(); }
    }
}
