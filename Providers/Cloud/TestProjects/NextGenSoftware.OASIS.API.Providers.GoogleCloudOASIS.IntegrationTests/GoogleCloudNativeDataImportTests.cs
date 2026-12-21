using System.Text;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using NextGenSoftware.OASIS.API.Core.Interfaces;
using NextGenSoftware.OASIS.API.Core.Objects.NativeData;
using NextGenSoftware.OASIS.API.Core.Queries;

namespace NextGenSoftware.OASIS.API.Providers.GoogleCloudOASIS.IntegrationTests;

/// <summary>Native data import against a disposable fake-gcs-server (OASIS_GCS_NATIVE_IMPORT=1, 127.0.0.1:4443).</summary>
[TestClass]
[DoNotParallelize]
public class GoogleCloudNativeDataImportTests
{
    private readonly string _bucket = "native-" + Guid.NewGuid().ToString("N");

    private NativeConnection Connection() => new()
        { ["endpoint"] = "http://127.0.0.1:4443/", ["accessToken"] = "emulator-token", ["projectId"] = "demo", ["buckets"] = _bucket };

    [TestMethod]
    public async Task ImportsAnotherApplicationsObjects()
    {
        if (Environment.GetEnvironmentVariable("OASIS_GCS_NATIVE_IMPORT") != "1") Assert.Inconclusive("No disposable storage emulator configured.");
        using var admin = new HttpClient { BaseAddress = new Uri("http://127.0.0.1:4443/") };
        async Task Post(string path, string body)
        {
            using var response = await admin.PostAsync(path, new StringContent(body, Encoding.UTF8, "application/json"));
            Assert.IsTrue(response.IsSuccessStatusCode, await response.Content.ReadAsStringAsync());
        }
        await Post("storage/v1/b?project=demo", $"{{\"name\":\"{_bucket}\"}}");
        foreach (var (name, body) in new[] { ("a.json", "{\"title\":\"Ada\",\"age\":36}"), ("b.txt", "plain"), ("d.json", "not json") })
            await Post($"upload/storage/v1/b/{_bucket}/o?uploadType=media&name={name}", body);

        var previous = NativeConnectionGuard.AllowPrivateOverride;
        NativeConnectionGuard.AllowPrivateOverride = true;
        try
        {
            var reader = new GoogleCloudOASIS();
            var sources = await reader.ListNativeDataSourcesAsync(Connection());
            Assert.IsFalse(sources.IsError, sources.Message);
            Assert.AreEqual(_bucket, sources.Result.Single().Name);

            var records = new List<NativeRecord>();
            string token = null!;
            do
            {
                var page = await reader.ReadNativeRecordsAsync(_bucket, token, 1, Connection());
                Assert.IsFalse(page.IsError, page.Message);
                records.AddRange(page.Result.Records);
                token = page.Result.ContinuationToken;
                Assert.IsTrue(records.Count <= 3, "paging did not advance");
            } while (token != null);
            CollectionAssert.AreEqual(new[] { "a.json", "b.txt", "d.json" }, records.Select(record => record.NativeKey).ToArray());
            Assert.AreEqual("Ada", records[0].Fields["title"]);
            Assert.AreEqual(36L, records[0].Fields["age"]);
            Assert.AreEqual(5L, records[1].Fields["size"]);
            Assert.IsFalse(records[2].Fields.ContainsKey("title"));
            // Virtual mappings: the same source is read in import order and filtered exactly.
            async Task<string[]> Found(string name, CosmicQueryComparisonOperator comparison, object value, int limit = 10)
            {
                var found = await ((INativeDataQueryProvider)reader).QueryNativePredicateRecordsAsync(_bucket,
                    new[] { new NativeRecordFilter(name, comparison, value) }, new[] { "title" }, limit, Connection());
                Assert.IsFalse(found.IsError, found.Message);
                return found.Result.Select(record => record.NativeKey).ToArray();
            }
            CollectionAssert.AreEqual(new[] { "a.json" }, await Found("title", CosmicQueryComparisonOperator.Equal, "Ada"));
            CollectionAssert.AreEqual(new[] { "b.txt", "d.json" }, await Found("title", CosmicQueryComparisonOperator.NotEqual, "Ada"));
            CollectionAssert.AreEqual(new[] { "b.txt" }, await Found("size", CosmicQueryComparisonOperator.Equal, 5));

            var redirected = new NativeConnection { ["serviceAccountJson"] = "{\"type\":\"service_account\",\"token_uri\":\"https://internal.invalid/token\"}", ["buckets"] = _bucket };
            Assert.AreEqual("NATIVE_IMPORT_CONNECTION_REFUSED", (await reader.ReadNativeRecordsAsync(_bucket, null!, 5, redirected)).ErrorCode);
            Assert.AreEqual("NATIVE_IMPORT_CONNECTION_REFUSED", (await reader.ListNativeDataSourcesAsync()).ErrorCode);
            NativeConnectionGuard.AllowPrivateOverride = false;
            Assert.AreEqual("NATIVE_IMPORT_CONNECTION_REFUSED", (await reader.ListNativeDataSourcesAsync(Connection())).ErrorCode);
        }
        finally { NativeConnectionGuard.AllowPrivateOverride = previous; }
    }
}
