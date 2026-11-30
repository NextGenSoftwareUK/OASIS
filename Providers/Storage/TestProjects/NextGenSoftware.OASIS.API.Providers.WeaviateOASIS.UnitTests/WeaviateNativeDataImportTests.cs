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

namespace NextGenSoftware.OASIS.API.Providers.WeaviateOASIS.UnitTests;

[TestClass]
public class WeaviateNativeDataImportTests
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

    private static NativeConnection Connection(string url = "https://weaviate.example/") =>
        new NativeConnection(new Dictionary<string, string> { ["url"] = url, ["apiKey"] = "k" });

    private static WeaviateOASIS Reader(Server server) =>
        new WeaviateOASIS("http://localhost:8080") { NativeConnectionHandler = () => server };

    [TestMethod]
    public async Task OasisClassesAreNotSources()
    {
        var server = new Server(_ => "{\"classes\":[{\"class\":\"OasisHolon\"},{\"class\":\"Shop\"}]}");
        var sources = await Reader(server).ListNativeDataSourcesAsync(Connection());
        Assert.IsFalse(sources.IsError, sources.Message);
        Assert.AreEqual("Shop", sources.Result.Single().Name);
    }

    [TestMethod]
    public async Task PagesAfterTheLastObjectId()
    {
        const string id = "00000000-0000-0000-0000-000000000007";
        var server = new Server(_ => "{\"objects\":[{\"id\":\"" + id + "\",\"properties\":{\"price\":1.25,\"tags\":[1]}}]}");
        var page = await Reader(server).ReadNativeRecordsAsync("Shop", null, 1, Connection());
        Assert.IsFalse(page.IsError, page.Message);
        Assert.AreEqual("/v1/objects?class=Shop&limit=1", server.Requests.Single());
        Assert.AreEqual(1.25m, page.Result.Records.Single().Fields["price"]);
        Assert.AreEqual("[1]", page.Result.Records.Single().Fields["tags"]);
        Assert.AreEqual(id, page.Result.ContinuationToken);
        var last = await Reader(server).ReadNativeRecordsAsync("Shop", id, 5, Connection());
        Assert.AreEqual("/v1/objects?class=Shop&limit=5&after=" + id, server.Requests[1]);
        Assert.IsNull(last.Result.ContinuationToken);
    }

    [TestMethod]
    public async Task FailuresAreErrorsAndUnsafeRequestsNeverReachTheServer()
    {
        var failed = await Reader(new Server(_ => "{}", HttpStatusCode.Forbidden)).ReadNativeRecordsAsync("Shop", null, 5, Connection());
        Assert.AreEqual("NATIVE_IMPORT_READ_FAILED", failed.ErrorCode);

        var server = new Server(_ => "{}");
        foreach (var (connection, index, token) in new[] { ((NativeConnection)null, "Shop", (string)null),
            (Connection("http://weaviate.example/"), "Shop", null), (Connection(), "OasisHolon", null),
            (Connection(), "../keys", null), (Connection(), "Shop", "not-an-id") })
        {
            var read = await Reader(server).ReadNativeRecordsAsync(index, token, 5, connection);
            Assert.IsTrue(read.IsError, index);
        }
        Assert.AreEqual(0, server.Requests.Count);
    }
}
