using System.Globalization;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using NextGenSoftware.OASIS.API.Core.Enums;
using NextGenSoftware.OASIS.API.Core.Objects.NativeData;
using NextGenSoftware.OASIS.API.Providers.Web3CoreOASIS;

namespace NextGenSoftware.OASIS.API.Providers.EthereumOASIS.IntegrationTests;

[TestClass]
public class LineaPolygonNativeLogTests
{
    [DataTestMethod]
    [DataRow("LineaOASIS", "https://rpc.linea.build/", "0xe5d7c2a44ffddf6b295a15c148167daaaf5cf34f", 59144L, 32799204L,
        "0xde69e679e274aada7a7063117393549968f294e1905dfa3a692075057fa65331", "0xf9cbf646ebd5acc9bff0d09f953baacebac64bcff331bacb7b737a312c4f92dd:3",
        "0xf9cbf646ebd5acc9bff0d09f953baacebac64bcff331bacb7b737a312c4f92dd:4", 4L)]
    [DataRow("PolygonOASIS", "https://polygon.drpc.org/", "0x0d500b1d8e8ef31e21c99d1db9a6444d3adf1270", 137L, 98498406L,
        "0xa01fdc15eb9e16eeeb1f2d467a2f2761d1e856cb48bd7e1e65cc866f77015212", "0x411264bb1bb015eb7c145eff24937c40bc669601eff69d75b5ddd9c24f24e0e9:408",
        "0x411264bb1bb015eb7c145eff24937c40bc669601eff69d75b5ddd9c24f24e0e9:412", 412L)]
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
