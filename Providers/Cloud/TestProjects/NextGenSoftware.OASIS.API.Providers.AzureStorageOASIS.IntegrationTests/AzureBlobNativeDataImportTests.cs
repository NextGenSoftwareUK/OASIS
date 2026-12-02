using Azure.Storage;
using Azure.Storage.Blobs;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using NextGenSoftware.OASIS.API.Core.Interfaces;
using NextGenSoftware.OASIS.API.Core.Objects.NativeData;
using NextGenSoftware.OASIS.API.Core.Queries;

namespace NextGenSoftware.OASIS.API.Providers.AzureStorageOASIS.IntegrationTests;

/// <summary>Native data import against a disposable Azurite (OASIS_AZURITE_NATIVE_IMPORT_KEY, account "importfixture", 127.0.0.1:10000).</summary>
[TestClass]
[DoNotParallelize]
public class AzureBlobNativeDataImportTests
{
    private static readonly string? Key = Environment.GetEnvironmentVariable("OASIS_AZURITE_NATIVE_IMPORT_KEY");
    private readonly string _container = "native" + Guid.NewGuid().ToString("N")[..20];
    private const string Url = "http://127.0.0.1:10000/importfixture";

    private NativeConnection Connection(string? key = null) => new()
        { ["url"] = Url, ["accountName"] = "importfixture", ["accountKey"] = key ?? Key!, ["containers"] = _container };

    [TestMethod]
    public async Task ImportsAnotherApplicationsBlobs()
    {
        if (string.IsNullOrEmpty(Key)) Assert.Inconclusive("No disposable Azurite configured.");
        var admin = new BlobServiceClient(new Uri(Url), new StorageSharedKeyCredential("importfixture", Key));
        var container = (await admin.CreateBlobContainerAsync(_container)).Value;
        var previous = NativeConnectionGuard.AllowPrivateOverride;
        NativeConnectionGuard.AllowPrivateOverride = true;
        try
        {
            foreach (var (name, body) in new[] { ("a.json", "{\"title\":\"Ada\",\"age\":36}"), ("b/c.txt", "plain"), ("d.json", "not json") })
                await container.UploadBlobAsync(name, BinaryData.FromString(body));

            var reader = new AzureStorageOASIS("UseDevelopmentStorage=true");
            var sources = await reader.ListNativeDataSourcesAsync(Connection());
            Assert.IsFalse(sources.IsError, sources.Message);
            Assert.AreEqual(_container, sources.Result.Single().Name);

            var records = new List<NativeRecord>();
            string token = null!;
            do
            {
                var page = await reader.ReadNativeRecordsAsync(_container, token, 1, Connection());
                Assert.IsFalse(page.IsError, page.Message);
                records.AddRange(page.Result.Records);
                token = page.Result.ContinuationToken;
                Assert.IsTrue(records.Count <= 3, "paging did not advance");
            } while (token != null);
            CollectionAssert.AreEqual(new[] { "a.json", "b/c.txt", "d.json" }, records.Select(record => record.NativeKey).ToArray());
            Assert.AreEqual("Ada", records[0].Fields["title"]);
            Assert.AreEqual(36L, records[0].Fields["age"]);
            Assert.AreEqual(5L, records[1].Fields["size"]);
            Assert.IsFalse(records[2].Fields.ContainsKey("title"));
            Assert.IsTrue(records.SelectMany(record => record.Fields.Values).All(NativeRecord.IsSupportedValue));
            // Virtual mappings: the same source is read in import order and filtered exactly.
            async Task<string[]> Found(string name, CosmicQueryComparisonOperator comparison, object value, int limit = 10)
            {
                var found = await ((INativeDataQueryProvider)reader).QueryNativePredicateRecordsAsync(_container,
                    new[] { new NativeRecordFilter(name, comparison, value) }, new[] { "title" }, limit, Connection());
                Assert.IsFalse(found.IsError, found.Message);
                return found.Result.Select(record => record.NativeKey).ToArray();
            }
            CollectionAssert.AreEqual(new[] { "a.json" }, await Found("title", CosmicQueryComparisonOperator.Equal, "Ada"));
            CollectionAssert.AreEqual(new[] { "b/c.txt", "d.json" }, await Found("title", CosmicQueryComparisonOperator.NotEqual, "Ada"));
            CollectionAssert.AreEqual(new[] { "b/c.txt" }, await Found("size", CosmicQueryComparisonOperator.Equal, 5));
            CollectionAssert.AreEqual(new[] { "a.json" }, await Found("age", CosmicQueryComparisonOperator.GreaterThan, 30));

            var wrongKey = Convert.ToBase64String(new byte[32]);
            var wrong = await reader.ReadNativeRecordsAsync(_container, null!, 5, Connection(wrongKey));
            Assert.IsTrue(wrong.IsError);
            Assert.IsFalse(wrong.Message.Contains(wrongKey));
            Assert.AreEqual("NATIVE_IMPORT_CONNECTION_REFUSED", (await reader.ListNativeDataSourcesAsync()).ErrorCode);
            NativeConnectionGuard.AllowPrivateOverride = false;
            Assert.AreEqual("NATIVE_IMPORT_CONNECTION_REFUSED", (await reader.ListNativeDataSourcesAsync(Connection())).ErrorCode);
        }
        finally
        {
            NativeConnectionGuard.AllowPrivateOverride = previous;
            await container.DeleteAsync();
        }
    }
}
