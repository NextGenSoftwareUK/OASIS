using System.Text;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using NextGenSoftware.OASIS.API.Core.Objects.NativeData;
using NextGenSoftware.OASIS.API.Core.Queries;

namespace NextGenSoftware.OASIS.API.Providers.PouchDBOASIS.IntegrationTests;

/// <summary>Native data import against a disposable pouchdb-server (OASIS_POUCHDB_NATIVE_IMPORT=1, 127.0.0.1:15984).</summary>
[TestClass]
[DoNotParallelize]
public class PouchDbNativeDataImportTests
{
    private const string Url = "http://127.0.0.1:15984/";
    private readonly string _database = "native" + Guid.NewGuid().ToString("N");

    private NativeConnection Connection() => new() { ["url"] = Url, ["databases"] = _database };

    [TestMethod]
    public async Task ImportsAnotherApplicationsDocuments()
    {
        if (Environment.GetEnvironmentVariable("OASIS_POUCHDB_NATIVE_IMPORT") != "1") Assert.Inconclusive("No disposable pouchdb-server configured.");
        using var admin = new HttpClient { BaseAddress = new Uri(Url) };
        async Task Put(string path, string body)
        {
            using var response = await admin.PutAsync(path, new StringContent(body, Encoding.UTF8, "application/json"));
            Assert.IsTrue(response.IsSuccessStatusCode, await response.Content.ReadAsStringAsync());
        }
        await Put(_database, "");
        var previous = NativeConnectionGuard.AllowPrivateOverride;
        NativeConnectionGuard.AllowPrivateOverride = true;
        try
        {
            await Put(_database + "/b", "{\"title\":\"two\"}");
            await Put(_database + "/a", "{\"title\":\"one\",\"age\":36,\"tags\":[1]}");
            await Put(_database + "/c", "{\"title\":\"three\",\"active\":true}");

            var reader = new PouchDBOASIS("https://reader.invalid");
            Assert.AreEqual("PouchDBOASIS", reader.NativeDataProviderType.ToString());
            var sources = await reader.ListNativeDataSourcesAsync(Connection());
            Assert.IsFalse(sources.IsError, sources.Message);
            Assert.AreEqual(_database, sources.Result.Single().Name);

            var records = new List<NativeRecord>();
            string token = null!;
            do
            {
                var page = await reader.ReadNativeRecordsAsync(_database, token, 1, Connection());
                Assert.IsFalse(page.IsError, page.Message);
                records.AddRange(page.Result.Records);
                token = page.Result.ContinuationToken;
                Assert.IsTrue(records.Count <= 3, "paging did not advance");
            } while (token != null);
            CollectionAssert.AreEqual(new[] { "a", "b", "c" }, records.Select(record => record.NativeKey).ToArray());
            Assert.AreEqual(36L, records[0].Fields["age"]);
            Assert.AreEqual("[1]", records[0].Fields["tags"]);
            Assert.AreEqual(true, records[2].Fields["active"]);

            // Virtual mappings: the server filters the same database in place before the ordered limit.
            var found = await reader.QueryNativeRecordsAsync(_database, "title", "two", new[] { "title" }, 1, Connection());
            Assert.IsFalse(found.IsError, found.Message);
            Assert.AreEqual("b", found.Result.Single().NativeKey);
            Assert.AreEqual("two", found.Result.Single().Fields["title"]);
            async Task<string[]> Keys(CosmicQueryComparisonOperator comparison, object value, NativeRecordFunction function = NativeRecordFunction.None)
            {
                var matched = await reader.QueryNativePredicateRecordsAsync(_database,
                    new[] { new NativeRecordFilter("title", comparison, value, function) }, new[] { "title" }, 10, Connection());
                Assert.IsFalse(matched.IsError, matched.Message);
                return matched.Result.Select(record => record.NativeKey).ToArray();
            }
            CollectionAssert.AreEqual(new[] { "a", "c" }, await Keys(CosmicQueryComparisonOperator.NotEqual, "two"));
            CollectionAssert.AreEqual(new[] { "b", "c" }, await Keys(CosmicQueryComparisonOperator.Equal, "t", NativeRecordFunction.StartsWith));
            CollectionAssert.AreEqual(new[] { "c" }, await Keys(CosmicQueryComparisonOperator.Equal, "ee", NativeRecordFunction.EndsWith));
            Assert.AreEqual(0, (await Keys(CosmicQueryComparisonOperator.Equal, "tw")).Length);

            Assert.IsTrue((await reader.ReadNativeRecordsAsync("oasis_holons", null!, 5, Connection())).IsError);
            NativeConnectionGuard.AllowPrivateOverride = false;
            Assert.IsTrue((await reader.ListNativeDataSourcesAsync(Connection())).IsError);
        }
        finally
        {
            NativeConnectionGuard.AllowPrivateOverride = previous;
            using var dropped = await admin.DeleteAsync(_database);
        }
    }
}
