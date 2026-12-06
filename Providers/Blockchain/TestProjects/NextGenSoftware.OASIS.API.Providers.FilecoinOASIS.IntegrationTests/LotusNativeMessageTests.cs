using Microsoft.VisualStudio.TestTools.UnitTesting;
using NextGenSoftware.OASIS.API.Core.Objects.NativeData;

namespace NextGenSoftware.OASIS.API.Providers.FilecoinOASIS.IntegrationTests;

[TestClass]
public class LotusNativeMessageTests
{
    [TestMethod]
    public async Task ImportsExactMainnetMessagesAndProjectsExecutionReceipts()
    {
        Assert.AreEqual("true", Environment.GetEnvironmentVariable("GITHUB_ACTIONS"));
        const string source = "executed-messages";
        const string firstId = "bafy2bzacea47em4xsdsung5jtavl6a2zcu27mruawj2j473vax73tsmqm5u4k";
        const string secondId = "bafy2bzaceacpyf54uoe4skuajcanl3ty6k657orwexpa6ozg3w4qeg3tjg7b4";
        var connection = new NativeConnection
        {
            ["rpcUrl"] = "https://api.node.glif.io/rpc/v1",
            ["anchorHeight"] = "6604328",
            ["messageCids"] = secondId + "," + firstId
        };
        var reader = new LotusNativeMessageReader();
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

        var mapped = await reader.QueryNativeRecordsAsync(source, "gasUsed", 26240948L,
            ["height", "method", "exitCode", "valueAttoFil"], 1, connection);
        Assert.IsFalse(mapped.IsError, mapped.Message);
        var row = mapped.Result.Single();
        Assert.AreEqual(secondId, row.NativeKey);
        Assert.AreEqual(6604325L, row.Fields["height"]);
        Assert.AreEqual(5L, row.Fields["method"]);
        Assert.AreEqual(0L, row.Fields["exitCode"]);
        Assert.AreEqual("0", row.Fields["valueAttoFil"]);
        Assert.IsFalse(row.Fields.ContainsKey("receiptJson"));

        var otherSelection = new NativeConnection(connection) { ["messageCids"] = secondId };
        var invalidCursor = await reader.ReadNativeRecordsAsync(source, first.Result.ContinuationToken, 1, otherSelection);
        Assert.IsTrue(invalidCursor.IsError);
    }
}
