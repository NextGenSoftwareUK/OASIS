using System.Globalization;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using NextGenSoftware.OASIS.API.Core.Enums;
using NextGenSoftware.OASIS.API.Core.Objects.NativeData;
using NextGenSoftware.OASIS.API.Providers.Web3CoreOASIS;

namespace NextGenSoftware.OASIS.API.Providers.EthereumOASIS.IntegrationTests;

[TestClass]
public class StoryRootstockNativeLogTests
{
    [DataTestMethod]
    [DataRow("StoryProtocolOASIS", "https://mainnet.storyrpc.io/", "0x91d91a40e6309b59e470ba0945fd2f920f96bd24", 1514L, 25362223L,
        "0x071d2c77c3bf8717281aa34343323e361a16f97d86ff4ded45a3ca48ac948fd2", "0x7f31a8fcafbe9473be30d1761764dac1d97330a51a1bc150c33b1fa3d9577ec8:0", "0x7f31a8fcafbe9473be30d1761764dac1d97330a51a1bc150c33b1fa3d9577ec8:1", 1L, 200, false)]
    [DataRow("RootstockOASIS", "https://public-node.rsk.co/", "0x0000000000000000000000000000000001000008", 30L, 9469804L,
        "0xf6f6166c01b106395f11e3c5f7d350fef2db7eefd956e76aeb710eda5a990e86", "0xf9f3dc5709a86da12b0c1f48feb0f01e424b026cb0f6f61516224d3934706b31:0", "0xf9f3dc5709a86da12b0c1f48feb0f01e424b026cb0f6f61516224d3934706b31:1", 1L, 2, true)]
    [DataRow("EigenLayerOASIS", "https://ethereum-rpc.publicnode.com/", "0x39053d51b77dc0d36036fc1fcc8cb819df8ef37a", 1L, 26563057L,
        "0x68854d7a8349558a0fc1c47f91d40e7f5232c86033c8ac5b06c99c03d6d08f18", "0x2d4492b984f411cff4de2f4376756c16b8bfa3cbdea27bb78a41cc5c75d68e8b:314", "0x2d4492b984f411cff4de2f4376756c16b8bfa3cbdea27bb78a41cc5c75d68e8b:315", 315L, 4, false)]
    public async Task ImportsAndVirtuallyProjectsCanonicalMainnetLogs(
        string provider, string rpc, string contract, long chain, long height, string blockHash,
        string firstKey, string secondKey, long secondIndex, int totalLogs, bool pinned)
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
        if (pinned)
            connection["blockHash"] = blockHash;
        var reader = new EvmNativeLogReader(Enum.Parse<ProviderType>(provider));
        var sources = await reader.ListNativeDataSourcesAsync(connection);
        Assert.IsFalse(sources.IsError, sources.Message);
        Assert.AreEqual(contract, sources.Result.Single().Name);

        var first = await reader.ReadNativeRecordsAsync(contract, null, 1, connection);
        Assert.IsFalse(first.IsError, first.Message);
        Assert.AreEqual(firstKey, first.Result.Records.Single().NativeKey);
        Assert.IsNotNull(first.Result.ContinuationToken);
        var second = await reader.ReadNativeRecordsAsync(contract, first.Result.ContinuationToken, 500, connection);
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

        if (pinned)
        {
            var wrongHash = new NativeConnection(connection) { ["blockHash"] = "0x" + new string('0', 64) };
            Assert.AreEqual("NATIVE_IMPORT_CONNECTION_REFUSED", (await reader.ListNativeDataSourcesAsync(wrongHash)).ErrorCode);
        }
        var wrong = new NativeConnection(connection) { ["chainId"] = chain == 1 ? "2" : "1" };
        Assert.AreEqual("NATIVE_IMPORT_CONNECTION_REFUSED", (await reader.ListNativeDataSourcesAsync(wrong)).ErrorCode);
    }
}
