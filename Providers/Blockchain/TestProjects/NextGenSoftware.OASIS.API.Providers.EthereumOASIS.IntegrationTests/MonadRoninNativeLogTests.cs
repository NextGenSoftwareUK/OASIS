using System.Globalization;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using NextGenSoftware.OASIS.API.Core.Enums;
using NextGenSoftware.OASIS.API.Core.Objects.NativeData;
using NextGenSoftware.OASIS.API.Providers.Web3CoreOASIS;

namespace NextGenSoftware.OASIS.API.Providers.EthereumOASIS.IntegrationTests;

[TestClass]
public class MonadRoninNativeLogTests
{
    [DataTestMethod]
    [DataRow("MonadOASIS", "https://rpc-mainnet.monadinfra.com/", "0x3bd359c1119da7da1d913d1c4d2b7c461115433a", 143L, 128086151L,
        "0x0cdf9431068f81648f34344cbb8c03aa7bfc47e7c8565b6fc82b3fa4f54948b8", "0xf7802cd07862e03d861bd9068897cc87916635ab4e7c1ebaa15a2e7c3952c776:101",
        "0xf7802cd07862e03d861bd9068897cc87916635ab4e7c1ebaa15a2e7c3952c776:102", 102L)]
    [DataRow("RoninOASIS", "https://api.roninchain.com/rpc", "0xe514d9deb7966c8be0ca922de8a064264ea6bcd4", 2020L, 64491957L,
        "0xb202f5be7cf3efb557bc64b3553c68edac9d583f8ef7a2b95eb0209f5292a108", "0xf702482a7137350d62b0e63d1c18f019d7499ce3f79afc3572daa98cea711f24:7",
        "0xf702482a7137350d62b0e63d1c18f019d7499ce3f79afc3572daa98cea711f24:12", 12L)]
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
