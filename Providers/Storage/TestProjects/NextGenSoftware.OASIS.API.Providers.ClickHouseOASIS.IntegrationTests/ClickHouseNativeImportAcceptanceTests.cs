#nullable enable
using System.Net.Http.Headers;
using System.Text;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using NextGenSoftware.OASIS.API.Core.Objects.NativeData;
using NextGenSoftware.OASIS.API.Core.Queries;

namespace NextGenSoftware.OASIS.API.Providers.ClickHouseOASIS.IntegrationTests;

[TestClass]
[DoNotParallelize]
public class ClickHouseNativeImportAcceptanceTests
{
    /// <summary>The reader accepts only https public servers; the owned CI container is http on loopback.</summary>
    private sealed class OwnedContainer : DelegatingHandler
    {
        public OwnedContainer() : base(new SocketsHttpHandler()) { }
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            request.RequestUri = new UriBuilder(request.RequestUri!) { Scheme = "http", Host = "127.0.0.1", Port = 18124 }.Uri;
            return base.SendAsync(request, cancellationToken);
        }
    }

    [TestMethod]
    public async Task ImportsByUniqueKeyAndByRowHashFromARealServer()
    {
        var password = Environment.GetEnvironmentVariable("OASIS_CLICKHOUSE_IMPORT_PASSWORD");
        if (password == null) Assert.Inconclusive("Needs the owned container of native-import-clickhouse.yml.");
        using var http = new HttpClient { BaseAddress = new Uri("http://127.0.0.1:18124") };
        http.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Basic", Convert.ToBase64String(Encoding.UTF8.GetBytes("default:" + password)));
        async Task Execute(string sql)
        {
            var response = await http.PostAsync("/", new StringContent(sql));
            Assert.IsTrue(response.IsSuccessStatusCode, await response.Content.ReadAsStringAsync());
        }
        var database = "native_import_" + Guid.NewGuid().ToString("N");
        await Execute($"CREATE DATABASE {database}");
        await Execute($"CREATE TABLE {database}.keyed (id UInt64, name String, price Decimal(10,2), at DateTime64(3,'UTC'), tags Array(String)) ENGINE = MergeTree ORDER BY (id, at)");
        await Execute($"INSERT INTO {database}.keyed VALUES (1,'a',1.50,'2026-01-01 00:00:00.123',['x']),(2,'b',2,'2026-01-01 00:00:00',[]),(9007199254740993,'c',3,'2026-01-02 00:00:00',[])");
        await Execute($"CREATE TABLE {database}.repeated (kind String, n Nullable(Int32)) ENGINE = MergeTree ORDER BY kind");
        await Execute($"INSERT INTO {database}.repeated VALUES ('a',1),('a',2),('a',2),('b',NULL)");

        var reader = new ClickHouseOASIS("Host=reader.invalid") { NativeConnectionHandler = () => new OwnedContainer() };
        var connection = new NativeConnection(new Dictionary<string, string>
        { ["url"] = "https://clickhouse.invalid/", ["database"] = database, ["username"] = "default", ["password"] = password! });

        var sources = await reader.ListNativeDataSourcesAsync(connection);
        Assert.IsFalse(sources.IsError, sources.Message);
        CollectionAssert.AreEquivalent(new[] { "keyed", "repeated" }, sources.Result.Select(source => source.Name).ToArray());

        async Task<List<NativeRecord>> ReadAll(string table)
        {
            var records = new List<NativeRecord>();
            string? token = null;
            var pages = 0;
            do
            {
                var page = await reader.ReadNativeRecordsAsync(table, token, 1, connection);
                Assert.IsFalse(page.IsError, page.Message);
                records.AddRange(page.Result.Records);
                token = page.Result.ContinuationToken;
                Assert.IsTrue(++pages < 10, "Paging did not finish.");
            } while (token != null);
            return records;
        }

        var keyed = await ReadAll("keyed");
        Assert.AreEqual(3, keyed.Select(record => record.NativeKey).Distinct().Count());
        Assert.IsTrue(keyed.All(record => record.NativeKey.StartsWith("key:")));
        Assert.IsTrue(keyed.Any(record => (long)record.Fields["id"] == 9007199254740993L));

        var repeated = await ReadAll("repeated");
        Assert.AreEqual(4, repeated.Count);
        Assert.IsTrue(repeated.All(record => record.NativeKey.StartsWith("sha256:")));
        Assert.AreEqual(3, repeated.Select(record => record.NativeKey).Distinct().Count(), "Exact duplicates share an identity.");
        CollectionAssert.AreEqual(repeated.Select(record => record.NativeKey).ToArray(), (await ReadAll("repeated")).Select(record => record.NativeKey).ToArray());

        await Execute($"CREATE TABLE {database}.people (id Int64, name Nullable(String), score Float64, active Bool, joined DateTime64(3,'UTC')) ENGINE = MergeTree ORDER BY id");
        await Execute($"INSERT INTO {database}.people VALUES (1,'Ada',1.5,true,'2026-01-02 00:00:00'),(2,'Ada ',2,false,'2025-01-01 00:00:00'),(3,NULL,inf,true,'2026-02-01 00:00:00'),(10,'\xF0\x9F\x98\x80x\ty',5,false,'2025-01-01 00:00:00')");
        async Task Matches(string expected, params NativeRecordFilter[] filters)
        {
            var found = await reader.QueryNativePredicateRecordsAsync("people", filters, new[] { "id" }, 50, connection);
            Assert.IsFalse(found.IsError, found.Message);
            Assert.AreEqual(expected, string.Join(",", found.Result.Select(record => record.Fields["id"])),
                $"{filters[0].Field} {filters[0].Function} {filters[0].Operator} {filters[0].Value}");
        }
        NativeRecordFilter F(string field, CosmicQueryComparisonOperator operation, object value,
            NativeRecordFunction function = NativeRecordFunction.None) => new(field, operation, value, function);
        const CosmicQueryComparisonOperator Equal = CosmicQueryComparisonOperator.Equal;
        const CosmicQueryComparisonOperator NotEqual = CosmicQueryComparisonOperator.NotEqual;
        await Matches("1", F("name", Equal, "Ada"));
        await Matches("2,3,10", F("name", NotEqual, "Ada"));
        await Matches("1,2", F("name", Equal, "Ad", NativeRecordFunction.StartsWith));
        await Matches("2", F("name", Equal, "a ", NativeRecordFunction.EndsWith));
        await Matches("10", F("name", Equal, "	y", NativeRecordFunction.Contains));
        await Matches("10", F("name", Equal, 5L, NativeRecordFunction.Utf16Length));
        await Matches("1,3", F("active", Equal, true));
        await Matches("2,10", F("score", CosmicQueryComparisonOperator.GreaterThan, 1.6));
        await Matches("3,10", F("id", CosmicQueryComparisonOperator.GreaterThan, 2));
        await Matches("1,3", F("joined", CosmicQueryComparisonOperator.GreaterThan, new DateTime(2026, 1, 1, 0, 0, 0, DateTimeKind.Utc)));
        await Matches("", F("id", Equal, "1"));
        var hashed = await reader.QueryNativeRecordsAsync("repeated", "kind", "a", new[] { "kind" }, 5, connection);
        Assert.AreEqual("NATIVE_QUERY_INVALID", hashed.ErrorCode);

        await Execute($"DROP DATABASE {database}");
    }
}
