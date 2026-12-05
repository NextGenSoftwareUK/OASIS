using Microsoft.VisualStudio.TestTools.UnitTesting;
using NextGenSoftware.OASIS.API.Core.Objects.NativeData;

namespace NextGenSoftware.OASIS.API.Providers.FarcasterOASIS.IntegrationTests;

[TestClass]
public class SnapchainNativeCastTests
{
    [TestMethod]
    public async Task ImportsExactSnapchainCastsAndProjectsTypedMetadata()
    {
        Assert.AreEqual("true", Environment.GetEnvironmentVariable("GITHUB_ACTIONS"));
        const string source = "casts";
        const string firstId = "0x950781f5e58c3b78b991967923770646a58d6f1b";
        const string secondId = "0xbae283c3b38b96513e17dd728b2e5407f95f9ee6";
        var connection = new NativeConnection
        {
            ["endpoint"] = "https://haatz.quilibrium.com/",
            ["fid"] = "3",
            ["castHashes"] = secondId + "," + firstId
        };
        var reader = new SnapchainNativeCastReader();
        var sources = await reader.ListNativeDataSourcesAsync(connection);
        Assert.IsFalse(sources.IsError, sources.Message);
        Assert.AreEqual(source, sources.Result.Single().Name);
        var first = await reader.ReadNativeRecordsAsync(source, null, 1, connection);
        Assert.IsFalse(first.IsError, first.Message);
        Assert.AreEqual("3:" + firstId, first.Result.Records.Single().NativeKey);
        Assert.IsNotNull(first.Result.ContinuationToken);
        var next = await reader.ReadNativeRecordsAsync(source, first.Result.ContinuationToken, 1, connection);
        Assert.IsFalse(next.IsError, next.Message);
        Assert.AreEqual("3:" + secondId, next.Result.Records.Single().NativeKey);
        Assert.IsNull(next.Result.ContinuationToken);

        var mapped = await reader.QueryNativeRecordsAsync(source, "castHash", secondId,
            ["fid", "timestampFarcasterSeconds", "mentionCount", "text"], 1, connection);
        Assert.IsFalse(mapped.IsError, mapped.Message);
        var row = mapped.Result.Single();
        Assert.AreEqual("3:" + secondId, row.NativeKey);
        Assert.AreEqual(3L, row.Fields["fid"]);
        Assert.AreEqual(60213339L, row.Fields["timestampFarcasterSeconds"]);
        Assert.AreEqual(0L, row.Fields["mentionCount"]);
        Assert.AreEqual(104, ((string)row.Fields["text"]).Length);
        Assert.IsFalse(row.Fields.ContainsKey("castJson"));

        var otherSelection = new NativeConnection(connection) { ["castHashes"] = secondId };
        var invalidCursor = await reader.ReadNativeRecordsAsync(source, first.Result.ContinuationToken, 1, otherSelection);
        Assert.IsTrue(invalidCursor.IsError);
    }
}
