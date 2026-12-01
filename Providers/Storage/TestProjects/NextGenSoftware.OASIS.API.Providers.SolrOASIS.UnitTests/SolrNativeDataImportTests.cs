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

namespace NextGenSoftware.OASIS.API.Providers.SolrOASIS.UnitTests;

[TestClass]
public class SolrNativeDataImportTests
{
    private sealed class Server : HttpMessageHandler
    {
        private readonly Func<string, string> _answer;
        private readonly HttpStatusCode _status;
        public readonly List<string> Requests = new();
        public Server(Func<string, string> answer, HttpStatusCode status = HttpStatusCode.OK) { _answer = answer; _status = status; }
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            Requests.Add(request.RequestUri!.PathAndQuery);
            return Task.FromResult(new HttpResponseMessage(_status)
            { Content = new StringContent(_answer(request.RequestUri.PathAndQuery), Encoding.UTF8, "application/json") });
        }
    }

    private static NativeConnection Connection(string url = "https://solr.example/") =>
        new NativeConnection(new Dictionary<string, string> { ["url"] = url });

    private static SolrOASIS Reader(Server server) => new SolrOASIS { NativeConnectionHandler = () => server };

    [TestMethod]
    public async Task StandaloneCoresAndCloudCollectionsAreSourcesWithoutTheOasisOnes()
    {
        foreach (var (mode, listing) in new[] { ("std", "{\"status\":{\"shop\":{},\"oasis_holons\":{}}}"),
            ("solrcloud", "{\"collections\":[\"oasis_avatars\",\"shop\"]}") })
        {
            var sources = await Reader(new Server(path => path.Contains("info/system") ? "{\"mode\":\"" + mode + "\"}" : listing))
                .ListNativeDataSourcesAsync(Connection());
            Assert.IsFalse(sources.IsError, sources.Message);
            Assert.AreEqual("shop", sources.Result.Single().Name);
        }
    }

    [TestMethod]
    public async Task PagesWithTheCursorOverTheUniqueKey()
    {
        var server = new Server(path => path.Contains("uniquekey") ? "{\"uniqueKey\":\"sku\"}"
            : "{\"responseHeader\":{},\"response\":{\"docs\":[{\"sku\":\"a\",\"_version_\":1,\"qty\":3,\"tags\":[\"x\"]}]},\"nextCursorMark\":\"AoE=\"}");
        var page = await Reader(server).ReadNativeRecordsAsync("shop", null, 10, Connection());
        Assert.IsFalse(page.IsError, page.Message);
        Assert.AreEqual("/solr/shop/select?q=*:*&wt=json&sort=sku%20asc&rows=10&cursorMark=%2A", server.Requests[1]);
        var record = page.Result.Records.Single();
        Assert.AreEqual("a", record.NativeKey);
        Assert.IsFalse(record.Fields.ContainsKey("_version_"));
        Assert.AreEqual(3L, record.Fields["qty"]);
        Assert.AreEqual("[\"x\"]", record.Fields["tags"]);
        Assert.AreEqual("AoE=", page.Result.ContinuationToken);
        var last = await Reader(server).ReadNativeRecordsAsync("shop", "AoE=", 10, Connection());
        Assert.IsNull(last.Result.ContinuationToken);
    }

    [TestMethod]
    public async Task PartialAndFailedAnswersAreErrorsAndUnsafeRequestsNeverReachTheServer()
    {
        var partial = await Reader(new Server(path => path.Contains("uniquekey") ? "{\"uniqueKey\":\"id\"}"
            : "{\"responseHeader\":{\"partialResults\":true},\"response\":{\"docs\":[]},\"nextCursorMark\":\"*\"}"))
            .ReadNativeRecordsAsync("shop", null, 5, Connection());
        Assert.AreEqual("NATIVE_IMPORT_READ_FAILED", partial.ErrorCode);
        var denied = await Reader(new Server(_ => "{}", HttpStatusCode.Unauthorized)).ReadNativeRecordsAsync("shop", null, 5, Connection());
        Assert.AreEqual("NATIVE_IMPORT_READ_FAILED", denied.ErrorCode);

        var server = new Server(_ => "{}");
        foreach (var (connection, collection) in new[] { ((NativeConnection?)null, "shop"), (Connection("http://solr.example/"), "shop"),
            (Connection(), "oasis_holons"), (Connection(), "../admin"), (Connection(), "..") })
        {
            var read = await Reader(server).ReadNativeRecordsAsync(collection, null, 5, connection);
            Assert.IsTrue(read.IsError, collection);
        }
        Assert.AreEqual(0, server.Requests.Count);
    }
}
