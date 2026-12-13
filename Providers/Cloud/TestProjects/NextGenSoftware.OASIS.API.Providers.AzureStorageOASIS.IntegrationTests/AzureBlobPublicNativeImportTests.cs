using System.Text.Json;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using NextGenSoftware.OASIS.API.Core.Objects.NativeData;

namespace NextGenSoftware.OASIS.API.Providers.AzureStorageOASIS.IntegrationTests;

[TestClass]
public sealed class AzureBlobPublicNativeImportTests
{
    [TestMethod]
    [TestCategory("RequiresSetting")]
    public async Task ImportsPublishedNycParquetPropertiesAndProjectsExactMetadata()
    {
        const string container = "nyctlc";
        const string firstKey = "yellow/puYear=2018/puMonth=5/part-00000-tid-8898858832658823408-a1de80bd-eed3-4d11-b9d4-fa74bfbd47bc-426339-118.c000.snappy.parquet";
        const string secondKey = "yellow/puYear=2018/puMonth=6/part-00000-tid-8898858832658823408-a1de80bd-eed3-4d11-b9d4-fa74bfbd47bc-426339-119.c000.snappy.parquet";
        const string thirdKey = "yellow/puYear=2018/puMonth=7/part-00000-tid-8898858832658823408-a1de80bd-eed3-4d11-b9d4-fa74bfbd47bc-426339-120.c000.snappy.parquet";
        var connection = new NativeConnection
        {
            ["publicAccount"] = "azureopendatastorage",
            ["publicContainer"] = container,
            ["publicBlobNames"] = JsonSerializer.Serialize(new[] { thirdKey, firstKey, secondKey })
        };
        using var deadline = new CancellationTokenSource(TimeSpan.FromSeconds(45));
        var token = deadline.Token;
        var reader = new AzureStorageOASIS("UseDevelopmentStorage=true");
        Assert.AreEqual("azureblob://azureopendatastorage.blob.core.windows.net/nyctlc", reader.DescribeNativeConnection(connection));

        var sources = await reader.ListNativeDataSourcesAsync(connection, token);
        Assert.IsFalse(sources.IsError, sources.Message);
        Assert.AreEqual(container, sources.Result.Single().Name);

        var first = await reader.ReadNativeRecordsAsync(container, null!, 1, connection, token);
        Assert.IsFalse(first.IsError, first.Message);
        var row = first.Result.Records.Single();
        Assert.AreEqual(firstKey, row.NativeKey);
        Assert.AreEqual(12482534L, row.Fields["size"]);
        Assert.IsNotNull(first.Result.ContinuationToken);

        var remaining = await reader.ReadNativeRecordsAsync(container, first.Result.ContinuationToken, 2, connection, token);
        Assert.IsFalse(remaining.IsError, remaining.Message);
        CollectionAssert.AreEqual(new[] { secondKey, thirdKey }, remaining.Result.Records.Select(r => r.NativeKey).ToArray());
        Assert.IsNull(remaining.Result.ContinuationToken);
        var unrelated = await reader.ReadNativeRecordsAsync("different-container", null!, 1, connection, token);
        Assert.IsTrue(unrelated.IsError);

        var query = await reader.QueryNativeRecordsAsync(container, "size", 10646576L, ["name", "etag", "lastModified"], 1, connection, token);
        Assert.IsFalse(query.IsError, query.Message);
        var projected = query.Result.Single();
        Assert.AreEqual(thirdKey, projected.NativeKey);
        Assert.AreEqual(thirdKey, projected.Fields["name"]);
        Assert.IsTrue(projected.Fields["lastModified"] is DateTime { Kind: DateTimeKind.Utc });
        Assert.IsTrue(projected.Fields["etag"] is string { Length: > 0 });
        Assert.AreEqual(3, projected.Fields.Count);
    }
}
