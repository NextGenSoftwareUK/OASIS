using System.Net.Http.Headers;
using System.Text;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using NextGenSoftware.OASIS.API.Core.Interfaces;
using NextGenSoftware.OASIS.API.Core.Objects.NativeData;
using NextGenSoftware.OASIS.API.Core.Queries;

namespace NextGenSoftware.OASIS.API.Providers.FirebaseOASIS.IntegrationTests;

/// <summary>Native data import against a disposable Realtime Database emulator (OASIS_FIREBASE_NATIVE_IMPORT_URL).</summary>
[TestClass]
[DoNotParallelize]
public class FirebaseNativeDataImportTests
{
    private static readonly string? Url = Environment.GetEnvironmentVariable("OASIS_FIREBASE_NATIVE_IMPORT_URL");
    private const string Space = "demo-oasis-native-import";

    private static NativeConnection Connection() => new() { ["url"] = Url!, ["namespace"] = Space };

    [TestMethod]
    public async Task ImportsAnotherApplicationsNodesWithoutWritingToThem()
    {
        if (string.IsNullOrEmpty(Url)) Assert.Inconclusive("No disposable Firebase emulator configured.");
        using var admin = new HttpClient { BaseAddress = new Uri(Url) };
        admin.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", "owner");
        async Task Put(string path, string json)
        {
            using var response = await admin.PutAsync($"{path}.json?ns={Space}", new StringContent(json, Encoding.UTF8, "application/json"));
            Assert.IsTrue(response.IsSuccessStatusCode, await response.Content.ReadAsStringAsync());
        }

        var previous = NativeConnectionGuard.AllowPrivateOverride;
        NativeConnectionGuard.AllowPrivateOverride = true;
        try
        {
            await Put(".settings/rules", "{\"rules\":{\".read\":true,\".write\":false}}");
            await Put("customers", "{\"2\":{\"name\":\"two\"},\"10\":{\"name\":\"ten\"},\"ada\":{\"name\":\"Ada\",\"age\":36,\"tags\":[\"x\"]},\"bo\":\"just text\"}");
            await Put("oasis_holons", "{\"a\":1}");
            var before = await admin.GetStringAsync($".json?ns={Space}");

            var reader = new FirebaseOASIS("https://reader.invalid");
            var sources = await reader.ListNativeDataSourcesAsync(Connection());
            Assert.IsFalse(sources.IsError, sources.Message);
            CollectionAssert.AreEqual(new[] { "customers" }, sources.Result.Select(source => source.Name).ToArray());

            var records = new List<NativeRecord>();
            string token = null!;
            do
            {
                var page = await reader.ReadNativeRecordsAsync("customers", token, 1, Connection());
                Assert.IsFalse(page.IsError, page.Message);
                Assert.AreEqual(1, page.Result.Records.Count);
                records.AddRange(page.Result.Records);
                token = page.Result.ContinuationToken;
            } while (token != null);
            CollectionAssert.AreEqual(new[] { "2", "10", "ada", "bo" }, records.Select(record => record.NativeKey).ToArray());
            Assert.AreEqual(36L, records[2].Fields["age"]);
            Assert.AreEqual("[\"x\"]", records[2].Fields["tags"]);
            Assert.AreEqual("just text", records[3].Fields["value"]);
            // Virtual mappings: the same source is read in import order and filtered exactly.
            async Task<string[]> Found(string name, CosmicQueryComparisonOperator comparison, object value, int limit = 10)
            {
                var found = await ((INativeDataQueryProvider)reader).QueryNativePredicateRecordsAsync("customers",
                    new[] { new NativeRecordFilter(name, comparison, value) }, new[] { "name" }, limit, Connection());
                Assert.IsFalse(found.IsError, found.Message);
                return found.Result.Select(record => record.NativeKey).ToArray();
            }
            CollectionAssert.AreEqual(new[] { "ada" }, await Found("name", CosmicQueryComparisonOperator.Equal, "Ada"));
            CollectionAssert.AreEqual(new[] { "2", "10", "bo" }, await Found("name", CosmicQueryComparisonOperator.NotEqual, "Ada"));
            CollectionAssert.AreEqual(new[] { "ada" }, await Found("age", CosmicQueryComparisonOperator.GreaterThan, 30));
            CollectionAssert.AreEqual(new[] { "bo" }, await Found("value", CosmicQueryComparisonOperator.Equal, "just text"));
            Assert.AreEqual(before, await admin.GetStringAsync($".json?ns={Space}"));

            Assert.AreEqual("NATIVE_IMPORT_READ_FAILED", (await reader.ReadNativeRecordsAsync("oasis_holons", null!, 5, Connection())).ErrorCode);
            Assert.AreEqual("NATIVE_IMPORT_CONNECTION_REFUSED", (await reader.ListNativeDataSourcesAsync()).ErrorCode);
            NativeConnectionGuard.AllowPrivateOverride = false;
            var internalHost = await reader.ListNativeDataSourcesAsync(new NativeConnection { ["url"] = "https://127.0.0.1:9000/" });
            Assert.AreEqual("NATIVE_IMPORT_CONNECTION_REFUSED", internalHost.ErrorCode);
            StringAssert.Contains(internalHost.Message, "not a public address");
        }
        finally
        {
            NativeConnectionGuard.AllowPrivateOverride = previous;
            using var removed = await admin.DeleteAsync($".json?ns={Space}");
        }
    }
}
