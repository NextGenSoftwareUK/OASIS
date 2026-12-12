using Microsoft.VisualStudio.TestTools.UnitTesting;
using NextGenSoftware.OASIS.API.Core.Enums;
using NextGenSoftware.OASIS.API.Core.Objects.NativeData;

namespace NextGenSoftware.OASIS.API.Providers.LayerZeroV2OASIS.IntegrationTests;

[TestClass]
public class LayerZeroNativeMessageTests
{
    [DataTestMethod]
    [DataRow("LayerZeroV2OASIS",
        "0x08b4a5e794638f2eee2459c3367f184690aac64015333aa5a9537b1b68c2350d", "0x5e9eb40e86d2d7ec62ec7d6a3d328828f328e36159283dbf7502735be98b260e", 30101L, 30420L,
        "30599", "0x9ea9458741a74e5c424cb333abeb21034536547554000cdd517bcf806518b7fa")]
    [DataRow("LayerZeroOASIS",
        "0x68c6bbd2cda79f23f9b5285e633536adcf02aadeaa3fbb5e92487c6bd59f98d2", "0xa2ebb5046ff587e6a268d5390b8b4341bf1a2682c838b40bd0f96e2b28644703", 109L, 181L,
        "146621", "0xd66b8030b4245de28194125e915d452ff3bdbaf3993e36801f2bacdf76df81e3")]
    public async Task ImportsExactDeliveredMessagesAndProjectsPathwayFields(
        string provider, string firstId, string secondId, long src, long dst, string nonce, string destinationTransaction)
    {
        Assert.AreEqual("true", Environment.GetEnvironmentVariable("GITHUB_ACTIONS"));
        const string source = "messages";
        var connection = new NativeConnection
        {
            ["messageGuids"] = secondId + "," + firstId
        };
        var reader = new LayerZeroNativeMessageReader(Enum.Parse<ProviderType>(provider));
        var sources = await reader.ListNativeDataSourcesAsync(connection);
        Assert.IsFalse(sources.IsError, sources.Message);
        Assert.AreEqual(source, sources.Result.Single().Name);
        var first = await reader.ReadNativeRecordsAsync(source, null, 1, connection);
        Assert.IsFalse(first.IsError, first.Message);
        Assert.AreEqual(firstId, first.Result.Records.Single().NativeKey);
        Assert.IsNotNull(first.Result.ContinuationToken);
        var next = await reader.ReadNativeRecordsAsync(source, first.Result.ContinuationToken, 1, connection);
        Assert.IsFalse(next.IsError, next.Message);
        Assert.AreEqual(secondId, next.Result.Records.Single().NativeKey);
        Assert.IsNull(next.Result.ContinuationToken);

        var mapped = await reader.QueryNativeRecordsAsync(source, "destinationEndpointId", dst,
            ["sourceEndpointId", "delivered", "nonce", "destinationTransaction"], 1, connection);
        Assert.IsFalse(mapped.IsError, mapped.Message);
        var row = mapped.Result.Single();
        Assert.AreEqual(secondId, row.NativeKey);
        Assert.AreEqual(src, row.Fields["sourceEndpointId"]);
        Assert.AreEqual(true, row.Fields["delivered"]);
        Assert.AreEqual(nonce, row.Fields["nonce"]);
        Assert.AreEqual(destinationTransaction, row.Fields["destinationTransaction"]);
        Assert.IsFalse(row.Fields.ContainsKey("messageJson"));

        var otherSelection = new NativeConnection(connection) { ["messageGuids"] = secondId };
        var invalidCursor = await reader.ReadNativeRecordsAsync(source, first.Result.ContinuationToken, 1, otherSelection);
        Assert.IsTrue(invalidCursor.IsError);
    }
}
