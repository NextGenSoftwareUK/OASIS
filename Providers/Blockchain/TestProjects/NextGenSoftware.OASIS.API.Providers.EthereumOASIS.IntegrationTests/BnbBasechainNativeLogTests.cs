using System.Globalization;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using NextGenSoftware.OASIS.API.Core.Enums;
using NextGenSoftware.OASIS.API.Core.Objects.NativeData;
using NextGenSoftware.OASIS.API.Providers.Web3CoreOASIS;

namespace NextGenSoftware.OASIS.API.Providers.EthereumOASIS.IntegrationTests;

[TestClass]
public class BnbBasechainNativeLogTests
{
    [DataTestMethod]
    [DataRow("BNBChainOASIS", "https://rpc-bnb.blockmachine.io/", "0xbb4cdb9cbd36b01bd1cbaebf2de08d9173bc095c", 56L, 137526593L,
        "0x35bc5da7be6d6089e243d87eea576ecc8b6ac9690866c1d1af378fa731cd5429", "0x9d8d1497f88c88d8d8dc209258798a3576478c37b20537f02f8092cb7497d742:36",
        "0x9d8d1497f88c88d8d8dc209258798a3576478c37b20537f02f8092cb7497d742:39", 39L, 18)]
    [DataRow("BasechainOASIS", "https://base-rpc.publicnode.com/", "0x4200000000000000000000000000000000000006", 8453L, 66309960L,
        "0xaf5772f53ea8fe5ba1d5041d1779e9b66ed0629b52ef9d15c3e8ad8449248daa", "0x646eb3c902181fa04149860c4a31d04e78cd95a2016dd0fbf429945264fd1cd0:5",
        "0x6848a76e20f30aff410caac88e46370302875c6961069997e8329029abfe2577:9", 9L, 3)]
    public async Task ImportsAndVirtuallyProjectsFinalizedMainnetLogs(
        string provider, string rpc, string contract, long chain, long height, string blockHash,
        string firstKey, string secondKey, long secondIndex, int totalLogs)
    {
        Assert.AreEqual("true", Environment.GetEnvironmentVariable("GITHUB_ACTIONS"));
        var block = height.ToString(CultureInfo.InvariantCulture);
        var connection = new NativeConnection
        {
            ["rpcUrl"] = rpc,
            ["chainId"] = chain.ToString(CultureInfo.InvariantCulture),
            ["contract"] = contract,
            ["fromBlock"] = block,
            ["toBlock"] = block
        };
        var reader = new EvmNativeLogReader(Enum.Parse<ProviderType>(provider));
        var sources = await reader.ListNativeDataSourcesAsync(connection);
        Assert.IsFalse(sources.IsError, sources.Message);
        Assert.AreEqual(contract, sources.Result.Single().Name);

        var first = await reader.ReadNativeRecordsAsync(contract, null, 1, connection);
        Assert.IsFalse(first.IsError, first.Message);
        Assert.AreEqual(firstKey, first.Result.Records.Single().NativeKey);
        Assert.IsNotNull(first.Result.ContinuationToken);
        var second = await reader.ReadNativeRecordsAsync(contract, first.Result.ContinuationToken, 100, connection);
        Assert.IsFalse(second.IsError, second.Message);
        Assert.AreEqual(totalLogs - 1, second.Result.Records.Count);
        Assert.AreEqual(secondKey, second.Result.Records.First().NativeKey);
        Assert.IsNull(second.Result.ContinuationToken);

        var projection = await reader.QueryNativeRecordsAsync(contract, "logIndex", secondIndex,
            ["blockHash", "blockNumber"], 1, connection);
        Assert.IsFalse(projection.IsError, projection.Message);
        var selected = projection.Result.Single();
        Assert.AreEqual(secondKey, selected.NativeKey);
        Assert.AreEqual(blockHash, selected.Fields["blockHash"]);
        Assert.AreEqual(height, selected.Fields["blockNumber"]);

        var wrong = new NativeConnection(connection) { ["chainId"] = "1" };
        Assert.AreEqual("NATIVE_IMPORT_CONNECTION_REFUSED", (await reader.ListNativeDataSourcesAsync(wrong)).ErrorCode);
    }
}
