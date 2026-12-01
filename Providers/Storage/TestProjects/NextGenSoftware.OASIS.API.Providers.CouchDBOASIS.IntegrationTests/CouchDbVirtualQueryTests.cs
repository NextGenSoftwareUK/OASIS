using System.Net.Http.Headers;
using System.Text;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using NextGenSoftware.OASIS.API.Core.Objects.NativeData;
using NextGenSoftware.OASIS.API.Core.Queries;

namespace NextGenSoftware.OASIS.API.Providers.CouchDBOASIS.IntegrationTests;

/// <summary>Virtual mapping queries against a disposable CouchDB (OASIS_COUCHDB_VIRTUAL_PASSWORD, admin on 127.0.0.1:15986).</summary>
[TestClass]
[DoNotParallelize]
public class CouchDbVirtualQueryTests
{
    private static readonly string? Password = Environment.GetEnvironmentVariable("OASIS_COUCHDB_VIRTUAL_PASSWORD");
    private const string Url = "http://127.0.0.1:15986/";
    private readonly string _database = "native" + Guid.NewGuid().ToString("N");

    [TestMethod]
    public async Task FiltersInCouchDbBeforeTheLimitWithImportIdentity()
    {
        if (string.IsNullOrEmpty(Password)) Assert.Inconclusive("No disposable CouchDB configured.");
        using var admin = new HttpClient { BaseAddress = new Uri(Url) };
        admin.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Basic",
            Convert.ToBase64String(Encoding.UTF8.GetBytes("admin:" + Password)));
        async Task Put(string path, string body)
        {
            using var response = await admin.PutAsync(path, new StringContent(body, Encoding.UTF8, "application/json"));
            Assert.IsTrue(response.IsSuccessStatusCode, await response.Content.ReadAsStringAsync());
        }
        var connection = new NativeConnection { ["url"] = Url, ["username"] = "admin", ["password"] = Password!, ["databases"] = _database };
        await Put(_database, "");
        var previous = NativeConnectionGuard.AllowPrivateOverride;
        NativeConnectionGuard.AllowPrivateOverride = true;
        try
        {
            await Put(_database + "/a", "{\"name\":\"Ada \",\"active\":true,\"age\":36,\"score\":1.5,\"ref\":\"11111111-1111-1111-1111-111111111111\"}");
            await Put(_database + "/b", "{\"name\":\"Ada\",\"active\":false,\"age\":2.5,\"score\":2}");
            await Put(_database + "/c", "{\"name\":null,\"active\":true,\"age\":40}");
            await Put(_database + "/d", "{\"title\":\"no name\",\"age\":\"36\"}");
            await Put(_database + "/e", "{\"name\":\"x.y(z)\",\"age\":5000000000}");

            var reader = new CouchDBOASIS();
            var imported = await reader.ReadNativeRecordsAsync(_database, null, 10, connection);
            Assert.IsFalse(imported.IsError, imported.Message);

            async Task Matches(string expected, params NativeRecordFilter[] filters)
            {
                var found = await reader.QueryNativePredicateRecordsAsync(_database, filters, new[] { "name" }, 50, connection);
                Assert.IsFalse(found.IsError, found.Message);
                Assert.AreEqual(expected, string.Join(",", found.Result.Select(record => record.NativeKey)),
                    $"{filters[0].Field} {filters[0].Function} {filters[0].Operator} {filters[0].Value}");
            }
            NativeRecordFilter F(string field, CosmicQueryComparisonOperator operation, object value,
                NativeRecordFunction function = NativeRecordFunction.None) => new(field, operation, value, function);
            const CosmicQueryComparisonOperator Equal = CosmicQueryComparisonOperator.Equal;
            const CosmicQueryComparisonOperator NotEqual = CosmicQueryComparisonOperator.NotEqual;
            const CosmicQueryComparisonOperator Greater = CosmicQueryComparisonOperator.GreaterThan;

            await Matches("b", F("name", Equal, "Ada"));                      // trailing space is significant
            await Matches("", F("name", Equal, "ada"));                       // case sensitive
            await Matches("a,c,d,e", F("name", NotEqual, "Ada"));             // missing and null count as not equal
            await Matches("a,b", F("name", Equal, "Ad", NativeRecordFunction.StartsWith));
            await Matches("a", F("name", Equal, "a ", NativeRecordFunction.EndsWith));
            await Matches("e", F("name", Equal, ".y(", NativeRecordFunction.Contains));   // literal, not a pattern
            await Matches("a,c", F("active", Equal, true));
            await Matches("a,c,e", F("age", Greater, 3L));                    // whole numbers only; "36" is text
            await Matches("a,c", F("age", Greater, 3));                       // outside Int32 is not an Int32
            await Matches("b", F("score", Greater, 1.5));
            await Matches("a", F("ref", Equal, Guid.Parse("11111111-1111-1111-1111-111111111111")));

            var limited = await reader.QueryNativeRecordsAsync(_database, "active", true, new[] { "name", "age" }, 1, connection);
            Assert.IsFalse(limited.IsError, limited.Message);
            Assert.AreEqual(imported.Result.Records[0].NativeKey, limited.Result.Single().NativeKey);
            Assert.AreEqual(36L, limited.Result.Single().Fields["age"]);

            Assert.AreEqual("NATIVE_QUERY_INVALID", (await reader.QueryNativePredicateRecordsAsync(_database,
                new[] { F("name", Equal, 3L, NativeRecordFunction.Utf16Length) }, new[] { "name" }, 5, connection)).ErrorCode);
            Assert.AreEqual("NATIVE_QUERY_INVALID", (await reader.QueryNativeRecordsAsync("_users", "name", "a", new[] { "name" }, 5, connection)).ErrorCode);
            NativeConnectionGuard.AllowPrivateOverride = false;
            Assert.AreEqual("NATIVE_IMPORT_CONNECTION_REFUSED", (await reader.QueryNativeRecordsAsync(_database, "age", 1, new[] { "name" }, 5, connection)).ErrorCode);
        }
        finally
        {
            NativeConnectionGuard.AllowPrivateOverride = previous;
            using var dropped = await admin.DeleteAsync(_database);
        }
    }
}
