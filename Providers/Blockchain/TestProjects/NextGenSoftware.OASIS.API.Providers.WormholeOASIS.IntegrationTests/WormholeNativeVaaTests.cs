using Microsoft.VisualStudio.TestTools.UnitTesting;
using NextGenSoftware.OASIS.API.Core.Objects.NativeData;

namespace NextGenSoftware.OASIS.API.Providers.WormholeOASIS.IntegrationTests;

[TestClass]
public class WormholeNativeVaaTests
{
    [TestMethod]
    public async Task ImportsExactSignedVaasAndProjectsBinaryMessageFields()
    {
        Assert.AreEqual("true", Environment.GetEnvironmentVariable("GITHUB_ACTIONS"));
        const string source = "signed-vaas";
        const string firstId = "114175";
        const string secondId = "114176";
        const string emitter = "ffcec24e0f2cdeade143c339b81a2e8861c0bffcb7e46dfb705e28d6dff9d8cf";
        const string prefix = "1/" + emitter + "/";
        var connection = new NativeConnection
        {
            ["emitterChain"] = "1", ["emitterAddress"] = emitter, ["sequences"] = secondId + "," + firstId
        };
        var reader = new WormholeNativeVaaReader();
        var sources = await reader.ListNativeDataSourcesAsync(connection);
        Assert.IsFalse(sources.IsError, sources.Message);
        Assert.AreEqual(source, sources.Result.Single().Name);
        var first = await reader.ReadNativeRecordsAsync(source, null, 1, connection);
        Assert.IsFalse(first.IsError, first.Message);
        Assert.AreEqual(prefix + firstId, first.Result.Records.Single().NativeKey);
        Assert.IsNotNull(first.Result.ContinuationToken);
        var next = await reader.ReadNativeRecordsAsync(source, first.Result.ContinuationToken, 1, connection);
        Assert.IsFalse(next.IsError, next.Message);
        Assert.AreEqual(prefix + secondId, next.Result.Records.Single().NativeKey);
        Assert.IsNull(next.Result.ContinuationToken);

        var mapped = await reader.QueryNativeRecordsAsync(source, "sequence", secondId,
            ["guardianSetIndex", "guardianSignatureCount", "timestampUnixSeconds", "consistencyLevel"], 1, connection);
        Assert.IsFalse(mapped.IsError, mapped.Message);
        var row = mapped.Result.Single();
        Assert.AreEqual(prefix + secondId, row.NativeKey);
        Assert.AreEqual(7L, row.Fields["guardianSetIndex"]);
        Assert.AreEqual(13L, row.Fields["guardianSignatureCount"]);
        Assert.AreEqual(1796465663L, row.Fields["timestampUnixSeconds"]);
        Assert.AreEqual(1L, row.Fields["consistencyLevel"]);
        Assert.IsFalse(row.Fields.ContainsKey("vaaBase64"));

        var otherSelection = new NativeConnection(connection) { ["sequences"] = secondId };
        var invalidCursor = await reader.ReadNativeRecordsAsync(source, first.Result.ContinuationToken, 1, otherSelection);
        Assert.IsTrue(invalidCursor.IsError);
    }
}
