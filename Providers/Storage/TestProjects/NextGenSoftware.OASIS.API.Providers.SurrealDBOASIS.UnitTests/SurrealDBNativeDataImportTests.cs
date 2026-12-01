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

namespace NextGenSoftware.OASIS.API.Providers.SurrealDBOASIS.UnitTests;

[TestClass]
public class SurrealDBNativeDataImportTests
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

    private static NativeConnection Connection(string url = "https://surreal.example/") =>
        new NativeConnection(new Dictionary<string, string> { ["url"] = url, ["namespace"] = "n", ["database"] = "d", ["username"] = "u", ["password"] = "p" });

    private static SurrealDBOASIS Reader(Server server) =>
        new SurrealDBOASIS("http://localhost:8000", "u", "p") { NativeConnectionHandler = () => server };

    [TestMethod]
    public async Task OasisTablesAreNotSources()
    {
        var server = new Server(_ => "[{\"status\":\"OK\",\"result\":{\"tables\":{\"oasis_holons\":\"x\",\"shop\":\"x\"}}}]");
        var sources = await Reader(server).ListNativeDataSourcesAsync(Connection());
        Assert.IsFalse(sources.IsError, sources.Message);
        Assert.AreEqual("shop", sources.Result.Single().Name);
    }

    [TestMethod]
    public async Task PagesByOffsetAndFailedStatementsAreErrors()
    {
        var server = new Server(_ => "[{\"status\":\"OK\",\"result\":[{\"id\":\"shop:a\",\"price\":1.25,\"tags\":[1]}]}]");
        var page = await Reader(server).ReadNativeRecordsAsync("shop", "2", 1, Connection());
        Assert.IsFalse(page.IsError, page.Message);
        Assert.AreEqual("/sql", server.Requests.Single());
        var record = page.Result.Records.Single();
        Assert.AreEqual("shop:a", record.NativeKey);
        Assert.IsFalse(record.Fields.ContainsKey("id"));
        Assert.AreEqual(1.25m, record.Fields["price"]);
        Assert.AreEqual("3", page.Result.ContinuationToken);
        var failed = await Reader(new Server(_ => "[{\"status\":\"ERR\",\"result\":\"no\"}]")).ReadNativeRecordsAsync("shop", null, 1, Connection());
        Assert.AreEqual("NATIVE_IMPORT_READ_FAILED", failed.ErrorCode);
    }

    [TestMethod]
    public async Task FailuresAreErrorsAndUnsafeRequestsNeverReachTheServer()
    {
        var failed = await Reader(new Server(_ => "{}", HttpStatusCode.Forbidden)).ReadNativeRecordsAsync("shop", null, 5, Connection());
        Assert.AreEqual("NATIVE_IMPORT_READ_FAILED", failed.ErrorCode);

        var server = new Server(_ => "{}");
        foreach (var (connection, index, token) in new[] { ((NativeConnection)null, "shop", (string)null),
            (Connection("http://surreal.example/"), "shop", null), (Connection(), "oasis_holons", null),
            (Connection(), "shop`; REMOVE TABLE shop", null), (Connection(), "shop", "-1") })
        {
            var read = await Reader(server).ReadNativeRecordsAsync(index, token, 5, connection);
            Assert.IsTrue(read.IsError, index);
        }
        Assert.AreEqual(0, server.Requests.Count);
    }
}
