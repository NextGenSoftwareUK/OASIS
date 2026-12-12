using System;
using System.Collections.Generic;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using NextGenSoftware.OASIS.API.Core.Objects.NativeData;

namespace NextGenSoftware.OASIS.API.Providers.ChromaOASIS.UnitTests;

[TestClass]
public class ChromaNativeDataImportTests
{
    private sealed class Server : HttpMessageHandler
    {
        private readonly Func<string, string> _answer;
        private readonly HttpStatusCode _status;
        public readonly List<string> Requests = new();
        public Server(Func<string, string> answer, HttpStatusCode status = HttpStatusCode.OK) { _answer = answer; _status = status; }
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            Requests.Add(request.RequestUri.PathAndQuery);
            return Task.FromResult(new HttpResponseMessage(_status)
            { Content = new StringContent(_answer(request.RequestUri.PathAndQuery), Encoding.UTF8, "application/json") });
        }
    }

    private static NativeConnection Connection(string url = "https://chroma.example/") =>
        new NativeConnection(new Dictionary<string, string> { ["url"] = url, ["token"] = "k" });

    private static ChromaOASIS Reader(Server server) =>
        new ChromaOASIS("http://localhost:8000") { NativeConnectionHandler = () => server };

    private const string Listing = "[{\"name\":\"shop\",\"id\":\"00000000-0000-0000-0000-000000000001\"},{\"name\":\"oasis_holons\",\"id\":\"00000000-0000-0000-0000-000000000002\"}]";

    [TestMethod]
    public async Task OasisCollectionsAreNotSources()
    {
        var sources = await Reader(new Server(_ => Listing)).ListNativeDataSourcesAsync(Connection());
        Assert.IsFalse(sources.IsError, sources.Message);
        Assert.AreEqual("shop", sources.Result.Single().Name);
    }

    [TestMethod]
    public async Task PagesItemsWithMetadataAndDocument()
    {
        var server = new Server(path => path.EndsWith("/get") ? "{\"ids\":[\"a\"],\"metadatas\":[{\"price\":1.25}],\"documents\":[\"text\"]}" : Listing);
        var page = await Reader(server).ReadNativeRecordsAsync("shop", "2", 1, Connection());
        Assert.IsFalse(page.IsError, page.Message);
        Assert.AreEqual("/api/v2/tenants/default_tenant/databases/default_database/collections/00000000-0000-0000-0000-000000000001/get", server.Requests[1]);
        var record = page.Result.Records.Single();
        Assert.AreEqual("a", record.NativeKey);
        Assert.AreEqual(1.25m, record.Fields["price"]);
        Assert.AreEqual("text", record.Fields["document"]);
        Assert.AreEqual("3", page.Result.ContinuationToken);
    }

    [TestMethod]
    public async Task FailuresAreErrorsAndUnsafeRequestsNeverReachTheServer()
    {
        var failed = await Reader(new Server(_ => "{}", HttpStatusCode.Forbidden)).ReadNativeRecordsAsync("shop", null, 5, Connection());
        Assert.AreEqual("NATIVE_IMPORT_READ_FAILED", failed.ErrorCode);

        var server = new Server(_ => "{}");
        foreach (var (connection, index, token) in new[] { ((NativeConnection)null, "shop", (string)null),
            (Connection("http://chroma.example/"), "shop", null), (Connection(), "oasis_holons", null),
            (Connection(), "../keys", null), (Connection(), "shop", "-1") })
        {
            var read = await Reader(server).ReadNativeRecordsAsync(index, token, 5, connection);
            Assert.IsTrue(read.IsError, index);
        }
        Assert.AreEqual(0, server.Requests.Count);
    }
}
