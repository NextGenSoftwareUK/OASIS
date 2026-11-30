#nullable enable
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

namespace NextGenSoftware.OASIS.API.Providers.ClickHouseOASIS.UnitTests;

[TestClass]
public class ClickHouseNativeDataImportTests
{
    private sealed class Server : HttpMessageHandler
    {
        public bool UniqueCheckFails;
        public bool Unique = true;
        public readonly List<string> Statements = new();
        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            var sql = await request.Content!.ReadAsStringAsync(cancellationToken);
            Statements.Add(sql);
            StringAssert.Contains(request.RequestUri!.Query, "readonly=1");
            if (sql.Contains("uniqExact") && UniqueCheckFails) return new HttpResponseMessage(HttpStatusCode.InternalServerError) { Content = new StringContent("timeout") };
            var body = sql.Contains("system.tables") ? "{\"data\":[{\"name\":\"events\",\"total_rows\":\"2\"}]}"
                : sql.Contains("system.columns") ? "{\"data\":[{\"name\":\"id\",\"type\":\"UInt64\",\"k\":1},{\"name\":\"note\",\"type\":\"String\",\"k\":0}]}"
                : sql.Contains("uniqExact") ? "{\"data\":[{\"u\":" + (Unique ? 1 : 0) + "}]}"
                : "{\"data\":[{\"v0\":\"1\",\"t0\":\"1\",\"v1\":\"a\",\"t1\":\"a\"},{\"v0\":\"2\",\"t0\":\"2\",\"v1\":\"b\",\"t1\":\"b\"}]}";
            return new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent(body, Encoding.UTF8, "application/json") };
        }
    }

    private static NativeConnection Connection(string? identity = null, string url = "https://ch.example:8443/")
    {
        var settings = new Dictionary<string, string> { ["url"] = url, ["database"] = "app", ["username"] = "reader" };
        if (identity != null) settings["identity"] = identity;
        return new NativeConnection(settings);
    }

    private static ClickHouseOASIS Reader(Server server) =>
        new ClickHouseOASIS("Host=reader.invalid") { NativeConnectionHandler = () => server };

    [TestMethod]
    public async Task AUniqueSortingKeyIdentifiesRowsAndPagesByIt()
    {
        var server = new Server();
        var page = await Reader(server).ReadNativeRecordsAsync("events", null, 1, Connection());
        Assert.IsFalse(page.IsError, page.Message);
        Assert.AreEqual("key:[\"1\"]", page.Result.Records.Single().NativeKey);
        Assert.AreEqual(1L, page.Result.Records.Single().Fields["id"]);
        var second = await Reader(server).ReadNativeRecordsAsync("events", page.Result.ContinuationToken, 1, Connection());
        Assert.IsFalse(second.IsError, second.Message);
        StringAssert.Contains(server.Statements[^1], "> tuple(CAST({k0:String}, 'UInt64'))");
        Assert.AreEqual(1, server.Statements.Count(sql => sql.Contains("uniqExact")), "The method travels in the token.");
    }

    [TestMethod]
    public async Task ARepeatingOrUnprovenKeyFallsBackToARowHashUnlessKeyWasDemanded()
    {
        foreach (var server in new[] { new Server { Unique = false }, new Server { UniqueCheckFails = true } })
        {
            var page = await Reader(server).ReadNativeRecordsAsync("events", null, 5, Connection());
            Assert.IsFalse(page.IsError, page.Message);
            Assert.IsTrue(page.Result.Records.All(record => record.NativeKey.StartsWith("sha256:") && record.NativeKey.Length == 71));
            StringAssert.Contains(page.Message, "hash");
            var demanded = await Reader(server).ReadNativeRecordsAsync("events", null, 5, Connection("key"));
            Assert.AreEqual("NATIVE_IMPORT_READ_FAILED", demanded.ErrorCode);
        }
        var pinned = new Server();
        var hashed = await Reader(pinned).ReadNativeRecordsAsync("events", null, 5, Connection("hash"));
        Assert.IsTrue(hashed.Result.Records[0].NativeKey.StartsWith("sha256:"));
        Assert.IsFalse(pinned.Statements.Any(sql => sql.Contains("uniqExact")));
    }

    [TestMethod]
    public async Task UnsafeConnectionsNeverReachTheServer()
    {
        var server = new Server();
        foreach (var connection in new[] { null, Connection(url: "http://ch.example/"), Connection("sometimes") })
            Assert.IsTrue((await Reader(server).ReadNativeRecordsAsync("events", null, 5, connection)).IsError);
        Assert.AreEqual(0, server.Statements.Count);
    }
}
