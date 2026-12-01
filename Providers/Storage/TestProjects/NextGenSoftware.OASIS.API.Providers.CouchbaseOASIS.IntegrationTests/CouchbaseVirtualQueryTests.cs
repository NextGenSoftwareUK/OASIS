using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using NextGenSoftware.OASIS.API.Core.Objects.NativeData;
using NextGenSoftware.OASIS.API.Core.Queries;

namespace NextGenSoftware.OASIS.API.Providers.CouchbaseOASIS.IntegrationTests;

/// <summary>Virtual queries against a disposable Couchbase with bucket "app" (as CouchbaseNativeDataImportTests).</summary>
[TestClass]
[DoNotParallelize]
public class CouchbaseVirtualQueryTests
{
    private static readonly string? Password = Environment.GetEnvironmentVariable("OASIS_COUCHBASE_NATIVE_IMPORT_PASSWORD");
    private const string Url = "http://127.0.0.1:8093/";
    private readonly string _scope = "v" + Guid.NewGuid().ToString("N")[..20];

    [TestMethod]
    public async Task FiltersAnotherApplicationsDocumentsInPlace()
    {
        if (string.IsNullOrEmpty(Password)) Assert.Inconclusive("No disposable Couchbase configured.");
        using var admin = new HttpClient { BaseAddress = new Uri(Url) };
        admin.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Basic",
            Convert.ToBase64String(Encoding.UTF8.GetBytes("Administrator:" + Password)));
        async Task Sql(string statement)
        {
            string text = "";
            for (var attempt = 0; attempt < 60; attempt++)
            {
                using var response = await admin.PostAsync("query/service",
                    new StringContent(JsonSerializer.Serialize(new { statement }), Encoding.UTF8, "application/json"));
                text = await response.Content.ReadAsStringAsync();
                if (response.IsSuccessStatusCode && text.Contains("\"success\"")) return;
                await Task.Delay(500);
            }
            Assert.Fail(text);
        }
        var source = _scope + ".people";
        var connection = new NativeConnection
        {
            ["url"] = Url, ["username"] = "Administrator", ["password"] = Password!, ["bucket"] = "app", ["collections"] = source
        };
        await Sql($"CREATE SCOPE app.{_scope}");
        await Sql($"CREATE COLLECTION app.{_scope}.people");
        var previous = NativeConnectionGuard.AllowPrivateOverride;
        NativeConnectionGuard.AllowPrivateOverride = true;
        try
        {
            await Sql($"INSERT INTO app.{_scope}.people (KEY, VALUE) VALUES " +
                "('1', {\"name\":\"Ada Lovelace\",\"age\":36,\"active\":true}), " +
                "('2', {\"name\":\"Alan Turing\",\"age\":41,\"active\":false}), " +
                "('3', {\"name\":7,\"age\":\"old\"})");
            var reader = new CouchbaseOASIS("couchbase://reader.invalid", "unused", "unused", "reader");
            async Task<string> Ids(string field, object value, CosmicQueryComparisonOperator comparison = CosmicQueryComparisonOperator.Equal,
                NativeRecordFunction function = NativeRecordFunction.None)
            {
                var found = await reader.QueryNativePredicateRecordsAsync(source,
                    new[] { new NativeRecordFilter(field, comparison, value, function) }, new[] { "name" }, 100, connection);
                Assert.IsFalse(found.IsError, found.Message);
                return string.Join(",", found.Result.Select(record => record.NativeKey));
            }
            // A collection created a moment ago can answer with only part of its documents.
            for (var attempt = 0; await Ids("missing", "x", CosmicQueryComparisonOperator.NotEqual) != "1,2,3"; attempt++)
            {
                Assert.IsTrue(attempt < 60, "The new collection never showed all three documents.");
                await Task.Delay(500);
            }

            Assert.AreEqual("1", await Ids("name", "Ada Lovelace"));
            Assert.AreEqual("2,3", await Ids("name", "Ada Lovelace", CosmicQueryComparisonOperator.NotEqual));
            Assert.AreEqual("2", await Ids("age", 40, CosmicQueryComparisonOperator.GreaterThan));
            Assert.AreEqual("1", await Ids("age", 40, CosmicQueryComparisonOperator.LessThan));
            Assert.AreEqual("1", await Ids("active", true));
            Assert.AreEqual("1", await Ids("name", "Love", function: NativeRecordFunction.Contains));
            Assert.AreEqual("2", await Ids("name", "ing", function: NativeRecordFunction.EndsWith));
            Assert.AreEqual("2,3", await Ids("name", "Ada", CosmicQueryComparisonOperator.NotEqual, NativeRecordFunction.StartsWith));
            Assert.AreEqual("", await Ids("name", "%", function: NativeRecordFunction.Contains));

            var date = await reader.QueryNativePredicateRecordsAsync(source,
                new[] { new NativeRecordFilter("name", CosmicQueryComparisonOperator.Equal, DateTime.UtcNow) }, new[] { "name" }, 5, connection);
            Assert.AreEqual("NATIVE_QUERY_INVALID", date.ErrorCode);
        }
        finally
        {
            NativeConnectionGuard.AllowPrivateOverride = previous;
            await Sql($"DROP SCOPE app.{_scope}");
        }
    }
}
