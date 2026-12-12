using System.Text;
using System.Text.Json;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using NextGenSoftware.OASIS.API.Core.Objects.NativeData;

namespace NextGenSoftware.OASIS.API.Providers.TursoOASIS.IntegrationTests;

/// <summary>Native data import against a disposable libSQL server (OASIS_TURSO_NATIVE_IMPORT=1, 127.0.0.1:19694, no auth).</summary>
[TestClass]
[DoNotParallelize]
public class TursoNativeDataImportTests
{
    private static NativeConnection Connection() => new() { ["url"] = "http://127.0.0.1:19694/" };

    [TestMethod]
    public async Task ImportsAnotherApplicationsTables()
    {
        if (Environment.GetEnvironmentVariable("OASIS_TURSO_NATIVE_IMPORT") != "1") Assert.Inconclusive("No disposable libSQL server configured.");
        using var admin = new HttpClient { BaseAddress = new Uri("http://127.0.0.1:19694/") };
        async Task Execute(string sql)
        {
            using var response = await admin.PostAsync("v2/pipeline", new StringContent(JsonSerializer.Serialize(new
                { requests = new object[] { new { type = "execute", stmt = new { sql } }, new { type = "close" } } }), Encoding.UTF8, "application/json"));
            var text = await response.Content.ReadAsStringAsync();
            Assert.IsTrue(response.IsSuccessStatusCode && !text.Contains("\"type\":\"error\""), text);
        }
        await Execute("CREATE TABLE \"order lines\" (id integer, line text, total real, big integer, photo blob, note text, PRIMARY KEY (id, line))");
        await Execute("INSERT INTO \"order lines\" VALUES (1,'a',1.5,9007199254740993,x'0102',NULL),(1,'b',2.5,NULL,NULL,'x'),(2,'a',3.5,NULL,NULL,NULL)");
        await Execute("CREATE TABLE loose (value int)");
        await Execute("CREATE TABLE oasis_holons (id int PRIMARY KEY)");

        var previous = NativeConnectionGuard.AllowPrivateOverride;
        NativeConnectionGuard.AllowPrivateOverride = true;
        try
        {
            var reader = new TursoOASIS("http://reader.invalid", "unused");
            var sources = await reader.ListNativeDataSourcesAsync(Connection());
            Assert.IsFalse(sources.IsError, sources.Message);
            CollectionAssert.AreEqual(new[] { "order lines" }, sources.Result.Select(source => source.Name).ToArray());

            var records = new List<NativeRecord>();
            string token = null!;
            do
            {
                var page = await reader.ReadNativeRecordsAsync("order lines", token, 1, Connection());
                Assert.IsFalse(page.IsError, page.Message);
                records.AddRange(page.Result.Records);
                token = page.Result.ContinuationToken;
                Assert.IsTrue(records.Count <= 3, "paging did not advance");
            } while (token != null);
            CollectionAssert.AreEqual(new[] { "[\"1\",\"a\"]", "[\"1\",\"b\"]", "[\"2\",\"a\"]" }, records.Select(record => record.NativeKey).ToArray());
            var first = records[0].Fields;
            Assert.AreEqual(1L, first["id"]);
            Assert.AreEqual(1.5, first["total"]);
            Assert.AreEqual(9007199254740993L, first["big"]);
            Assert.AreEqual("AQI", ((string)first["photo"]).TrimEnd('='));
            Assert.IsNull(first["note"]);

            foreach (var refused in new[] { "loose", "oasis_holons", "missing" })
                Assert.AreEqual("NATIVE_IMPORT_READ_FAILED", (await reader.ReadNativeRecordsAsync(refused, null!, 5, Connection())).ErrorCode);
            Assert.AreEqual("NATIVE_IMPORT_CONNECTION_REFUSED", (await reader.ListNativeDataSourcesAsync()).ErrorCode);
            NativeConnectionGuard.AllowPrivateOverride = false;
            StringAssert.Contains((await reader.ListNativeDataSourcesAsync(new NativeConnection { ["url"] = "libsql://127.0.0.1:19694/" })).Message,
                "not a public address");
        }
        finally { NativeConnectionGuard.AllowPrivateOverride = previous; }
    }
}
