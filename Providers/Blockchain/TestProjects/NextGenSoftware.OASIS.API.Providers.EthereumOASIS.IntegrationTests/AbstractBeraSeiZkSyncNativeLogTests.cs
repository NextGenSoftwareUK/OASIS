using System.Globalization;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using NextGenSoftware.OASIS.API.Core.Enums;
using NextGenSoftware.OASIS.API.Core.Objects.NativeData;
using NextGenSoftware.OASIS.API.Providers.Web3CoreOASIS;

namespace NextGenSoftware.OASIS.API.Providers.EthereumOASIS.IntegrationTests;

[TestClass]
public class AbstractBeraSeiZkSyncNativeLogTests
{
    [DataTestMethod]
    [DataRow("AbstractOASIS", "https://api.mainnet.abs.xyz/", "0x99bb83ae9bb0c0a6be865cacf67760947f91cb70", 2741L, 90096640L,
        "0x747e44607fe8d34810a4265475b3de30e0c7df04da42e6faabc0f999f08efaea", "0xc9e0e5803a585b6eee6ce6a85951a3aa3970a3618d0d291ce72306803c92a383:1",
        "0x81ff5ec66cb286c35c1a44781a921b626d24f84294396a281ca19afb821fa69b:4", 4L, 2)]
    [DataRow("BerachainOASIS", "https://rpc.berachain.com/", "0x6969696969696969696969696969696969696969", 80094L, 29720386L,
        "0x60575ed4f0604c0de5415d76fdb32e11c606510d7e1c0f18a94c7115431a97a6", "0x9f3a9f2d603db358424dc1f2ab1284bafc0d7ed7337e3edb3adc86e143dfdb75:1",
        "0x9f3a9f2d603db358424dc1f2ab1284bafc0d7ed7337e3edb3adc86e143dfdb75:2", 2L, 11)]
    [DataRow("SeiOASIS", "https://1329.rpc.thirdweb.com/", "0xe15fc38f6d8c56af07bbcbe3baf5708a2bf42392", 1329L, 247040006L,
        "0xdedb9f1e799ca5c71802176706edf27688c95e91bdd29655a0fa6b62b68f9d33", "0x9a53d3b3949ade564bb48816d1a5372f34a57b1059a8bc3875d13dd04821bdd6:8",
        "0x9a53d3b3949ade564bb48816d1a5372f34a57b1059a8bc3875d13dd04821bdd6:12", 12L, 2)]
    [DataRow("ZkSyncOASIS", "https://mainnet.era.zksync.io/", "0x5aea5775959fbc2557cc8789bc1bf90a239d9a91", 324L, 73212353L,
        "0x59ec368e12eadaf4610cc5ed2d296c5038d48908a2089dba92c7591a4a852a25", "0x5f640bfff273f6afbdbdb5980e2b1ff9aebe557d678e3a35a2935e0db27e4260:3",
        "0x5f640bfff273f6afbdbdb5980e2b1ff9aebe557d678e3a35a2935e0db27e4260:5", 5L, 2)]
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
