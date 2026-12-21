using System.Globalization;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using NextGenSoftware.OASIS.API.Core.Enums;
using NextGenSoftware.OASIS.API.Core.Objects.NativeData;
using NextGenSoftware.OASIS.API.Providers.Web3CoreOASIS;

namespace NextGenSoftware.OASIS.API.Providers.EthereumOASIS.IntegrationTests;

[TestClass]
public class ScrollNativeLogTests
{
    [TestMethod]
    public async Task ImportsAndVirtuallyProjectsFinalizedScrollWethLogs()
    {
        Assert.AreEqual("true", Environment.GetEnvironmentVariable("GITHUB_ACTIONS"));
        const string contract = "0x5300000000000000000000000000000000000004";
        const string transaction = "0x59f2b173dc1edf57bff38bebb01e7e0bf13f4081e11669de85d51822672f3f6f";
        const string blockHash = "0x67da79cb4745de31810774671a53f39326243b9b9bb113efb993e2e9385a6f07";
        const long height = 36311605;
        var block = height.ToString(CultureInfo.InvariantCulture);
        var connection = new NativeConnection
        {
            ["rpcUrl"] = "https://rpc.scroll.io/",
            ["chainId"] = "534352",
            ["contract"] = contract,
            ["fromBlock"] = block,
            ["toBlock"] = block
        };
        var reader = new EvmNativeLogReader(ProviderType.ScrollOASIS);
        var sources = await reader.ListNativeDataSourcesAsync(connection);
        Assert.IsFalse(sources.IsError, sources.Message);
        Assert.AreEqual(contract, sources.Result.Single().Name);

        var first = await reader.ReadNativeRecordsAsync(contract, null, 1, connection);
        Assert.IsFalse(first.IsError, first.Message);
        Assert.AreEqual(transaction + ":0", first.Result.Records.Single().NativeKey);
        Assert.IsNotNull(first.Result.ContinuationToken);
        var rest = await reader.ReadNativeRecordsAsync(contract, first.Result.ContinuationToken, 2, connection);
        Assert.IsFalse(rest.IsError, rest.Message);
        CollectionAssert.AreEqual(new[] { transaction + ":1", transaction + ":2" },
            rest.Result.Records.Select(record => record.NativeKey).ToArray());
        Assert.IsNull(rest.Result.ContinuationToken);
        Assert.IsTrue(rest.Result.Records.All(record => (string)record.Fields["blockHash"] == blockHash));

        var projected = await reader.QueryNativeRecordsAsync(contract, "logIndex", 2L, ["blockHash", "blockNumber"], 1, connection);
        Assert.IsFalse(projected.IsError, projected.Message);
        var selected = projected.Result.Single();
        Assert.AreEqual(transaction + ":2", selected.NativeKey);
        Assert.AreEqual(blockHash, selected.Fields["blockHash"]);
        Assert.AreEqual(height, selected.Fields["blockNumber"]);

        var retired = new NativeConnection(connection) { ["chainId"] = "534351" };
        Assert.AreEqual("NATIVE_IMPORT_CONNECTION_REFUSED", (await reader.ListNativeDataSourcesAsync(retired)).ErrorCode);
    }
}
