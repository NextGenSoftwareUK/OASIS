using System.Text.Json;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using NextGenSoftware.OASIS.API.Core.Objects.NativeData;

namespace NextGenSoftware.OASIS.API.Providers.TigrisOASIS.IntegrationTests;

[TestClass]
public sealed class TigrisPublicObjectImportTests
{
    [TestMethod]
    [TestCategory("RequiresSetting")]
    public async Task ImportsPublishedHeliosObjectsAndProjectsTypedMetadata()
    {
        const string bucket = "zeus-public";
        const string root = "helios/v1/helios-v1-historical-0.06-hourly.zarr/";
        const string attributes = root + ".zattrs";
        const string group = root + ".zgroup";
        const string metadata = root + ".zmetadata";
        var connection = new NativeConnection
        {
            ["publicBucket"] = bucket,
            ["publicObjectKeys"] = JsonSerializer.Serialize(new[] { metadata, attributes, group })
        };
        using var deadline = new CancellationTokenSource(TimeSpan.FromSeconds(45));
        var token = deadline.Token;
        var reader = new TigrisOASIS("reader", "reader");
        Assert.AreEqual("s3://zeus-public.t3.tigrisfiles.io", reader.DescribeVirtualQueryConnection(connection));

        var sources = await reader.ListNativeDataSourcesAsync(connection, token);
        Assert.IsFalse(sources.IsError, sources.Message);
        Assert.AreEqual(bucket, sources.Result.Single().Name);

        var first = await reader.ReadNativeRecordsAsync(bucket, null, 1, connection, token);
        Assert.IsFalse(first.IsError, first.Message);
        Assert.AreEqual(attributes, first.Result.Records.Single().NativeKey);
        Assert.IsNotNull(first.Result.ContinuationToken);
        var rest = await reader.ReadNativeRecordsAsync(bucket, first.Result.ContinuationToken, 2, connection, token);
        Assert.IsFalse(rest.IsError, rest.Message);
        CollectionAssert.AreEqual(new[] { group, metadata }, rest.Result.Records.Select(r => r.NativeKey).ToArray());
        Assert.IsNull(rest.Result.ContinuationToken);

        var projected = await reader.QueryNativeRecordsAsync(bucket, "size", 4626L, ["size", "etag", "lastModified"], 1, connection, token);
        Assert.IsFalse(projected.IsError, projected.Message);
        var match = projected.Result.Single();
        Assert.AreEqual(metadata, match.NativeKey);
        Assert.AreEqual(4626L, match.Fields["size"]);
        Assert.AreEqual("7b54f384ab3199a99a4f90f9bfc86de9", match.Fields["etag"]);
        Assert.IsTrue(match.Fields["lastModified"] is DateTime { Kind: DateTimeKind.Utc });
        Assert.AreEqual(3, match.Fields.Count);
    }
}
