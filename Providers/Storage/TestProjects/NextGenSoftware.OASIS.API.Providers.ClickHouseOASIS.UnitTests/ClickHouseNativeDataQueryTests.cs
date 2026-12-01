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
using NextGenSoftware.OASIS.API.Core.Queries;

namespace NextGenSoftware.OASIS.API.Providers.ClickHouseOASIS.UnitTests;

[TestClass]
public class ClickHouseNativeDataQueryTests
{
    private sealed class Server : HttpMessageHandler
    {
        public bool Unique = true;
        public string Query = "";
        public string Sql = "";
        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            var sql = await request.Content!.ReadAsStringAsync(cancellationToken);
            var body = sql.Contains("system.tables") ? "{\"data\":[{\"name\":\"people\",\"total_rows\":\"1\"}]}"
                : sql.Contains("system.columns") ? "{\"data\":[{\"name\":\"id\",\"type\":\"Int64\",\"k\":1},{\"name\":\"name\",\"type\":\"Nullable(String)\",\"k\":0}]}"
                : sql.Contains("uniqExact") ? "{\"data\":[{\"u\":" + (Unique ? 1 : 0) + "}]}"
                : "{\"data\":[{\"k0\":\"7\",\"v0\":\"Ada\"}]}";
            if (sql.Contains(" WHERE ") && !sql.Contains("system.")) { Sql = sql; Query = Uri.UnescapeDataString(request.RequestUri!.Query); }
            return new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent(body, Encoding.UTF8, "application/json") };
        }
    }

    private static NativeConnection Connection() => new(new Dictionary<string, string>
    { ["url"] = "https://ch.example:8443/", ["database"] = "app", ["username"] = "reader" });

    private static ClickHouseOASIS Reader(Server server) =>
        new ClickHouseOASIS("Host=reader.invalid") { NativeConnectionHandler = () => server };

    [TestMethod]
    public async Task LiteralsTravelAsParametersAndRowsShareTheImportKey()
    {
        var server = new Server();
        var found = await Reader(server).QueryNativeRecordsAsync("people", "name", "a'; DROP TABLE people --\tx", new[] { "name" }, 5, Connection());
        Assert.IsFalse(found.IsError, found.Message);
        Assert.AreEqual("key:[\"7\"]", found.Result.Single().NativeKey);
        StringAssert.Contains(server.Sql, "`name` = {m0:String}");
        Assert.IsFalse(server.Sql.Contains("DROP"), "A literal reached the statement.");
        StringAssert.Contains(server.Query, "param_m0=a'; DROP TABLE people --\\tx");
        StringAssert.Contains(server.Sql, "ORDER BY `id` LIMIT 5");
    }

    [TestMethod]
    public async Task AMismatchedLiteralTypeMatchesNothingAndStringInequalityKeepsNulls()
    {
        var server = new Server();
        await Reader(server).QueryNativePredicateRecordsAsync("people", new[]
        {
            new NativeRecordFilter("id", CosmicQueryComparisonOperator.Equal, "7"),
            new NativeRecordFilter("name", CosmicQueryComparisonOperator.NotEqual, "Ada")
        }, new[] { "name" }, 5, Connection());
        StringAssert.Contains(server.Sql, "WHERE 0 AND (`name` != {m1:String} OR isNull(`name`))");
    }

    [TestMethod]
    public async Task HashIdentifiedTablesAndUnboundedRequestsAreRefused()
    {
        var repeated = await Reader(new Server { Unique = false }).QueryNativeRecordsAsync("people", "name", "a", new[] { "name" }, 5, Connection());
        Assert.AreEqual("NATIVE_QUERY_INVALID", repeated.ErrorCode);
        var tooMany = await Reader(new Server()).QueryNativeRecordsAsync("people", "name", "a", new[] { "name" }, 101, Connection());
        Assert.AreEqual("NATIVE_QUERY_INVALID", tooMany.ErrorCode);
        var anonymous = await Reader(new Server()).QueryNativeRecordsAsync("people", "name", "a", new[] { "name" }, 5);
        Assert.AreEqual("NATIVE_QUERY_INVALID", anonymous.ErrorCode);
    }
}
