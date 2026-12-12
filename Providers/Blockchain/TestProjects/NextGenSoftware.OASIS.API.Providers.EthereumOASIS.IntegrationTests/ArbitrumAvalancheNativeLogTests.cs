using System.Globalization;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using NextGenSoftware.OASIS.API.Core.Enums;
using NextGenSoftware.OASIS.API.Core.Objects.NativeData;
using NextGenSoftware.OASIS.API.Providers.Web3CoreOASIS;

namespace NextGenSoftware.OASIS.API.Providers.EthereumOASIS.IntegrationTests;

[TestClass]
public class ArbitrumAvalancheNativeLogTests
{
    [DataTestMethod]
    [DataRow("ArbitrumOASIS", "https://arb1.arbitrum.io/rpc", "0x82af49447d8a07e3bd95bd0d56f35241523fbab1", 42161L, 530362807L,
        "0x01b6ae8ff2049ce0b3100e1d757130015bd7470dafdb1b3667657911846606a3", "0xdf9ce7b9035e40e99b0086a0b8fe46fb803d4f2f1f53e99b1aabf2907b23f076:10",
        "0xdf9ce7b9035e40e99b0086a0b8fe46fb803d4f2f1f53e99b1aabf2907b23f076:14", 14L)]
    [DataRow("AvalancheOASIS", "https://api.avax.network/ext/bc/C/rpc", "0xb31f66aa3c1e785363f0875a1b74e27b85fd66c7", 43114L, 102265240L,
        "0x1ae8eeedf89ea3358fc3db892b1595cf5f0cbdc6a89d258b828b04978cfa435a", "0x74cdf8105fd2c9840833b114ead1d390d92fdaa12eea9883d54be63a12291c3d:0",
        "0x74cdf8105fd2c9840833b114ead1d390d92fdaa12eea9883d54be63a12291c3d:4", 4L)]
    public async Task ImportsAndVirtuallyProjectsFinalizedMainnetLogs(
        string provider, string rpc, string contract, long chain, long height, string blockHash,
        string firstKey, string secondKey, long secondIndex)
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
        var second = await reader.ReadNativeRecordsAsync(contract, first.Result.ContinuationToken, 1, connection);
        Assert.IsFalse(second.IsError, second.Message);
        Assert.AreEqual(secondKey, second.Result.Records.Single().NativeKey);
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
