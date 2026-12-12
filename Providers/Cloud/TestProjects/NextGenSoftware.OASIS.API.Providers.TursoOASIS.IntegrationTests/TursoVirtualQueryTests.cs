using System.Text;
using System.Text.Json;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using NextGenSoftware.OASIS.API.Core.Objects.NativeData;
using NextGenSoftware.OASIS.API.Core.Queries;

namespace NextGenSoftware.OASIS.API.Providers.TursoOASIS.IntegrationTests;

/// <summary>Virtual queries against a disposable libSQL server (as TursoNativeDataImportTests).</summary>
[TestClass]
[DoNotParallelize]
public class TursoVirtualQueryTests
{
    [TestMethod]
    public async Task FiltersAnotherApplicationsTableInPlace()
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
        var connection = new NativeConnection { ["url"] = "http://127.0.0.1:19694/" };
        await Execute("CREATE TABLE virtual_people (id integer PRIMARY KEY, name text COLLATE NOCASE, age integer, score real)");
        await Execute("INSERT INTO virtual_people VALUES (1,'Ada Lovelace',36,1.5),(2,'Alan Turing',41,2.5),(3,NULL,'old',NULL)");
        var previous = NativeConnectionGuard.AllowPrivateOverride;
        NativeConnectionGuard.AllowPrivateOverride = true;
        try
        {
            var reader = new TursoOASIS("http://reader.invalid", "unused");
            async Task<string> Ids(string field, object value, CosmicQueryComparisonOperator comparison = CosmicQueryComparisonOperator.Equal,
                NativeRecordFunction function = NativeRecordFunction.None)
            {
                var found = await reader.QueryNativePredicateRecordsAsync("virtual_people",
                    new[] { new NativeRecordFilter(field, comparison, value, function) }, new[] { "name" }, 100, connection);
                Assert.IsFalse(found.IsError, found.Message);
                return string.Join(",", found.Result.Select(record => record.NativeKey));
            }

            Assert.AreEqual("[\"1\"]", await Ids("name", "Ada Lovelace"));
            Assert.AreEqual("", await Ids("name", "ada lovelace"));
            Assert.AreEqual("[\"2\"],[\"3\"]", await Ids("name", "Ada Lovelace", CosmicQueryComparisonOperator.NotEqual));
            Assert.AreEqual("[\"2\"]", await Ids("age", 40, CosmicQueryComparisonOperator.GreaterThan));
            Assert.AreEqual("[\"1\"]", await Ids("score", 2.0, CosmicQueryComparisonOperator.LessThan));
            Assert.AreEqual("[\"1\"]", await Ids("name", "Love", function: NativeRecordFunction.Contains));
            Assert.AreEqual("[\"2\"]", await Ids("name", "Al", function: NativeRecordFunction.StartsWith));
            Assert.AreEqual("[\"2\"]", await Ids("name", "ing", function: NativeRecordFunction.EndsWith));
            Assert.AreEqual("[\"2\"],[\"3\"]", await Ids("name", "Ada", CosmicQueryComparisonOperator.NotEqual, NativeRecordFunction.StartsWith));

            var unknown = await reader.QueryNativePredicateRecordsAsync("virtual_people",
                new[] { new NativeRecordFilter("missing", CosmicQueryComparisonOperator.Equal, "x") }, new[] { "name" }, 5, connection);
            Assert.AreEqual("NATIVE_QUERY_INVALID", unknown.ErrorCode);
        }
        finally
        {
            NativeConnectionGuard.AllowPrivateOverride = previous;
            await Execute("DROP TABLE virtual_people");
        }
    }
}
