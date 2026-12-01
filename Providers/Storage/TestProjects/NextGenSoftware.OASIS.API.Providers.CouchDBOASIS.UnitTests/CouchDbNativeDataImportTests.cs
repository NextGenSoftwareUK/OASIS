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

namespace NextGenSoftware.OASIS.API.Providers.CouchDBOASIS.UnitTests;

[TestClass]
public class CouchDbNativeDataImportTests
{
    private sealed class Server : HttpMessageHandler
    {
        private readonly string _answer;
        private readonly HttpStatusCode _status;
        public readonly List<string> Requests = new();
        public string Authorization;
        public Server(string answer, HttpStatusCode status = HttpStatusCode.OK) { _answer = answer; _status = status; }
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            Requests.Add(request.RequestUri.PathAndQuery);
            Authorization = request.Headers.Authorization?.Scheme;
            return Task.FromResult(new HttpResponseMessage(_status) { Content = new StringContent(_answer, Encoding.UTF8, "application/json") });
        }
    }

    private static NativeConnection Connection(string url = "https://couch.example/", string databases = null)
    {
        var settings = new Dictionary<string, string> { ["url"] = url, ["username"] = "reader", ["password"] = "secret" };
        if (databases != null) settings["databases"] = databases;
        return new NativeConnection(settings);
    }

    private static CouchDBOASIS Reader(Server server) => new CouchDBOASIS { NativeConnectionHandler = () => server };

    [TestMethod]
    public async Task SystemAndOasisDatabasesAreNotSources()
    {
        var server = new Server("[\"_users\",\"_replicator\",\"oasis_holons\",\"oasis_avatars\",\"shop\"]");
        var sources = await Reader(server).ListNativeDataSourcesAsync(Connection());
        Assert.IsFalse(sources.IsError, sources.Message);
        CollectionAssert.AreEqual(new[] { "shop" }, sources.Result.Select(source => source.Name).ToArray());
        Assert.AreEqual("Basic", server.Authorization);
    }

    [TestMethod]
    public async Task PagesByKeyAndKeepsScalarTypes()
    {
        var server = new Server("{\"rows\":[{\"id\":\"_design/x\",\"doc\":{\"_id\":\"_design/x\"}}," +
            "{\"id\":\"a\",\"doc\":{\"_id\":\"a\",\"_rev\":\"1-x\",\"name\":\"Leeds\",\"people\":800000,\"rate\":1.5,\"open\":true,\"tags\":[1,2],\"gone\":null}}," +
            "{\"id\":\"b\",\"doc\":{\"_id\":\"b\"}}]}");
        var page = await Reader(server).ReadNativeRecordsAsync("shop", "_design/x", 2, Connection());
        Assert.IsFalse(page.IsError, page.Message);
        Assert.AreEqual("/shop/_all_docs?include_docs=true&limit=3&startkey=%22_design%2Fx%22", server.Requests.Single());
        var record = page.Result.Records.Single();
        Assert.AreEqual("a", record.NativeKey);
        Assert.IsFalse(record.Fields.ContainsKey("_rev"));
        Assert.AreEqual(800000L, record.Fields["people"]);
        Assert.AreEqual(1.5m, record.Fields["rate"]);
        Assert.AreEqual(true, record.Fields["open"]);
        Assert.AreEqual("[1,2]", record.Fields["tags"]);
        Assert.IsNull(record.Fields["gone"]);
        Assert.AreEqual("b", page.Result.ContinuationToken);
    }

    [TestMethod]
    public async Task ServerFailuresAreErrorsAndUnsafeRequestsNeverReachTheServer()
    {
        var failed = await Reader(new Server("{}", HttpStatusCode.Unauthorized)).ReadNativeRecordsAsync("shop", null, 5, Connection());
        Assert.AreEqual("NATIVE_IMPORT_READ_FAILED", failed.ErrorCode);

        var server = new Server("[]");
        foreach (var (connection, database) in new[] { ((NativeConnection)null, "shop"), (Connection("http://couch.example/"), "shop"),
            (Connection("https://u:p@couch.example/"), "shop"), (Connection(databases: "_users"), "_users"),
            (Connection(), "oasis_holons"), (Connection(), "_users"), (Connection(databases: "shop"), "other") })
        {
            var read = await Reader(server).ReadNativeRecordsAsync(database, null, 5, connection);
            Assert.IsTrue(read.IsError, database);
        }
        Assert.AreEqual(0, server.Requests.Count);
    }
}
