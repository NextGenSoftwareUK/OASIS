using System.Globalization;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using NextGenSoftware.OASIS.API.Core.Enums;
using NextGenSoftware.OASIS.API.Core.Objects.NativeData;
using NextGenSoftware.OASIS.API.Providers.Web3CoreOASIS;

namespace NextGenSoftware.OASIS.API.Providers.EthereumOASIS.IntegrationTests;

[TestClass]
public class ImmutableCheckpointNativeLogTests
{
    [DataTestMethod]
    [DataRow("ImmutableZkEVMOASIS", "https://rpc.immutable.com/", "0x52a6c53869ce09a731cd772f245b97a4401d3348", 13371L, 47085611L,
        "0x5a2909cdf23ba5fc3b2202bdad7edc2593544a2cf9a49a9d45a76a3590c6db07", "0xf7b14480b5c930e60fddaa30e57cfa56ad05059f97dabcd253a6d8fdf5adb7c7:4",
        "0xf7b14480b5c930e60fddaa30e57cfa56ad05059f97dabcd253a6d8fdf5adb7c7:5", 5L, 4)]
    public async Task ImportsAndVirtuallyProjectsBlockPinnedMainnetLogs(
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
            ["toBlock"] = block,
            ["blockHash"] = blockHash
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

        var wrongHash = new NativeConnection(connection) { ["blockHash"] = "0x" + new string('0', 64) };
        Assert.AreEqual("NATIVE_IMPORT_CONNECTION_REFUSED", (await reader.ListNativeDataSourcesAsync(wrongHash)).ErrorCode);
        var wrong = new NativeConnection(connection) { ["chainId"] = "1" };
        Assert.AreEqual("NATIVE_IMPORT_CONNECTION_REFUSED", (await reader.ListNativeDataSourcesAsync(wrong)).ErrorCode);
    }
}
