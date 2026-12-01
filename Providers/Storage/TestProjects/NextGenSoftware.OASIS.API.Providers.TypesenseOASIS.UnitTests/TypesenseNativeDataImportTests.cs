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

namespace NextGenSoftware.OASIS.API.Providers.TypesenseOASIS.UnitTests;

[TestClass]
public class TypesenseNativeDataImportTests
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

    private static NativeConnection Connection(string url = "https://typesense.example/") =>
        new NativeConnection(new Dictionary<string, string> { ["url"] = url, ["apiKey"] = "k" });

    private static TypesenseOASIS Reader(Server server) =>
        new TypesenseOASIS("http://localhost:8108", "unused") { NativeConnectionHandler = () => server };

    [TestMethod]
    public async Task OasisCollectionsAreNotSources()
    {
        var server = new Server(_ => "[{\"name\":\"oasis_holons\"},{\"name\":\"shop\"}]");
        var sources = await Reader(server).ListNativeDataSourcesAsync(Connection());
        Assert.IsFalse(sources.IsError, sources.Message);
        Assert.AreEqual("shop", sources.Result.Single().Name);
    }

    [TestMethod]
    public async Task PagesByNumberWithTheIssuedPageSize()
    {
        var server = new Server(_ => "{\"found\":3,\"hits\":[{\"document\":{\"id\":\"7\",\"price\":1.25,\"tags\":[1]}}]}");
        var first = await Reader(server).ReadNativeRecordsAsync("shop", null, 1, Connection());
        Assert.IsFalse(first.IsError, first.Message);
        Assert.AreEqual("/collections/shop/documents/search?q=*&per_page=1&page=1", server.Requests.Single());
        var record = first.Result.Records.Single();
        Assert.AreEqual("7", record.NativeKey);
        Assert.AreEqual(1.25m, record.Fields["price"]);
        Assert.AreEqual("[1]", record.Fields["tags"]);
        Assert.AreEqual("2:1", first.Result.ContinuationToken);
        await Reader(server).ReadNativeRecordsAsync("shop", "2:1", 100, Connection());
        Assert.AreEqual("/collections/shop/documents/search?q=*&per_page=1&page=2", server.Requests[1]);
        var cut = await Reader(new Server(_ => "{\"found\":3,\"search_cutoff\":true,\"hits\":[]}")).ReadNativeRecordsAsync("shop", null, 1, Connection());
        Assert.AreEqual("NATIVE_IMPORT_READ_FAILED", cut.ErrorCode);
    }

    [TestMethod]
    public async Task FailuresAreErrorsAndUnsafeRequestsNeverReachTheServer()
    {
        var failed = await Reader(new Server(_ => "{}", HttpStatusCode.Forbidden)).ReadNativeRecordsAsync("shop", null, 5, Connection());
        Assert.AreEqual("NATIVE_IMPORT_READ_FAILED", failed.ErrorCode);

        var server = new Server(_ => "{}");
        foreach (var (connection, index, token) in new[] { ((NativeConnection)null, "shop", (string)null),
            (Connection("http://typesense.example/"), "shop", null), (Connection(), "oasis_holons", null),
            (Connection(), "../keys", null), (Connection(), "shop", "2:9999") })
        {
            var read = await Reader(server).ReadNativeRecordsAsync(index, token, 5, connection);
            Assert.IsTrue(read.IsError, index);
        }
        Assert.AreEqual(0, server.Requests.Count);
    }
}
