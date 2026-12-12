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

namespace NextGenSoftware.OASIS.API.Providers.QdrantOASIS.UnitTests;

[TestClass]
public class QdrantNativeDataImportTests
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

    private static NativeConnection Connection(string url = "https://qdrant.example/") =>
        new NativeConnection(new Dictionary<string, string> { ["url"] = url, ["apiKey"] = "k" });

    private static QdrantOASIS Reader(Server server) =>
        new QdrantOASIS("http://localhost:6333") { NativeConnectionHandler = () => server };

    [TestMethod]
    public async Task OasisCollectionsAreNotSources()
    {
        var server = new Server(_ => "{\"result\":{\"collections\":[{\"name\":\"oasis_holons\"},{\"name\":\"shop\"}]}}");
        var sources = await Reader(server).ListNativeDataSourcesAsync(Connection());
        Assert.IsFalse(sources.IsError, sources.Message);
        Assert.AreEqual("shop", sources.Result.Single().Name);
    }

    [TestMethod]
    public async Task ScrollsFromTheOffsetQdrantReturned()
    {
        var server = new Server(_ => "{\"result\":{\"points\":[{\"id\":7,\"payload\":{\"price\":1.25,\"tags\":[1]}},{\"id\":8}],\"next_page_offset\":9}}");
        var page = await Reader(server).ReadNativeRecordsAsync("shop", "7", 2, Connection());
        Assert.IsFalse(page.IsError, page.Message);
        Assert.AreEqual("/collections/shop/points/scroll", server.Requests.Single());
        CollectionAssert.AreEqual(new[] { "7", "8" }, page.Result.Records.Select(record => record.NativeKey).ToArray());
        Assert.AreEqual(1.25m, page.Result.Records[0].Fields["price"]);
        Assert.AreEqual("[1]", page.Result.Records[0].Fields["tags"]);
        Assert.AreEqual(0, page.Result.Records[1].Fields.Count);
        Assert.AreEqual("9", page.Result.ContinuationToken);
        var last = await Reader(new Server(_ => "{\"result\":{\"points\":[],\"next_page_offset\":null}}")).ReadNativeRecordsAsync("shop", null, 2, Connection());
        Assert.IsNull(last.Result.ContinuationToken);
    }

    [TestMethod]
    public async Task FailuresAreErrorsAndUnsafeRequestsNeverReachTheServer()
    {
        var failed = await Reader(new Server(_ => "{}", HttpStatusCode.Forbidden)).ReadNativeRecordsAsync("shop", null, 5, Connection());
        Assert.AreEqual("NATIVE_IMPORT_READ_FAILED", failed.ErrorCode);

        var server = new Server(_ => "{}");
        foreach (var (connection, index, token) in new[] { ((NativeConnection)null, "shop", (string)null),
            (Connection("http://qdrant.example/"), "shop", null), (Connection(), "oasis_holons", null),
            (Connection(), "../keys", null), (Connection(), "shop", "-1") })
        {
            var read = await Reader(server).ReadNativeRecordsAsync(index, token, 5, connection);
            Assert.IsTrue(read.IsError, index);
        }
        Assert.AreEqual(0, server.Requests.Count);
    }
}
