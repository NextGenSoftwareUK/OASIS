using Microsoft.VisualStudio.TestTools.UnitTesting;
using NextGenSoftware.OASIS.API.Core.Objects.NativeData;
using NextGenSoftware.OASIS.API.Core.Queries;

namespace NextGenSoftware.OASIS.API.Providers.QuestDBOASIS.IntegrationTests;

/// <summary>Native data import against a disposable QuestDB (OASIS_QUESTDB_NATIVE_IMPORT=1, REST on 127.0.0.1:19000).</summary>
[TestClass]
[DoNotParallelize]
public class QuestDbNativeDataImportTests
{
    private const string Url = "http://127.0.0.1:19000/";
    private readonly string _keyed = "native" + Guid.NewGuid().ToString("N");
    private readonly string _plain = "plain" + Guid.NewGuid().ToString("N");

    private NativeConnection Connection() => new() { ["url"] = Url, ["tables"] = _keyed + "," + _plain };

    [TestMethod]
    public async Task ImportsAnotherApplicationsRows()
    {
        if (Environment.GetEnvironmentVariable("OASIS_QUESTDB_NATIVE_IMPORT") != "1") Assert.Inconclusive("No disposable QuestDB configured.");
        using var admin = new HttpClient { BaseAddress = new Uri(Url) };
        async Task<string> Sql(string sql)
        {
            using var response = await admin.GetAsync("exec?query=" + Uri.EscapeDataString(sql));
            var text = await response.Content.ReadAsStringAsync();
            Assert.IsTrue(response.IsSuccessStatusCode, text);
            return text;
        }
        await Sql($"CREATE TABLE {_keyed} (ts TIMESTAMP, id SYMBOL, price DOUBLE, qty LONG, ok BOOLEAN) TIMESTAMP(ts) PARTITION BY DAY WAL DEDUP UPSERT KEYS(ts, id)");
        await Sql($"CREATE TABLE {_plain} (note STRING)");
        var previous = NativeConnectionGuard.AllowPrivateOverride;
        NativeConnectionGuard.AllowPrivateOverride = true;
        try
        {
            await Sql($"INSERT INTO {_keyed} VALUES ('2026-01-01T00:00:00Z','a',1.5,1,true),('2026-01-02T00:00:00Z','b',2.5,2,false),('2026-01-03T00:00:00Z','c',3.5,null,true)");
            await Sql($"INSERT INTO {_plain} VALUES ('x'),('y')");
            // A WAL table applies writes asynchronously.
            for (var attempt = 0; !(await Sql($"SELECT count() FROM {_keyed}")).Contains("[[3]]"); attempt++)
            {
                Assert.IsTrue(attempt < 100, "The WAL write was not applied.");
                await Task.Delay(200);
            }

            var reader = new QuestDBOASIS();
            var sources = await reader.ListNativeDataSourcesAsync(Connection());
            Assert.IsFalse(sources.IsError, sources.Message);
            CollectionAssert.AreEqual(new[] { _keyed, _plain }, sources.Result.Select(source => source.Name).ToArray());

            var records = new List<NativeRecord>();
            string token = null!;
            do
            {
                var page = await reader.ReadNativeRecordsAsync(_keyed, token, 1, Connection());
                Assert.IsFalse(page.IsError, page.Message);
                records.AddRange(page.Result.Records);
                token = page.Result.ContinuationToken;
                Assert.IsTrue(records.Count <= 3, "paging did not advance");
            } while (token != null);
            Assert.AreEqual(3, records.Select(record => record.NativeKey).Distinct().Count());
            StringAssert.Contains(records[0].NativeKey, "\"id\",\"a\"");
            Assert.AreEqual(1.5, records[0].Fields["price"]);
            Assert.AreEqual(1L, records[0].Fields["qty"]);
            Assert.AreEqual(new DateTime(2026, 1, 1, 0, 0, 0, DateTimeKind.Utc), records[0].Fields["ts"]);
            Assert.IsNull(records[2].Fields["qty"]);

            var plain = await reader.ReadNativeRecordsAsync(_plain, null!, 10, Connection());
            Assert.IsFalse(plain.IsError, plain.Message);
            Assert.AreEqual(64, plain.Result.Records[0].NativeKey.Length);
            Assert.IsNull(plain.Result.ContinuationToken);

            // Virtual mappings: QuestDB filters in place and rows keep their import identity.
            async Task<string[]> Keys(string table, string column, CosmicQueryComparisonOperator comparison, object value, int limit = 10)
            {
                var found = await reader.QueryNativePredicateRecordsAsync(table, new[] { new NativeRecordFilter(column, comparison, value) },
                    new[] { column }, limit, Connection());
                Assert.IsFalse(found.IsError, found.Message);
                return found.Result.Select(record => record.NativeKey).ToArray();
            }
            CollectionAssert.AreEqual(new[] { records[1].NativeKey }, await Keys(_keyed, "id", CosmicQueryComparisonOperator.Equal, "b"));
            CollectionAssert.AreEqual(new[] { records[0].NativeKey, records[2].NativeKey }, await Keys(_keyed, "id", CosmicQueryComparisonOperator.NotEqual, "b"));
            CollectionAssert.AreEqual(new[] { records[1].NativeKey }, await Keys(_keyed, "qty", CosmicQueryComparisonOperator.GreaterThan, 1));
            CollectionAssert.AreEqual(new[] { records[0].NativeKey, records[2].NativeKey }, await Keys(_keyed, "qty", CosmicQueryComparisonOperator.NotEqual, 2));
            CollectionAssert.AreEqual(new[] { records[0].NativeKey }, await Keys(_keyed, "ok", CosmicQueryComparisonOperator.Equal, true, 1));
            Assert.AreEqual(0, (await Keys(_keyed, "id", CosmicQueryComparisonOperator.Equal, "b' OR '1'='1")).Length);
            CollectionAssert.AreEqual(new[] { plain.Result.Records[1].NativeKey }, await Keys(_plain, "note", CosmicQueryComparisonOperator.Equal, "y"));

            Assert.AreEqual("NATIVE_IMPORT_READ_FAILED", (await reader.ReadNativeRecordsAsync("oasis_holons", null!, 5, Connection())).ErrorCode);
            Assert.AreEqual("NATIVE_IMPORT_CONNECTION_REFUSED", (await reader.ListNativeDataSourcesAsync()).ErrorCode);
            NativeConnectionGuard.AllowPrivateOverride = false;
            Assert.AreEqual("NATIVE_IMPORT_CONNECTION_REFUSED", (await reader.ListNativeDataSourcesAsync(Connection())).ErrorCode);
        }
        finally
        {
            NativeConnectionGuard.AllowPrivateOverride = previous;
            await Sql($"DROP TABLE {_keyed}");
            await Sql($"DROP TABLE {_plain}");
        }
    }
}
