using System.Globalization;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using NextGenSoftware.OASIS.API.Core.Enums;
using NextGenSoftware.OASIS.API.Core.Objects.NativeData;
using NextGenSoftware.OASIS.API.Providers.Web3CoreOASIS;

namespace NextGenSoftware.OASIS.API.Providers.EthereumOASIS.IntegrationTests;

[TestClass]
public class FantomOperaNativeLogTests
{
    [DataTestMethod]
    [DataRow("FantomOASIS", "https://rpcapi.fantom.network/", "0x21be370d5312f44cb42ce377bc9b8a0cef1a4c83", 250L, 124328588L,
        "0x0005743f00001ab796cc382b0647805372c1fb1800b0c125ae4820e359025058", "0xf6274d6d056a261e064a27fa2cd470a2b75355dff0e6f23f3727a858bc6ecb7d:0",
        "0xf6274d6d056a261e064a27fa2cd470a2b75355dff0e6f23f3727a858bc6ecb7d:1", 1L, 4)]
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
