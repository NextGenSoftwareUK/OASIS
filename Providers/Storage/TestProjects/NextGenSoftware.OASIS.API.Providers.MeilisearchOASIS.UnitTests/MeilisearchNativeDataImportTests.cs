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

namespace NextGenSoftware.OASIS.API.Providers.MeilisearchOASIS.UnitTests;

[TestClass]
public class MeilisearchNativeDataImportTests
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

    private static NativeConnection Connection(string url = "https://meili.example/") =>
        new NativeConnection(new Dictionary<string, string> { ["url"] = url, ["apiKey"] = "k" });

    private static MeilisearchOASIS Reader(Server server) =>
        new MeilisearchOASIS("http://localhost:7700") { NativeConnectionHandler = () => server };

    [TestMethod]
    public async Task OasisIndexesAreNotSources()
    {
        var server = new Server(_ => "{\"results\":[{\"uid\":\"oasis_holons\"},{\"uid\":\"shop\"}],\"total\":2}");
        var sources = await Reader(server).ListNativeDataSourcesAsync(Connection());
        Assert.IsFalse(sources.IsError, sources.Message);
        Assert.AreEqual("shop", sources.Result.Single().Name);
    }

    [TestMethod]
    public async Task PagesByOffsetAndKeysByPrimaryKey()
    {
        var server = new Server(path => path == "/indexes/shop" ? "{\"uid\":\"shop\",\"primaryKey\":\"sku\"}"
            : "{\"results\":[{\"sku\":7,\"name\":\"Pen\",\"price\":1.25,\"tags\":[1]}],\"total\":3}");
        var page = await Reader(server).ReadNativeRecordsAsync("shop", "1", 1, Connection());
        Assert.IsFalse(page.IsError, page.Message);
        Assert.AreEqual("/indexes/shop/documents?limit=1&offset=1", server.Requests[1]);
        var record = page.Result.Records.Single();
        Assert.AreEqual("7", record.NativeKey);
        Assert.AreEqual(1.25m, record.Fields["price"]);
        Assert.AreEqual("[1]", record.Fields["tags"]);
        Assert.AreEqual("2", page.Result.ContinuationToken);
    }

    [TestMethod]
    public async Task FailuresAreErrorsAndUnsafeRequestsNeverReachTheServer()
    {
        var failed = await Reader(new Server(_ => "{}", HttpStatusCode.Forbidden)).ReadNativeRecordsAsync("shop", null, 5, Connection());
        Assert.AreEqual("NATIVE_IMPORT_READ_FAILED", failed.ErrorCode);

        var server = new Server(_ => "{}");
        foreach (var (connection, index, token) in new[] { ((NativeConnection)null, "shop", (string)null),
            (Connection("http://meili.example/"), "shop", null), (Connection(), "oasis_holons", null),
            (Connection(), "../keys", null), (Connection(), "shop", "-1") })
        {
            var read = await Reader(server).ReadNativeRecordsAsync(index, token, 5, connection);
            Assert.IsTrue(read.IsError, index);
        }
        Assert.AreEqual(0, server.Requests.Count);
    }
}
