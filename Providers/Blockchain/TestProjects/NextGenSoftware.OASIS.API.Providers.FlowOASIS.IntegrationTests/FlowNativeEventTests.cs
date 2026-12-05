using Microsoft.VisualStudio.TestTools.UnitTesting;
using NextGenSoftware.OASIS.API.Core.Objects.NativeData;

namespace NextGenSoftware.OASIS.API.Providers.FlowOASIS.IntegrationTests;

[TestClass]
public class FlowNativeEventTests
{
    [TestMethod]
    public async Task ImportsSealedFlowEventPagesAndProjectsCadenceFixedPointAndOptionalAddress()
    {
        Assert.AreEqual("true", Environment.GetEnvironmentVariable("GITHUB_ACTIONS"));
        const string source = "A.1654653399040a61.FlowToken.TokensDeposited";
        const string block = "173338490";
        const string firstKey = "ddf336191fb162bf7ad1000a0ce64b76d6144a9f34236572d70067e05a28fd44:3";
        const string secondKey = "922fce2dd79f75c05e55d30f5133b8e343cc36d93c979f779768daa0ec5c57f9:23";
        var connection = new NativeConnection
        {
            ["endpoint"] = "https://rest-mainnet.onflow.org/v1/", ["chainId"] = "flow-mainnet",
            ["eventType"] = source, ["fromBlock"] = block, ["toBlock"] = block
        };
        var reader = new FlowNativeEventReader();
        var discovered = await reader.ListNativeDataSourcesAsync(connection);
        Assert.IsFalse(discovered.IsError, discovered.Message);
        Assert.AreEqual(source, discovered.Result.Single().Name);

        var first = await reader.ReadNativeRecordsAsync(source, null, 1, connection);
        Assert.IsFalse(first.IsError, first.Message);
        Assert.AreEqual(firstKey, first.Result.Records.Single().NativeKey);
        Assert.IsNotNull(first.Result.ContinuationToken);
        var second = await reader.ReadNativeRecordsAsync(source, first.Result.ContinuationToken, 1, connection);
        Assert.IsFalse(second.IsError, second.Message);
        Assert.AreEqual(secondKey, second.Result.Records.Single().NativeKey);
        Assert.IsNull(second.Result.ContinuationToken);

        var query = await reader.QueryNativeRecordsAsync(source, "cadence.amount", 0.03266000d,
            ["blockHeight", "cadence.amount", "cadence.to"], 1, connection);
        Assert.IsFalse(query.IsError, query.Message);
        var record = query.Result.Single();
        Assert.AreEqual(secondKey, record.NativeKey);
        Assert.AreEqual(173338490L, record.Fields["blockHeight"]);
        Assert.AreEqual(0.03266000m, record.Fields["cadence.amount"]);
        Assert.AreEqual("0xf919ee77447b7497", record.Fields["cadence.to"]);

        var wrongRange = new NativeConnection(connection) { ["fromBlock"] = "173338489" };
        Assert.IsTrue((await reader.ReadNativeRecordsAsync(source, first.Result.ContinuationToken, 1, wrongRange)).IsError);
        var wrongNetwork = new NativeConnection(connection) { ["chainId"] = "flow-testnet" };
        Assert.AreEqual("NATIVE_IMPORT_CONNECTION_REFUSED", (await reader.ListNativeDataSourcesAsync(wrongNetwork)).ErrorCode);
    }
}
