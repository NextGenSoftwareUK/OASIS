using System.Net.Http.Headers;
using System.Text;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using NextGenSoftware.OASIS.API.Core.Objects.NativeData;
using NextGenSoftware.OASIS.API.Core.Queries;

namespace NextGenSoftware.OASIS.API.Providers.ElasticsearchOASIS.IntegrationTests;

/// <summary>Native data import against a disposable local Elasticsearch (OASIS_SEARCH_NATIVE_IMPORT_PASSWORD, 127.0.0.1:19200).</summary>
[TestClass]
[DoNotParallelize]
public class ElasticsearchNativeDataImportTests
{
    private static readonly string? Password = Environment.GetEnvironmentVariable("OASIS_SEARCH_NATIVE_IMPORT_PASSWORD");
    private readonly string _index = "native" + Guid.NewGuid().ToString("N");

    private static NativeConnection Connection(string? password = null) => new()
    {
        ["url"] = "http://127.0.0.1:19200/", ["username"] = "elastic", ["password"] = password ?? Password!
    };

    [TestMethod]
    public async Task ImportsAnotherApplicationsIndicesWithoutWritingToThem()
    {
        if (string.IsNullOrEmpty(Password)) Assert.Inconclusive("No disposable Elasticsearch configured.");
        using var admin = new HttpClient { BaseAddress = new Uri("http://127.0.0.1:19200/") };
        admin.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Basic",
            Convert.ToBase64String(Encoding.UTF8.GetBytes("elastic:" + Password)));
        async Task Put(string path, string json)
        {
            using var response = await admin.PutAsync(path, new StringContent(json, Encoding.UTF8, "application/json"));
            Assert.IsTrue(response.IsSuccessStatusCode, await response.Content.ReadAsStringAsync());
        }

        var previous = NativeConnectionGuard.AllowPrivateOverride;
        NativeConnectionGuard.AllowPrivateOverride = true;
        try
        {
            await Put(_index + "/_doc/a?refresh=true", "{\"name\":\"Ada\",\"age\":36,\"active\":true,\"tags\":[1],\"note\":null}");
            await Put(_index + "/_doc/b?refresh=true", "{\"name\":\"Bo\"}");
            await Put(_index + "/_doc/c?refresh=true", "{\"name\":\"Cy\"}");

            var reader = new ElasticsearchOASIS("http://reader.invalid");
            var sources = await reader.ListNativeDataSourcesAsync(Connection());
            Assert.IsFalse(sources.IsError, sources.Message);
            Assert.AreEqual(3L, sources.Result.Single(source => source.Name == _index).EstimatedRecordCount);

            var records = new List<NativeRecord>();
            string token = null!;
            do
            {
                var page = await reader.ReadNativeRecordsAsync(_index, token, 2, Connection());
                Assert.IsFalse(page.IsError, page.Message);
                records.AddRange(page.Result.Records);
                token = page.Result.ContinuationToken;
            } while (token != null);
            CollectionAssert.AreEquivalent(new[] { "a", "b", "c" }, records.Select(record => record.NativeKey).ToArray());
            var ada = records.Single(record => record.NativeKey == "a").Fields;
            Assert.AreEqual(36L, ada["age"]);
            Assert.AreEqual(true, ada["active"]);
            Assert.AreEqual("[1]", ada["tags"]);
            Assert.IsNull(ada["note"]);

            // Virtual mappings: the engine filters in place by the index mapping before the ordered limit.
            await Put(_index + "/_doc/b?refresh=true", "{\"name\":\"Bo\",\"age\":20,\"active\":false}");
            async Task<string> Keys(string field, CosmicQueryComparisonOperator comparison, object value)
            {
                var found = await reader.QueryNativePredicateRecordsAsync(_index, new[] { new NativeRecordFilter(field, comparison, value) },
                    new[] { "name" }, 10, Connection());
                Assert.IsFalse(found.IsError, found.Message);
                return string.Join(",", found.Result.Select(record => record.NativeKey).OrderBy(key => key, StringComparer.Ordinal));
            }
            Assert.AreEqual("a", await Keys("name", CosmicQueryComparisonOperator.Equal, "Ada"));
            Assert.AreEqual("", await Keys("name", CosmicQueryComparisonOperator.Equal, "ada"));
            Assert.AreEqual("b,c", await Keys("name", CosmicQueryComparisonOperator.NotEqual, "Ada"));
            Assert.AreEqual("a", await Keys("age", CosmicQueryComparisonOperator.GreaterThan, 30));
            Assert.AreEqual("a,c", await Keys("age", CosmicQueryComparisonOperator.NotEqual, 20));
            Assert.AreEqual("b", await Keys("active", CosmicQueryComparisonOperator.Equal, false));
            var arrays = await reader.QueryNativeRecordsAsync(_index, "tags", 1, new[] { "name" }, 5, Connection());
            Assert.AreEqual("NATIVE_QUERY_INVALID", arrays.ErrorCode, arrays.Message);

            Assert.AreEqual("NATIVE_IMPORT_READ_FAILED", (await reader.ReadNativeRecordsAsync(".security", null!, 5, Connection())).ErrorCode);
            var wrong = await reader.ListNativeDataSourcesAsync(Connection("not-the-password-123"));
            Assert.IsTrue(wrong.IsError);
            Assert.IsFalse(wrong.Message.Contains("not-the-password-123"));
            Assert.AreEqual("NATIVE_IMPORT_CONNECTION_REFUSED", (await reader.ListNativeDataSourcesAsync()).ErrorCode);
            Assert.AreEqual("elasticsearch://127.0.0.1:19200", reader.DescribeNativeConnection(Connection()));

            NativeConnectionGuard.AllowPrivateOverride = false;
            var secured = Connection();
            secured["url"] = "https://127.0.0.1:19200/";
            var internalHost = await reader.ListNativeDataSourcesAsync(secured);
            Assert.AreEqual("NATIVE_IMPORT_CONNECTION_REFUSED", internalHost.ErrorCode);
            StringAssert.Contains(internalHost.Message, "not a public address");
        }
        finally
        {
            NativeConnectionGuard.AllowPrivateOverride = previous;
            using var dropped = await admin.DeleteAsync(_index);
        }
    }
}
