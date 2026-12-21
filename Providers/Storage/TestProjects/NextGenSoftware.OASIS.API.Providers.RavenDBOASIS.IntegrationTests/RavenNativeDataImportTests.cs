using System.Text;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using NextGenSoftware.OASIS.API.Core.Interfaces;
using NextGenSoftware.OASIS.API.Core.Objects.NativeData;
using NextGenSoftware.OASIS.API.Core.Queries;

namespace NextGenSoftware.OASIS.API.Providers.RavenDBOASIS.IntegrationTests;

/// <summary>Native data import against a disposable unsecured RavenDB (OASIS_RAVEN_NATIVE_IMPORT=1, 127.0.0.1:18005).</summary>
[TestClass]
[DoNotParallelize]
public class RavenNativeDataImportTests
{
    private const string Url = "http://127.0.0.1:18005/";
    private readonly string _database = "native" + Guid.NewGuid().ToString("N");

    private NativeConnection Connection() => new() { ["url"] = Url, ["database"] = _database };

    [TestMethod]
    public async Task ImportsAnotherApplicationsDocuments()
    {
        if (Environment.GetEnvironmentVariable("OASIS_RAVEN_NATIVE_IMPORT") != "1") Assert.Inconclusive("No disposable RavenDB configured.");
        using var admin = new HttpClient { BaseAddress = new Uri(Url) };
        async Task Send(HttpMethod method, string path, string body)
        {
            using var request = new HttpRequestMessage(method, path) { Content = new StringContent(body, Encoding.UTF8, "application/json") };
            using var response = await admin.SendAsync(request);
            Assert.IsTrue(response.IsSuccessStatusCode, await response.Content.ReadAsStringAsync());
        }
        await Send(HttpMethod.Put, "admin/databases?name=" + _database + "&replicationFactor=1", "{\"DatabaseName\":\"" + _database + "\"}");
        var previous = NativeConnectionGuard.AllowPrivateOverride;
        NativeConnectionGuard.AllowPrivateOverride = true;
        try
        {
            async Task Put(string id, string collection, string fields) => await Send(HttpMethod.Put,
                $"databases/{_database}/docs?id={Uri.EscapeDataString(id)}",
                "{" + fields + ",\"@metadata\":{\"@collection\":\"" + collection + "\"}}");
            await Put("people/1", "People", "\"name\":\"Ada\",\"age\":36");
            await Put("orders/1", "Orders", "\"total\":1.5");
            await Put("people/2", "People", "\"name\":\"Bo\",\"active\":true,\"tags\":[1]");
            await Put("people/3", "People", "\"name\":\"Cy\"");

            var reader = new RavenDBOASIS(new[] { "http://reader.invalid:8080" }, "reader");
            var sources = await reader.ListNativeDataSourcesAsync(Connection());
            Assert.IsFalse(sources.IsError, sources.Message);
            CollectionAssert.AreEqual(new[] { "Orders", "People" }, sources.Result.Select(source => source.Name).ToArray());
            Assert.AreEqual(3, sources.Result[1].EstimatedRecordCount);

            var records = new List<NativeRecord>();
            string token = null!;
            do
            {
                var page = await reader.ReadNativeRecordsAsync("People", token, 1, Connection());
                Assert.IsFalse(page.IsError, page.Message);
                records.AddRange(page.Result.Records);
                token = page.Result.ContinuationToken;
                Assert.IsTrue(records.Count <= 3, "paging did not advance");
            } while (token != null);
            CollectionAssert.AreEqual(new[] { "people/1", "people/2", "people/3" }, records.Select(record => record.NativeKey).ToArray());
            Assert.AreEqual(36L, records[0].Fields["age"]);
            Assert.AreEqual(true, records[1].Fields["active"]);
            Assert.AreEqual("[1]", ((string)records[1].Fields["tags"]).Replace(" ", ""));
            Assert.IsFalse(records[0].Fields.ContainsKey("@metadata"));
            // Virtual mappings: the same source is read in import order and filtered exactly.
            async Task<string[]> Found(string name, CosmicQueryComparisonOperator comparison, object value, int limit = 10)
            {
                var found = await ((INativeDataQueryProvider)reader).QueryNativePredicateRecordsAsync("People",
                    new[] { new NativeRecordFilter(name, comparison, value) }, new[] { "age" }, limit, Connection());
                Assert.IsFalse(found.IsError, found.Message);
                return found.Result.Select(record => record.NativeKey).ToArray();
            }
            CollectionAssert.AreEqual(new[] { "people/1" }, await Found("age", CosmicQueryComparisonOperator.Equal, 36));
            CollectionAssert.AreEqual(new[] { "people/2" }, await Found("active", CosmicQueryComparisonOperator.Equal, true));
            CollectionAssert.AreEqual(new[] { "people/2", "people/3" }, await Found("age", CosmicQueryComparisonOperator.NotEqual, 36));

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
            await Send(HttpMethod.Delete, "admin/databases", "{\"DatabaseNames\":[\"" + _database + "\"],\"HardDelete\":true}");
        }
    }
}
