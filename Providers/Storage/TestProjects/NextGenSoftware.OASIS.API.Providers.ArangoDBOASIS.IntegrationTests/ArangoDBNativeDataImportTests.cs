using System.Net.Http.Headers;
using System.Text;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using NextGenSoftware.OASIS.API.Core.Objects.NativeData;

namespace NextGenSoftware.OASIS.API.Providers.ArangoDBOASIS.IntegrationTests;

/// <summary>
/// Native data import against a disposable local ArangoDB (OASIS_ARANGO_NATIVE_IMPORT_PASSWORD, root on 127.0.0.1:18530).
/// Creates its own database and drops it afterwards.
/// </summary>
[TestClass]
[DoNotParallelize]
public class ArangoDBNativeDataImportTests
{
    private static readonly string? Password = Environment.GetEnvironmentVariable("OASIS_ARANGO_NATIVE_IMPORT_PASSWORD");
    private readonly string _database = "native" + Guid.NewGuid().ToString("N");

    private NativeConnection Connection(string? password = null) => new()
    {
        ["url"] = "http://127.0.0.1:18530/", ["database"] = _database, ["username"] = "root", ["password"] = password ?? Password!
    };

    [TestMethod]
    public async Task ImportsAnotherApplicationsCollectionsWithoutWritingToThem()
    {
        if (string.IsNullOrEmpty(Password)) Assert.Inconclusive("No disposable ArangoDB configured.");
        using var admin = new HttpClient { BaseAddress = new Uri("http://127.0.0.1:18530/") };
        admin.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Basic",
            Convert.ToBase64String(Encoding.UTF8.GetBytes("root:" + Password)));
        async Task<string> Post(string path, string json)
        {
            using var response = await admin.PostAsync(path, new StringContent(json, Encoding.UTF8, "application/json"));
            var text = await response.Content.ReadAsStringAsync();
            Assert.IsTrue(response.IsSuccessStatusCode, text);
            return text;
        }

        await Post("_api/database", $"{{\"name\":\"{_database}\"}}");
        var previous = NativeConnectionGuard.AllowPrivateOverride;
        NativeConnectionGuard.AllowPrivateOverride = true;
        try
        {
            await Post($"_db/{_database}/_api/collection", "{\"name\":\"customers\"}");
            await Post($"_db/{_database}/_api/document/customers",
                "[{\"_key\":\"a\",\"name\":\"Ada\",\"age\":36,\"active\":true,\"tags\":[1],\"note\":null},{\"_key\":\"b\",\"name\":\"Bo\"},{\"_key\":\"c\",\"name\":\"Cy\"}]");

            var reader = new ArangoDBOASIS();
            var sources = await reader.ListNativeDataSourcesAsync(Connection());
            Assert.IsFalse(sources.IsError, sources.Message);
            Assert.AreEqual("customers", sources.Result.Single().Name);
            Assert.AreEqual(3L, sources.Result.Single().EstimatedRecordCount);

            var records = new List<NativeRecord>();
            string token = null!;
            do
            {
                var page = await reader.ReadNativeRecordsAsync("customers", token, 2, Connection());
                Assert.IsFalse(page.IsError, page.Message);
                records.AddRange(page.Result.Records);
                token = page.Result.ContinuationToken;
            } while (token != null);
            CollectionAssert.AreEqual(new[] { "a", "b", "c" }, records.Select(record => record.NativeKey).ToArray());
            Assert.AreEqual(36L, records[0].Fields["age"]);
            Assert.AreEqual(true, records[0].Fields["active"]);
            Assert.AreEqual("[1]", records[0].Fields["tags"]);
            Assert.IsNull(records[0].Fields["note"]);
            Assert.IsFalse(records[0].Fields.ContainsKey("_rev"));

            Assert.AreEqual("NATIVE_IMPORT_READ_FAILED", (await reader.ReadNativeRecordsAsync("_users", null!, 5, Connection())).ErrorCode);
            var wrong = await reader.ListNativeDataSourcesAsync(Connection("not-the-password-123"));
            Assert.IsTrue(wrong.IsError);
            Assert.IsFalse(wrong.Message.Contains("not-the-password-123"));
            Assert.AreEqual("NATIVE_IMPORT_CONNECTION_REFUSED", (await reader.ListNativeDataSourcesAsync()).ErrorCode);
            Assert.AreEqual($"arangodb://127.0.0.1:18530/{_database}", reader.DescribeNativeConnection(Connection()));

            NativeConnectionGuard.AllowPrivateOverride = false;
            var secured = Connection();
            secured["url"] = "https://127.0.0.1:18530/";
            var internalHost = await reader.ListNativeDataSourcesAsync(secured);
            Assert.AreEqual("NATIVE_IMPORT_CONNECTION_REFUSED", internalHost.ErrorCode);
            StringAssert.Contains(internalHost.Message, "not a public address");
        }
        finally
        {
            NativeConnectionGuard.AllowPrivateOverride = previous;
            using var dropped = await admin.DeleteAsync("_api/database/" + _database);
        }
    }
}
