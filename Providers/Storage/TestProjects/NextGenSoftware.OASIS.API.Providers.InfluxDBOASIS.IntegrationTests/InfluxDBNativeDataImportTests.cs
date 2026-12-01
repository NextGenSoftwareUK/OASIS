using System.Net.Http.Headers;
using System.Text;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using NextGenSoftware.OASIS.API.Core.Objects.NativeData;
using NextGenSoftware.OASIS.API.Core.Queries;

namespace NextGenSoftware.OASIS.API.Providers.InfluxDBOASIS.IntegrationTests;

/// <summary>Native data import against a disposable InfluxDB 2 (OASIS_INFLUX_NATIVE_IMPORT_TOKEN, 127.0.0.1:18086, org "app", bucket "app").</summary>
[TestClass]
[DoNotParallelize]
public class InfluxDBNativeDataImportTests
{
    private static readonly string? Token = Environment.GetEnvironmentVariable("OASIS_INFLUX_NATIVE_IMPORT_TOKEN");

    private static NativeConnection Connection(string? token = null) => new()
        { ["url"] = "http://127.0.0.1:18086/", ["token"] = token ?? Token!, ["org"] = "app", ["bucket"] = "app" };

    [TestMethod]
    public async Task ImportsAnotherApplicationsMeasurements()
    {
        if (string.IsNullOrEmpty(Token)) Assert.Inconclusive("No disposable InfluxDB configured.");
        using var admin = new HttpClient { BaseAddress = new Uri("http://127.0.0.1:18086/") };
        admin.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Token", Token);
        // Four points, two of them at the same instant in different series.
        var lines = "readings,device=a,site=x value=1.5,count=3i,ok=true,note=\"hi, \\\"there\\\"\" 1700000000000000001\n" +
                    "readings,device=b,site=x value=2.5 1700000000000000001\n" +
                    "readings,device=a,site=x value=3.5 1700000000000000002\n" +
                    "readings,device=a,site=x value=4.5 1700000100000000000\n" +
                    "oasis_holons value=1 1700000000000000000\n";
        using (var written = await admin.PostAsync("api/v2/write?org=app&bucket=app&precision=ns", new StringContent(lines, Encoding.UTF8)))
            Assert.IsTrue(written.IsSuccessStatusCode, await written.Content.ReadAsStringAsync());

        var previous = NativeConnectionGuard.AllowPrivateOverride;
        NativeConnectionGuard.AllowPrivateOverride = true;
        try
        {
            var reader = new InfluxDBOASIS("http://reader.invalid", "unused", "unused", "unused");
            var sources = await reader.ListNativeDataSourcesAsync(Connection());
            Assert.IsFalse(sources.IsError, sources.Message);
            CollectionAssert.AreEqual(new[] { "readings" }, sources.Result.Select(source => source.Name).ToArray());

            foreach (var size in new[] { 1, 10 })
            {
                var records = new List<NativeRecord>();
                string token = null!;
                do
                {
                    var page = await reader.ReadNativeRecordsAsync("readings", token, size, Connection());
                    Assert.IsFalse(page.IsError, page.Message);
                    records.AddRange(page.Result.Records);
                    token = page.Result.ContinuationToken;
                    Assert.IsTrue(records.Count <= 4, "paging did not advance");
                } while (token != null);
                CollectionAssert.AreEqual(new object[] { 1.5, 2.5, 3.5, 4.5 }, records.Select(record => record.Fields["value"]).ToArray());
                Assert.AreEqual(4, records.Select(record => record.NativeKey).Distinct().Count());
                Assert.AreEqual(3L, records[0].Fields["count"]);
                Assert.AreEqual(true, records[0].Fields["ok"]);
                Assert.AreEqual("hi, \"there\"", records[0].Fields["note"]);
                Assert.AreEqual("a", records[0].Fields["device"]);
            }

            // Virtual mappings: Flux filters in place and points keep their import identity.
            var all = (await reader.ReadNativeRecordsAsync("readings", null!, 10, Connection())).Result.Records;
            async Task<string[]> Keys(string column, CosmicQueryComparisonOperator comparison, object value, int limit = 10)
            {
                var found = await reader.QueryNativePredicateRecordsAsync("readings", new[] { new NativeRecordFilter(column, comparison, value) },
                    new[] { "value" }, limit, Connection());
                Assert.IsFalse(found.IsError, found.Message);
                return found.Result.Select(record => record.NativeKey).ToArray();
            }
            string[] At(params int[] positions) => positions.Select(position => all[position].NativeKey).ToArray();
            CollectionAssert.AreEqual(At(1), await Keys("device", CosmicQueryComparisonOperator.Equal, "b"));
            CollectionAssert.AreEqual(At(0, 2, 3), await Keys("device", CosmicQueryComparisonOperator.NotEqual, "b"));
            CollectionAssert.AreEqual(At(2, 3), await Keys("value", CosmicQueryComparisonOperator.GreaterThan, 3));
            CollectionAssert.AreEqual(At(0), await Keys("count", CosmicQueryComparisonOperator.Equal, 3));
            CollectionAssert.AreEqual(At(0), await Keys("ok", CosmicQueryComparisonOperator.Equal, true));
            CollectionAssert.AreEqual(At(1, 2, 3), await Keys("ok", CosmicQueryComparisonOperator.NotEqual, true));
            CollectionAssert.AreEqual(At(0), await Keys("note", CosmicQueryComparisonOperator.Equal, "hi, \"there\""));
            Assert.AreEqual(0, (await Keys("value", CosmicQueryComparisonOperator.Equal, "1.5")).Length);
            Assert.AreEqual(1, (await Keys("value", CosmicQueryComparisonOperator.GreaterThan, 0, 1)).Length);

            Assert.AreEqual("NATIVE_IMPORT_READ_FAILED", (await reader.ReadNativeRecordsAsync("oasis_holons", null!, 5, Connection())).ErrorCode);
            var wrong = await reader.ListNativeDataSourcesAsync(Connection("not-the-token-123"));
            Assert.IsTrue(wrong.IsError);
            Assert.IsFalse(wrong.Message.Contains("not-the-token-123"));
            Assert.AreEqual("NATIVE_IMPORT_CONNECTION_REFUSED", (await reader.ListNativeDataSourcesAsync()).ErrorCode);
            NativeConnectionGuard.AllowPrivateOverride = false;
            var secured = Connection();
            secured["url"] = "https://127.0.0.1:18086/";
            StringAssert.Contains((await reader.ListNativeDataSourcesAsync(secured)).Message, "not a public address");
        }
        finally { NativeConnectionGuard.AllowPrivateOverride = previous; }
    }
}
