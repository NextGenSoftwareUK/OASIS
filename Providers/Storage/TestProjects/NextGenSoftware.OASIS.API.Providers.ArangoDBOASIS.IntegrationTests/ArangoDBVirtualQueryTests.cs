using System.Net.Http.Headers;
using System.Text;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using NextGenSoftware.OASIS.API.Core.Objects.NativeData;
using NextGenSoftware.OASIS.API.Core.Queries;

namespace NextGenSoftware.OASIS.API.Providers.ArangoDBOASIS.IntegrationTests;

/// <summary>Virtual queries against a disposable local ArangoDB (as ArangoDBNativeDataImportTests).</summary>
[TestClass]
[DoNotParallelize]
public class ArangoDBVirtualQueryTests
{
    private static readonly string? Password = Environment.GetEnvironmentVariable("OASIS_ARANGO_NATIVE_IMPORT_PASSWORD");
    private readonly string _database = "virtual" + Guid.NewGuid().ToString("N");

    [TestMethod]
    public async Task FiltersAnotherApplicationsDocumentsInPlace()
    {
        if (string.IsNullOrEmpty(Password)) Assert.Inconclusive("No disposable ArangoDB configured.");
        using var admin = new HttpClient { BaseAddress = new Uri("http://127.0.0.1:18530/") };
        admin.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Basic",
            Convert.ToBase64String(Encoding.UTF8.GetBytes("root:" + Password)));
        async Task Post(string path, string json)
        {
            using var response = await admin.PostAsync(path, new StringContent(json, Encoding.UTF8, "application/json"));
            Assert.IsTrue(response.IsSuccessStatusCode, await response.Content.ReadAsStringAsync());
        }
        var connection = new NativeConnection
        {
            ["url"] = "http://127.0.0.1:18530/", ["database"] = _database, ["username"] = "root", ["password"] = Password!
        };
        await Post("_api/database", $"{{\"name\":\"{_database}\"}}");
        var previous = NativeConnectionGuard.AllowPrivateOverride;
        NativeConnectionGuard.AllowPrivateOverride = true;
        try
        {
            await Post($"_db/{_database}/_api/collection", "{\"name\":\"people\"}");
            await Post($"_db/{_database}/_api/document/people",
                "[{\"_key\":\"1\",\"name\":\"Ada Lovelace\",\"age\":36,\"active\":true}," +
                "{\"_key\":\"2\",\"name\":\"Alan Turing\",\"age\":41,\"active\":false},{\"_key\":\"3\",\"name\":7,\"age\":\"old\"}]");
            var reader = new ArangoDBOASIS();
            async Task<string> Ids(string field, object value, CosmicQueryComparisonOperator comparison = CosmicQueryComparisonOperator.Equal,
                NativeRecordFunction function = NativeRecordFunction.None)
            {
                var found = await reader.QueryNativePredicateRecordsAsync("people",
                    new[] { new NativeRecordFilter(field, comparison, value, function) }, new[] { "name" }, 100, connection);
                Assert.IsFalse(found.IsError, found.Message);
                return string.Join(",", found.Result.Select(record => record.NativeKey));
            }

            Assert.AreEqual("1", await Ids("name", "Ada Lovelace"));
            Assert.AreEqual("2,3", await Ids("name", "Ada Lovelace", CosmicQueryComparisonOperator.NotEqual));
            Assert.AreEqual("2", await Ids("age", 40, CosmicQueryComparisonOperator.GreaterThan));
            Assert.AreEqual("1", await Ids("age", 40, CosmicQueryComparisonOperator.LessThan));
            Assert.AreEqual("1", await Ids("active", true));
            Assert.AreEqual("1", await Ids("name", "Love", function: NativeRecordFunction.Contains));
            Assert.AreEqual("2", await Ids("name", "Al", function: NativeRecordFunction.StartsWith));
            Assert.AreEqual("2", await Ids("name", "ing", function: NativeRecordFunction.EndsWith));
            Assert.AreEqual("2,3", await Ids("name", "Ada", CosmicQueryComparisonOperator.NotEqual, NativeRecordFunction.StartsWith));
            Assert.AreEqual("1,2", await Ids("name", "", function: NativeRecordFunction.Contains));

            var identity = await reader.QueryNativePredicateRecordsAsync("people",
                new[] { new NativeRecordFilter("_key", CosmicQueryComparisonOperator.Equal, "1") }, new[] { "name" }, 5, connection);
            Assert.AreEqual("NATIVE_QUERY_INVALID", identity.ErrorCode);
        }
        finally
        {
            NativeConnectionGuard.AllowPrivateOverride = previous;
            using var dropped = await admin.DeleteAsync("_api/database/" + _database);
        }
    }
}
