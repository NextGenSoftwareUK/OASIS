using System.Globalization;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using NextGenSoftware.OASIS.API.Core.Enums;
using NextGenSoftware.OASIS.API.Core.Objects.NativeData;
using NextGenSoftware.OASIS.API.Providers.Web3CoreOASIS;

namespace NextGenSoftware.OASIS.API.Providers.EthereumOASIS.IntegrationTests;

[TestClass]
public class SafeFactoryNativeLogTests
{
    [DataTestMethod]
    [DataRow("0x4e1dcf7ad4e460cfd30791ccc4f9c8a4f820ec67", 26618303L, 26618363L,
        "0x88cd40383835aeb93c2d256ad644024b182b790894f376dfcc5bf7f9c8c448d3:593", "0x3b67baf238b22f1a645066954cff396af5de548750d3f883a52bf774e1b623ae:597",
        "0x0089f63c9a32253eba3c750cc5b3fa100dbece44", "0x29fcb43b46531bca003ddc8fcb67ffe91900c762", "0x9c6455fa8eee16a7695c5ef444bf025b37cab211c5f67024b951dc4d1e1689d5")]
    [DataRow("0xa6b71e26c5e0845f74c812102ca7114b6a896ab2", 26618804L, 26618901L,
        "0xddb3c0f1160b9cf21a3cc2f781079d994dd1f0c6c15d1fe5f0df37fd7cc237df:454", "0xc351e1d892eb15f9e6026bb88fb6872d753a899a39f88d4c6308d4a88701d517:31",
        "0xae4ac0ae6cbcc3117307794ea7bc93e1abfa19af", "0xd9db270c1b5e3bd161e8c8503c55ceabee709552", "0xba0867b981b921b84e280ad11e9b9bf6a217c518412552210a27f97cbf0ffa5f")]
    public async Task ImportsAndVirtuallyProjectsFinalizedSafeDeployments(string factory, long from, long to,
        string firstKey, string secondKey, string proxy, string singleton, string blockHash)
    {
        Assert.AreEqual("true", Environment.GetEnvironmentVariable("GITHUB_ACTIONS"));
        var connection = new NativeConnection
        {
            ["rpcUrl"] = "https://1.rpc.thirdweb.com/",
            ["chainId"] = "1",
            ["contract"] = factory,
            ["fromBlock"] = from.ToString(CultureInfo.InvariantCulture),
            ["toBlock"] = to.ToString(CultureInfo.InvariantCulture)
        };
        var reader = new EvmNativeLogReader(ProviderType.SafeOASIS);
        var sources = await reader.ListNativeDataSourcesAsync(connection);
        Assert.IsFalse(sources.IsError, sources.Message);
        Assert.AreEqual(factory, sources.Result.Single().Name);
        var first = await reader.ReadNativeRecordsAsync(factory, null, 1, connection);
        Assert.IsFalse(first.IsError, first.Message);
        Assert.AreEqual(firstKey, first.Result.Records.Single().NativeKey);
        Assert.IsNotNull(first.Result.ContinuationToken);
        var second = await reader.ReadNativeRecordsAsync(factory, first.Result.ContinuationToken, 1, connection);
        Assert.IsFalse(second.IsError, second.Message);
        Assert.AreEqual(secondKey, second.Result.Records.Single().NativeKey);

        var mapped = await reader.QueryNativeRecordsAsync(factory, "safeProxy", proxy, ["singleton", "blockNumber", "blockHash"], 1, connection);
        Assert.IsFalse(mapped.IsError, mapped.Message);
        var result = mapped.Result.Single();
        Assert.AreEqual(secondKey, result.NativeKey);
        Assert.AreEqual(singleton, result.Fields["singleton"]);
        Assert.AreEqual(to, result.Fields["blockNumber"]);
        Assert.AreEqual(blockHash, result.Fields["blockHash"]);
        Assert.IsFalse(result.Fields.ContainsKey("data"));
    }
}
