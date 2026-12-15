using System;
using System.Linq;
using System.Text.Json;
using System.Threading.Tasks;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using NextGenSoftware.OASIS.API.Core.Objects.NativeData;

namespace NextGenSoftware.OASIS.API.Providers.OracleObjectStorageOASIS.UnitTests;

[TestClass]
public sealed class OracleObjectStorageNativeMetadataImportTests
{
    [TestMethod, TestCategory("RequiresSetting")]
    public async Task ImportsExactPublicBucketObjectMetadataAndProjectsFields()
    {
        Assert.AreEqual("true", Environment.GetEnvironmentVariable("GITHUB_ACTIONS"));
        const string source = "objectstorage.us-phoenix-1.oraclecloud.com/n/oraclebigdatadb/b/workshop-data/o";
        const string firstKey = "bds-livelabs/download-all-objstore.sh";
        const string secondKey = "bds-livelabs/env.sh";
        var connection = new NativeConnection
        {
            ["region"] = "us-phoenix-1",
            ["namespace"] = "oraclebigdatadb",
            ["bucket"] = "workshop-data",
            ["keys"] = JsonSerializer.Serialize(new[] { secondKey, firstKey })
        };
        var reader = new OracleObjectStorageNativeMetadataReader();
        var listed = await reader.ListNativeDataSourcesAsync(connection);
        Assert.IsFalse(listed.IsError, listed.Message);
        Assert.AreEqual(source, listed.Result.Single().Name);

        var first = await reader.ReadNativeRecordsAsync(source, null, 1, connection);
        Assert.IsFalse(first.IsError, first.Message);
        Assert.AreEqual(firstKey, first.Result.Records.Single().NativeKey);
        Assert.IsNotNull(first.Result.ContinuationToken);
        var next = await reader.ReadNativeRecordsAsync(source, first.Result.ContinuationToken, 1, connection);
        Assert.IsFalse(next.IsError, next.Message);
        Assert.AreEqual(secondKey, next.Result.Records.Single().NativeKey);
        Assert.IsNull(next.Result.ContinuationToken);

        var projection = await reader.QueryNativeRecordsAsync(source, "OciObjectKey", secondKey,
            ["OciObjectBytes", "OciObjectETag", "OciObjectMediaType"], 1, connection);
        Assert.IsFalse(projection.IsError, projection.Message);
        var row = projection.Result.Single();
        Assert.AreEqual(secondKey, row.NativeKey);
        Assert.IsTrue((long)row.Fields["OciObjectBytes"] > 0);
        Assert.IsFalse(string.IsNullOrEmpty((string)row.Fields["OciObjectETag"]));
        Assert.AreEqual("text/x-sh", row.Fields["OciObjectMediaType"]);
        Assert.IsFalse(row.Fields.ContainsKey("OciObjectKey"));

        var narrowed = new NativeConnection(connection) { ["keys"] = JsonSerializer.Serialize(new[] { secondKey }) };
        Assert.IsTrue((await reader.ReadNativeRecordsAsync(source, first.Result.ContinuationToken, 1, narrowed)).IsError);
        var missing = new NativeConnection(connection) { ["keys"] = JsonSerializer.Serialize(new[] { "track4-no-such-object" }) };
        var empty = await reader.ReadNativeRecordsAsync(source, null, 1, missing);
        Assert.IsFalse(empty.IsError, empty.Message);
        Assert.AreEqual(0, empty.Result.Records.Count);
        Assert.IsNull(empty.Result.ContinuationToken);
    }
}
