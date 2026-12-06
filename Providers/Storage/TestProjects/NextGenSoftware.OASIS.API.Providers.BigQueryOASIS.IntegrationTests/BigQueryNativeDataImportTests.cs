using System.Text;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using NextGenSoftware.OASIS.API.Core.Interfaces;
using NextGenSoftware.OASIS.API.Core.Objects.NativeData;
using NextGenSoftware.OASIS.API.Core.Queries;

namespace NextGenSoftware.OASIS.API.Providers.BigQueryOASIS.IntegrationTests;

/// <summary>Native data import against a disposable BigQuery emulator (OASIS_BIGQUERY_NATIVE_IMPORT=1, 127.0.0.1:19050). Not BigQuery.</summary>
[TestClass]
[DoNotParallelize]
public class BigQueryNativeDataImportTests
{
    private const string Endpoint = "http://127.0.0.1:19050/";
    private readonly string _table = "native" + Guid.NewGuid().ToString("N");

    private NativeConnection Connection() => new()
    {
        ["projectId"] = "demo", ["dataset"] = "app", ["accessToken"] = "emulator", ["endpoint"] = Endpoint, ["tables"] = _table
    };

    [TestMethod]
    public async Task ImportsAnotherApplicationsRows()
    {
        if (Environment.GetEnvironmentVariable("OASIS_BIGQUERY_NATIVE_IMPORT") != "1") Assert.Inconclusive("No disposable emulator configured.");
        using var admin = new HttpClient { BaseAddress = new Uri(Endpoint) };
        async Task Post(string path, string body)
        {
            using var response = await admin.PostAsync("bigquery/v2/projects/demo/datasets/app/" + path,
                new StringContent(body, Encoding.UTF8, "application/json"));
            Assert.IsTrue(response.IsSuccessStatusCode, await response.Content.ReadAsStringAsync());
        }
        await Post("tables", "{\"tableReference\":{\"projectId\":\"demo\",\"datasetId\":\"app\",\"tableId\":\"" + _table + "\"}," +
            "\"schema\":{\"fields\":[{\"name\":\"id\",\"type\":\"INTEGER\"},{\"name\":\"name\",\"type\":\"STRING\"},{\"name\":\"active\",\"type\":\"BOOLEAN\"}]}}");
        await Post("tables/" + _table + "/insertAll", "{\"rows\":[{\"json\":{\"id\":1,\"name\":\"a\",\"active\":true}}," +
            "{\"json\":{\"id\":2,\"name\":\"b\"}},{\"json\":{\"id\":3,\"name\":\"c\",\"active\":false}}]}");
        var previous = NativeConnectionGuard.AllowPrivateOverride;
        NativeConnectionGuard.AllowPrivateOverride = true;
        try
        {
            var reader = new BigQueryOASIS("reader");
            var sources = await reader.ListNativeDataSourcesAsync(Connection());
            Assert.IsFalse(sources.IsError, sources.Message);
            Assert.AreEqual(_table, sources.Result.Single().Name);

            var keyed = Connection();
            keyed["keyColumns"] = "id";
            var records = new List<NativeRecord>();
            string token = null!;
            do
            {
                var page = await reader.ReadNativeRecordsAsync(_table, token, 2, keyed);
                Assert.IsFalse(page.IsError, page.Message);
                records.AddRange(page.Result.Records);
                token = page.Result.ContinuationToken;
                Assert.IsTrue(records.Count <= 3, "paging did not advance");
            } while (token != null);
            CollectionAssert.AreEqual(new[] { "[[\"id\",\"1\"]]", "[[\"id\",\"2\"]]", "[[\"id\",\"3\"]]" }, records.Select(record => record.NativeKey).ToArray());
            Assert.AreEqual(1L, records[0].Fields["id"]);
            Assert.AreEqual(true, records[0].Fields["active"]);
            Assert.IsNull(records[1].Fields["active"]);

            var hashed = await reader.ReadNativeRecordsAsync(_table, null!, 10, Connection());
            Assert.IsFalse(hashed.IsError, hashed.Message);
            Assert.AreEqual(3, hashed.Result.Records.Select(record => record.NativeKey).Distinct().Count());
            Assert.AreEqual(64, hashed.Result.Records[0].NativeKey.Length);
            // Virtual mappings: the same source is read in import order and filtered exactly.
            async Task<string[]> Found(string name, CosmicQueryComparisonOperator comparison, object value, int limit = 10)
            {
                var found = await ((INativeDataQueryProvider)reader).QueryNativePredicateRecordsAsync(_table,
                    new[] { new NativeRecordFilter(name, comparison, value) }, new[] { "name" }, limit, keyed);
                Assert.IsFalse(found.IsError, found.Message);
                return found.Result.Select(record => record.NativeKey).ToArray();
            }
            CollectionAssert.AreEqual(new[] { records[1].NativeKey }, await Found("name", CosmicQueryComparisonOperator.Equal, "b"));
            CollectionAssert.AreEqual(new[] { records[0].NativeKey }, await Found("active", CosmicQueryComparisonOperator.Equal, true));
            CollectionAssert.AreEqual(new[] { records[1].NativeKey, records[2].NativeKey }, await Found("active", CosmicQueryComparisonOperator.NotEqual, true));
            CollectionAssert.AreEqual(new[] { records[1].NativeKey, records[2].NativeKey }, await Found("id", CosmicQueryComparisonOperator.GreaterThan, 1));

            Assert.AreEqual("NATIVE_IMPORT_CONNECTION_REFUSED", (await reader.ListNativeDataSourcesAsync()).ErrorCode);
            NativeConnectionGuard.AllowPrivateOverride = false;
            Assert.AreEqual("NATIVE_IMPORT_CONNECTION_REFUSED", (await reader.ListNativeDataSourcesAsync(Connection())).ErrorCode);
        }
        finally { NativeConnectionGuard.AllowPrivateOverride = previous; }
    }
}
