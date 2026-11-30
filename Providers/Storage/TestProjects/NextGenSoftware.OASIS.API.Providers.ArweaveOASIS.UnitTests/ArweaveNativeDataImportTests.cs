using System;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using NextGenSoftware.OASIS.API.Core.Objects.NativeData;

namespace NextGenSoftware.OASIS.API.Providers.ArweaveOASIS.UnitTests;

[TestClass]
public class ArweaveNativeDataImportTests
{
    private const string Owner = "AAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAAA";

    private sealed class Gateway : HttpMessageHandler
    {
        private readonly HttpStatusCode _status;
        private readonly string _answer;
        public string Requested;
        public string Body;
        public Gateway(string answer, HttpStatusCode status = HttpStatusCode.OK) { _answer = answer; _status = status; }
        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            Requested = request.RequestUri.AbsoluteUri;
            Body = await request.Content.ReadAsStringAsync(cancellationToken);
            return new HttpResponseMessage(_status) { Content = new StringContent(_answer, Encoding.UTF8, "application/json") };
        }
    }

    private static NativeConnection Connection(string url = "https://gateway.example/", string owners = Owner) =>
        new NativeConnection(new System.Collections.Generic.Dictionary<string, string> { ["gatewayUrl"] = url, ["owners"] = owners });

    private static ArweaveOASIS Reader(Gateway gateway) => new ArweaveOASIS { NativeConnectionHandler = () => gateway };

    private static string Page(bool more) => "{\"data\":{\"transactions\":{\"pageInfo\":{\"hasNextPage\":" + (more ? "true" : "false") +
        "},\"edges\":[{\"cursor\":\"c1\",\"node\":{\"id\":\"tx1\",\"tags\":[{\"name\":\"App-Name\",\"value\":\"demo\"}],\"data\":{\"size\":\"12\",\"type\":\"text/plain\"},\"block\":{\"height\":5,\"timestamp\":100}}}," +
        "{\"cursor\":\"c2\",\"node\":{\"id\":\"tx2\",\"tags\":[],\"data\":{\"size\":\"0\",\"type\":null},\"block\":null}}]}}}";

    [TestMethod]
    public async Task ReadsHeadersAndContinuesFromTheGatewayCursor()
    {
        var gateway = new Gateway(Page(true));
        var page = await Reader(gateway).ReadNativeRecordsAsync(Owner, "c0", 500, Connection());
        Assert.IsFalse(page.IsError, page.Message);
        Assert.AreEqual("https://gateway.example/graphql", gateway.Requested);
        StringAssert.Contains(gateway.Body, "\"first\":100");
        StringAssert.Contains(gateway.Body, "\"after\":\"c0\"");
        CollectionAssert.AreEqual(new[] { "tx1", "tx2" }, page.Result.Records.Select(record => record.NativeKey).ToArray());
        Assert.AreEqual(12L, page.Result.Records[0].Fields["dataSize"]);
        Assert.AreEqual(5L, page.Result.Records[0].Fields["blockHeight"]);
        Assert.IsNull(page.Result.Records[1].Fields["blockHeight"]);
        Assert.AreEqual("c2", page.Result.ContinuationToken);
        Assert.IsNull((await Reader(new Gateway(Page(false))).ReadNativeRecordsAsync(Owner, null, 10, Connection())).Result.ContinuationToken);
    }

    [TestMethod]
    public async Task EachWalletIsASource()
    {
        var sources = await Reader(new Gateway("")).ListNativeDataSourcesAsync(Connection());
        Assert.IsFalse(sources.IsError, sources.Message);
        Assert.AreEqual(Owner, sources.Result.Single().Name);
    }

    [TestMethod]
    public async Task GatewayFailuresAreErrorsNotEmptyPages()
    {
        foreach (var gateway in new[] { new Gateway("{\"errors\":[{\"message\":\"x\"}]}"), new Gateway("down", HttpStatusCode.BadGateway), new Gateway("<html>") })
        {
            var page = await Reader(gateway).ReadNativeRecordsAsync(Owner, null, 10, Connection());
            Assert.IsTrue(page.IsError);
            Assert.AreEqual("NATIVE_IMPORT_READ_FAILED", page.ErrorCode);
        }
    }

    [TestMethod]
    public async Task UnsafeOrIncompleteConnectionsAreRefusedBeforeAnyRequest()
    {
        var gateway = new Gateway(Page(false));
        foreach (var connection in new[] { null, Connection("http://gateway.example/"), Connection("https://user:pw@gateway.example/"),
            Connection("https://gateway.example/path"), Connection(owners: "not-a-wallet") })
        {
            var page = await Reader(gateway).ReadNativeRecordsAsync(Owner, null, 10, connection);
            Assert.IsTrue(page.IsError);
            Assert.AreEqual("NATIVE_IMPORT_UNAVAILABLE", page.ErrorCode);
        }
        Assert.IsNull(gateway.Requested);
    }
}
