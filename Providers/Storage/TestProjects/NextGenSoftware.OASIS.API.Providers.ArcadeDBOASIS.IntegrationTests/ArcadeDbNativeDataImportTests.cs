using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using NextGenSoftware.OASIS.API.Core.Objects.NativeData;
using NextGenSoftware.OASIS.API.Core.Queries;

namespace NextGenSoftware.OASIS.API.Providers.ArcadeDBOASIS.IntegrationTests;

/// <summary>Native data import against a disposable ArcadeDB (OASIS_ARCADEDB_NATIVE_IMPORT_PASSWORD, root, 127.0.0.1:12480).</summary>
[TestClass]
[DoNotParallelize]
public class ArcadeDbNativeDataImportTests
{
    private static readonly string? Password = Environment.GetEnvironmentVariable("OASIS_ARCADEDB_NATIVE_IMPORT_PASSWORD");
    private const string Url = "http://127.0.0.1:12480/";
    private readonly string _database = "native" + Guid.NewGuid().ToString("N");

    private NativeConnection Connection(string? password = null) => new()
    {
        ["url"] = Url, ["username"] = "root", ["password"] = password ?? Password!, ["database"] = _database
    };

    [TestMethod]
    public async Task ImportsAnotherApplicationsRecords()
    {
        if (string.IsNullOrEmpty(Password)) Assert.Inconclusive("No disposable ArcadeDB configured.");
        using var admin = new HttpClient { BaseAddress = new Uri(Url) };
        admin.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Basic",
            Convert.ToBase64String(Encoding.UTF8.GetBytes("root:" + Password)));
        async Task Post(string path, object body)
        {
            using var response = await admin.PostAsync(path, new StringContent(JsonSerializer.Serialize(body), Encoding.UTF8, "application/json"));
            Assert.IsTrue(response.IsSuccessStatusCode, await response.Content.ReadAsStringAsync());
        }
        Task Sql(string command) => Post("api/v1/command/" + _database, new { language = "sql", command });
        await Post("api/v1/server", new { command = "create database " + _database });
        var previous = NativeConnectionGuard.AllowPrivateOverride;
        NativeConnectionGuard.AllowPrivateOverride = true;
        try
        {
            await Sql("CREATE DOCUMENT TYPE Person");
            await Sql("CREATE DOCUMENT TYPE Employee EXTENDS Person");
            foreach (var name in new[] { "ada", "bo", "cy" }) await Sql($"INSERT INTO Person SET name = '{name}', age = 36, tags = [1]");
            await Sql("INSERT INTO Employee SET name = 'sub'");

            var reader = new ArcadeDBOASIS("http://reader.invalid:2480");
            var sources = await reader.ListNativeDataSourcesAsync(Connection());
            Assert.IsFalse(sources.IsError, sources.Message);
            CollectionAssert.AreEqual(new[] { "Employee", "Person" }, sources.Result.Select(source => source.Name).ToArray());

            var records = new List<NativeRecord>();
            string token = null!;
            do
            {
                var page = await reader.ReadNativeRecordsAsync("Person", token, 1, Connection());
                Assert.IsFalse(page.IsError, page.Message);
                records.AddRange(page.Result.Records);
                token = page.Result.ContinuationToken;
                Assert.IsTrue(records.Count <= 3, "paging did not advance or a subtype was included");
            } while (token != null);
            CollectionAssert.AreEquivalent(new[] { "ada", "bo", "cy" }, records.Select(record => (string)record.Fields["name"]).ToArray());
            Assert.AreEqual(3, records.Select(record => record.NativeKey).Distinct().Count());
            Assert.AreEqual(36L, records[0].Fields["age"]);
            Assert.AreEqual("[1]", records[0].Fields["tags"]);

            // Virtual mappings: ArcadeDB filters in place before the RID-ordered limit, without converting types.
            await Sql("INSERT INTO Person SET name = 'text-age', age = '36'");
            async Task<string[]> Names(CosmicQueryComparisonOperator comparison, string field, object value, int limit = 10)
            {
                var found = await reader.QueryNativePredicateRecordsAsync("Person", new[] { new NativeRecordFilter(field, comparison, value) },
                    new[] { "name" }, limit, Connection());
                Assert.IsFalse(found.IsError, found.Message);
                return found.Result.Select(record => (string)record.Fields["name"]).OrderBy(name => name, StringComparer.Ordinal).ToArray();
            }
            CollectionAssert.AreEqual(new[] { "bo" }, await Names(CosmicQueryComparisonOperator.Equal, "name", "bo"));
            CollectionAssert.AreEqual(new[] { "ada", "cy", "text-age" }, await Names(CosmicQueryComparisonOperator.NotEqual, "name", "bo"));
            CollectionAssert.AreEqual(new[] { "ada", "bo", "cy" }, await Names(CosmicQueryComparisonOperator.GreaterThan, "age", 30));
            CollectionAssert.AreEqual(new[] { "text-age" }, await Names(CosmicQueryComparisonOperator.Equal, "age", "36"));
            CollectionAssert.AreEqual(new[] { "text-age" }, await Names(CosmicQueryComparisonOperator.NotEqual, "age", 36));
            Assert.AreEqual(0, (await Names(CosmicQueryComparisonOperator.Equal, "name", "bo' OR true OR name = '")).Length);
            Assert.AreEqual(1, (await Names(CosmicQueryComparisonOperator.GreaterThan, "age", 30, 1)).Length);

            Assert.AreEqual("NATIVE_IMPORT_READ_FAILED", (await reader.ReadNativeRecordsAsync("Person", "1 OR true", 5, Connection())).ErrorCode);
            var wrong = await reader.ListNativeDataSourcesAsync(Connection("not-the-password-123"));
            Assert.IsTrue(wrong.IsError);
            Assert.IsFalse(wrong.Message.Contains("not-the-password-123"));
            var own = Connection();
            own["database"] = "oasis";
            Assert.AreEqual("NATIVE_IMPORT_CONNECTION_REFUSED", (await reader.ListNativeDataSourcesAsync(own)).ErrorCode);
            Assert.AreEqual("NATIVE_IMPORT_CONNECTION_REFUSED", (await reader.ListNativeDataSourcesAsync()).ErrorCode);
            NativeConnectionGuard.AllowPrivateOverride = false;
            Assert.AreEqual("NATIVE_IMPORT_CONNECTION_REFUSED", (await reader.ListNativeDataSourcesAsync(Connection())).ErrorCode);
        }
        finally
        {
            NativeConnectionGuard.AllowPrivateOverride = previous;
            await Post("api/v1/server", new { command = "drop database " + _database });
        }
    }
}
