using System.Net.Http.Headers;
using System.Text;
using System.Text.Json;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using NextGenSoftware.OASIS.API.Core.Objects.NativeData;

namespace NextGenSoftware.OASIS.API.Providers.CouchbaseOASIS.IntegrationTests;

/// <summary>
/// Native data import against a disposable Couchbase with bucket "app" (OASIS_COUCHBASE_NATIVE_IMPORT_PASSWORD,
/// Administrator, query service 127.0.0.1:8093).
/// </summary>
[TestClass]
[DoNotParallelize]
public class CouchbaseNativeDataImportTests
{
    private static readonly string? Password = Environment.GetEnvironmentVariable("OASIS_COUCHBASE_NATIVE_IMPORT_PASSWORD");
    private const string Url = "http://127.0.0.1:8093/";
    private readonly string _scope = "s" + Guid.NewGuid().ToString("N")[..20];

    private NativeConnection Connection(string? password = null) => new()
    {
        ["url"] = Url, ["username"] = "Administrator", ["password"] = password ?? Password!, ["bucket"] = "app",
        ["collections"] = _scope + ".people"
    };

    [TestMethod]
    public async Task ImportsAnotherApplicationsDocuments()
    {
        if (string.IsNullOrEmpty(Password)) Assert.Inconclusive("No disposable Couchbase configured.");
        using var admin = new HttpClient { BaseAddress = new Uri(Url) };
        admin.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Basic",
            Convert.ToBase64String(Encoding.UTF8.GetBytes("Administrator:" + Password)));
        async Task Sql(string statement)
        {
            // Keyspaces created a moment ago can take a while to be visible to the query service.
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
        await Sql($"CREATE SCOPE app.{_scope}");
        await Sql($"CREATE COLLECTION app.{_scope}.people");
        var previous = NativeConnectionGuard.AllowPrivateOverride;
        NativeConnectionGuard.AllowPrivateOverride = true;
        try
        {
            await Sql($"INSERT INTO app.{_scope}.people (KEY, VALUE) VALUES ('b', {{\"name\":\"Bo\"}}), " +
                "('a', {\"name\":\"Ada\",\"age\":36,\"active\":true,\"tags\":[1]}), ('c', {\"name\":\"Cy\"})");

            var reader = new CouchbaseOASIS("couchbase://reader.invalid", "unused", "unused", "reader");
            var sources = await reader.ListNativeDataSourcesAsync(Connection());
            Assert.IsFalse(sources.IsError, sources.Message);
            Assert.AreEqual(_scope + ".people", sources.Result.Single().Name);

            // A collection created a moment ago can answer an index-free scan with only part of its documents, even with
            // request_plus consistency. Wait for it to settle, then require a further write to be visible at once.
            for (var attempt = 0; ; attempt++)
            {
                var settled = await reader.ReadNativeRecordsAsync(_scope + ".people", null!, 10, Connection());
                Assert.IsFalse(settled.IsError, settled.Message);
                if (settled.Result.Records.Count == 3) break;
                Assert.IsTrue(attempt < 60, "The new collection never showed all three documents.");
                await Task.Delay(500);
            }
            await Sql($"INSERT INTO app.{_scope}.people (KEY, VALUE) VALUES ('d', {{\"name\":\"Di\"}})");
            var after = await reader.ReadNativeRecordsAsync(_scope + ".people", null!, 10, Connection());
            Assert.IsFalse(after.IsError, after.Message);
            Assert.AreEqual("a,b,c,d", string.Join(",", after.Result.Records.Select(record => record.NativeKey)));

            var records = new List<NativeRecord>();
            string token = null!;
            do
            {
                var page = await reader.ReadNativeRecordsAsync(_scope + ".people", token, 1, Connection());
                Assert.IsFalse(page.IsError, page.Message);
                records.AddRange(page.Result.Records);
                token = page.Result.ContinuationToken;
                Assert.IsTrue(records.Count <= 4, "paging did not advance");
            } while (token != null);
            Assert.AreEqual("a,b,c,d", string.Join(",", records.Select(record => record.NativeKey)));
            Assert.AreEqual(36L, records[0].Fields["age"]);
            Assert.AreEqual(true, records[0].Fields["active"]);

            var wrong = await reader.ListNativeDataSourcesAsync(Connection("not-the-password-123"));
            Assert.IsTrue(wrong.IsError);
            Assert.IsFalse(wrong.Message.Contains("not-the-password-123"));
            var own = Connection();
            own["bucket"] = "oasis";
            Assert.AreEqual("NATIVE_IMPORT_CONNECTION_REFUSED", (await reader.ListNativeDataSourcesAsync(own)).ErrorCode);
            Assert.AreEqual("NATIVE_IMPORT_CONNECTION_REFUSED", (await reader.ListNativeDataSourcesAsync()).ErrorCode);
            NativeConnectionGuard.AllowPrivateOverride = false;
            Assert.AreEqual("NATIVE_IMPORT_CONNECTION_REFUSED", (await reader.ListNativeDataSourcesAsync(Connection())).ErrorCode);
        }
        finally
        {
            NativeConnectionGuard.AllowPrivateOverride = previous;
            await Sql($"DROP SCOPE app.{_scope}");
        }
    }
}
