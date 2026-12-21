using Microsoft.VisualStudio.TestTools.UnitTesting;
using NextGenSoftware.OASIS.API.Core.Enums;
using NextGenSoftware.OASIS.API.Core.Objects.NativeData;
using NextGenSoftware.OASIS.API.Providers.Web3CoreOASIS;

namespace NextGenSoftware.OASIS.API.Providers.EthereumOASIS.IntegrationTests;

[TestClass]
public class CargoGemsNativeLogTests
{
    [TestMethod]
    public async Task ImportsAndVirtuallyProjectsExactFinalizedTransfers()
    {
        Assert.AreEqual("true", Environment.GetEnvironmentVariable("GITHUB_ACTIONS"));
        const string contract = "0x30b1efb052205e6ca3c4888c3c50c5b339cc0602";
        const string firstKey = "0x01174cae716fdfa2a255dbb11902c9a1655e9555f97c7bf45332c07764035f1e:545";
        const string secondKey = "0x2afd40e0e93009352c806926f6d3e2b3c29b7dfdb2c8be67ef94d8b46799b835:558";
        const string sender = "0xed0bd2cea114716a31555626173294715dab3b41";
        var connection = new NativeConnection
        {
            ["rpcUrl"] = "https://docs-demo.quiknode.pro/",
            ["chainId"] = "1",
            ["contract"] = contract,
            ["fromBlock"] = "24031164",
            ["toBlock"] = "24031164"
        };
        var reader = new EvmNativeLogReader(ProviderType.CargoOASIS);
        var sources = await reader.ListNativeDataSourcesAsync(connection);
        Assert.IsFalse(sources.IsError, sources.Message);
        Assert.AreEqual(contract, sources.Result.Single().Name);

        var first = await reader.ReadNativeRecordsAsync(contract, null, 1, connection);
        Assert.IsFalse(first.IsError, first.Message);
        Assert.AreEqual(firstKey, first.Result.Records.Single().NativeKey);
        Assert.AreEqual("7506000000000000000000", first.Result.Records.Single().Fields["rawAmount"]);
        Assert.IsNotNull(first.Result.ContinuationToken);
        var second = await reader.ReadNativeRecordsAsync(contract, first.Result.ContinuationToken, 1, connection);
        Assert.IsFalse(second.IsError, second.Message);
        Assert.AreEqual(secondKey, second.Result.Records.Single().NativeKey);
        Assert.IsNull(second.Result.ContinuationToken);

        var mapped = await reader.QueryNativeRecordsAsync(contract, "sender", sender,
            ["recipient", "rawAmount", "blockHash"], 1, connection);
        Assert.IsFalse(mapped.IsError, mapped.Message);
        var result = mapped.Result.Single();
        Assert.AreEqual(secondKey, result.NativeKey);
        Assert.AreEqual("0xbdbf54d646ed43f9c612e31e63400e8801d7e0a0", result.Fields["recipient"]);
        Assert.AreEqual("6801811748734467586094", result.Fields["rawAmount"]);
        Assert.AreEqual("0xe52523d65054dcb0285fee8409e42de0dd8a237dce8689d2778ef3d84c309156", result.Fields["blockHash"]);
        Assert.AreEqual(3, result.Fields.Count);

        connection["contract"] = "0x0000000000000000000000000000000000000000";
        var rejected = await reader.ListNativeDataSourcesAsync(connection);
        Assert.AreEqual("NATIVE_IMPORT_CONNECTION_REFUSED", rejected.ErrorCode);
    }
}
