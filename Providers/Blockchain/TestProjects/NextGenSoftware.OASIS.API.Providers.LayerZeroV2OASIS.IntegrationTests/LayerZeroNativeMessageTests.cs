using Microsoft.VisualStudio.TestTools.UnitTesting;
using NextGenSoftware.OASIS.API.Core.Objects.NativeData;

namespace NextGenSoftware.OASIS.API.Providers.LayerZeroV2OASIS.IntegrationTests;

[TestClass]
public class LayerZeroNativeMessageTests
{
    [TestMethod]
    public async Task ImportsExactDeliveredV2MessagesAndProjectsPathwayFields()
    {
        Assert.AreEqual("true", Environment.GetEnvironmentVariable("GITHUB_ACTIONS"));
        const string source = "messages";
        const string firstId = "0x08b4a5e794638f2eee2459c3367f184690aac64015333aa5a9537b1b68c2350d";
        const string secondId = "0x5e9eb40e86d2d7ec62ec7d6a3d328828f328e36159283dbf7502735be98b260e";
        var connection = new NativeConnection
        {
            ["messageGuids"] = secondId + "," + firstId
        };
        var reader = new LayerZeroNativeMessageReader();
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

        var mapped = await reader.QueryNativeRecordsAsync(source, "destinationEndpointId", 30420L,
            ["sourceEndpointId", "delivered", "nonce", "destinationTransaction"], 1, connection);
        Assert.IsFalse(mapped.IsError, mapped.Message);
        var row = mapped.Result.Single();
        Assert.AreEqual(secondId, row.NativeKey);
        Assert.AreEqual(30101L, row.Fields["sourceEndpointId"]);
        Assert.AreEqual(true, row.Fields["delivered"]);
        Assert.AreEqual("30599", row.Fields["nonce"]);
        Assert.AreEqual("0x9ea9458741a74e5c424cb333abeb21034536547554000cdd517bcf806518b7fa", row.Fields["destinationTransaction"]);
        Assert.IsFalse(row.Fields.ContainsKey("messageJson"));

        var otherSelection = new NativeConnection(connection) { ["messageGuids"] = secondId };
        var invalidCursor = await reader.ReadNativeRecordsAsync(source, first.Result.ContinuationToken, 1, otherSelection);
        Assert.IsTrue(invalidCursor.IsError);
    }
}
