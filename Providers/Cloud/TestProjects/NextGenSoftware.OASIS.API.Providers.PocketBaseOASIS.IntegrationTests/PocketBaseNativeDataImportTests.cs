using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using NextGenSoftware.OASIS.API.Core.Objects.NativeData;
using NextGenSoftware.OASIS.API.Core.Queries;

namespace NextGenSoftware.OASIS.API.Providers.PocketBaseOASIS.IntegrationTests;

/// <summary>Native data import against a disposable PocketBase (OASIS_POCKETBASE_NATIVE_IMPORT_PASSWORD, 127.0.0.1:19693).</summary>
[TestClass]
[DoNotParallelize]
public class PocketBaseNativeDataImportTests
{
    private static readonly string? Password = Environment.GetEnvironmentVariable("OASIS_POCKETBASE_NATIVE_IMPORT_PASSWORD");
    private const string Email = "import-fixture@example.invalid";

    private static NativeConnection Connection(string? password = null) => new()
        { ["url"] = "http://127.0.0.1:19693/", ["email"] = Email, ["password"] = password ?? Password! };

    [TestMethod]
    public async Task ImportsAnotherApplicationsCollections()
    {
        if (string.IsNullOrEmpty(Password)) Assert.Inconclusive("No disposable PocketBase configured.");
        using var admin = new HttpClient { BaseAddress = new Uri("http://127.0.0.1:19693/") };
        async Task<JsonElement> Post(string path, string json)
        {
            using var response = await admin.PostAsync(path, new StringContent(json, Encoding.UTF8, "application/json"));
            var text = await response.Content.ReadAsStringAsync();
            Assert.IsTrue(response.IsSuccessStatusCode, text);
            return JsonDocument.Parse(text).RootElement;
        }
        var signedIn = await Post("api/collections/_superusers/auth-with-password",
            JsonSerializer.Serialize(new Dictionary<string, string> { ["identity"] = Email, ["password"] = Password }));
        admin.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue(signedIn.GetProperty("token").GetString()!);
        foreach (var name in new[] { "orders", "oasis_holons" })
            await Post("api/collections", "{\"name\":\"" + name + "\",\"type\":\"base\",\"fields\":[{\"name\":\"title\",\"type\":\"text\"}," +
                "{\"name\":\"total\",\"type\":\"number\"},{\"name\":\"paid\",\"type\":\"bool\"},{\"name\":\"tags\",\"type\":\"json\",\"maxSize\":2000}]}");
        var ids = new List<string>();
        for (var index = 1; index <= 3; index++)
            ids.Add((await Post("api/collections/orders/records",
                $"{{\"title\":\"o{index}\",\"total\":{index}.5,\"paid\":true,\"tags\":[\"x\"]}}")).GetProperty("id").GetString()!);
        ids.Sort(StringComparer.Ordinal);

        var previous = NativeConnectionGuard.AllowPrivateOverride;
        NativeConnectionGuard.AllowPrivateOverride = true;
        try
        {
            var reader = new PocketBaseOASIS("http://reader.invalid", "unused", "unused");
            var sources = await reader.ListNativeDataSourcesAsync(Connection());
            Assert.IsFalse(sources.IsError, sources.Message);
            Assert.IsTrue(sources.Result.Any(source => source.Name == "orders"));
            Assert.IsFalse(sources.Result.Any(source => source.Name.StartsWith("oasis_") || source.Name.StartsWith('_')));

            var records = new List<NativeRecord>();
            string token = null!;
            do
            {
                var page = await reader.ReadNativeRecordsAsync("orders", token, 1, Connection());
                Assert.IsFalse(page.IsError, page.Message);
                records.AddRange(page.Result.Records);
                token = page.Result.ContinuationToken;
                Assert.IsTrue(records.Count <= 3, "paging did not advance");
            } while (token != null);
            CollectionAssert.AreEqual(ids, records.Select(record => record.NativeKey).ToList());
            Assert.AreEqual(true, records[0].Fields["paid"]);
            Assert.AreEqual("[\"x\"]", records[0].Fields["tags"]);
            Assert.IsInstanceOfType<decimal>(records[0].Fields["total"]);

            // Virtual mappings: PocketBase filters in place before the ordered limit.
            async Task<List<string>> Titles(CosmicQueryComparisonOperator comparison, string field, object value, int limit = 10)
            {
                var found = await reader.QueryNativePredicateRecordsAsync("orders", new[] { new NativeRecordFilter(field, comparison, value) },
                    new[] { "title" }, limit, Connection());
                Assert.IsFalse(found.IsError, found.Message);
                return found.Result.Select(record => (string)record.Fields["title"]).OrderBy(title => title, StringComparer.Ordinal).ToList();
            }
            CollectionAssert.AreEqual(new[] { "o2" }, await Titles(CosmicQueryComparisonOperator.Equal, "title", "o2"));
            CollectionAssert.AreEqual(new[] { "o1", "o3" }, await Titles(CosmicQueryComparisonOperator.NotEqual, "title", "o2"));
            CollectionAssert.AreEqual(new[] { "o2", "o3" }, await Titles(CosmicQueryComparisonOperator.GreaterThan, "total", 2));
            CollectionAssert.AreEqual(new[] { "o1", "o2", "o3" }, await Titles(CosmicQueryComparisonOperator.Equal, "paid", true));
            Assert.AreEqual(0, (await Titles(CosmicQueryComparisonOperator.Equal, "title", "o2' || title != '")).Count);
            Assert.AreEqual(1, (await Titles(CosmicQueryComparisonOperator.Equal, "paid", true, 1)).Count);
            Assert.AreEqual("NATIVE_QUERY_INVALID", (await reader.QueryNativeRecordsAsync("orders", "total", "o2", new[] { "title" }, 5,
                Connection())).ErrorCode);

            Assert.AreEqual("NATIVE_IMPORT_READ_FAILED", (await reader.ReadNativeRecordsAsync("oasis_holons", null!, 5, Connection())).ErrorCode);
            var wrong = await reader.ListNativeDataSourcesAsync(Connection("not-the-password-123"));
            Assert.IsTrue(wrong.IsError);
            Assert.IsFalse(wrong.Message.Contains("not-the-password-123"));
            Assert.AreEqual("NATIVE_IMPORT_CONNECTION_REFUSED", (await reader.ListNativeDataSourcesAsync()).ErrorCode);
            NativeConnectionGuard.AllowPrivateOverride = false;
            var secured = Connection();
            secured["url"] = "https://127.0.0.1:19693/";
            StringAssert.Contains((await reader.ListNativeDataSourcesAsync(secured)).Message, "not a public address");
        }
        finally { NativeConnectionGuard.AllowPrivateOverride = previous; }
    }
}
