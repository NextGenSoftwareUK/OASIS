using Microsoft.VisualStudio.TestTools.UnitTesting;
using NextGenSoftware.OASIS.API.Core.Enums;
using NextGenSoftware.OASIS.API.Core.Objects.NativeData;

namespace NextGenSoftware.OASIS.API.Providers.CosmosBlockChainOASIS.IntegrationTests;

[TestClass]
public class CometBftNativeTransactionTests
{
    private const string Source = "committed-transactions";

    [DataTestMethod]
    [DataRow("CosmosBlockChainOASIS", "https://cosmos-rpc.publicnode.com/", "cosmoshub-4",
        "360f39e017791564263e9cf950e69547b239a7215cb8defec6cf9ed2f515fece", "67827284cab414930756f69731b13e28bf9bb338829b384b6e605bad238525b3", 34184315L, 105241L)]
    [DataRow("CelestiaOASIS", "https://celestia-rpc.publicnode.com/", "celestia",
        "77bd1b7b785665b38d75de2f37bfc86b0f1ba0ec12843ef5a91d404902ba272b", "95e7f3e5aa960cf2fbe0ce46c21a33c48db8ea7be349bb6039d83c5bb4d3d676", 16516880L, 1572389L)]
    [DataRow("AkashOASIS", "https://akash-rpc.publicnode.com/", "akashnet-2",
        "17dfc23161c7e4cdbce6cf429dad4b2205cc17b647e49f7c60e492af5a9779fc", "6c819e61f5431bda44b6cf3851503f28e57164a84816481f91c6b36d2e1dc205", 29818564L, 304802L)]
    [DataRow("AxelarOASIS", "https://axelar-rpc.publicnode.com/", "axelar-dojo-1",
        "1d3580740e414c911495bf627c9863e7989591d505a2f80c37ea73b6632750c2", "57168b87ee67e98a54cda5b395f228783e872ffb315dadc8933e3d6787cb8642", 38771194L, 200776L)]
    public async Task ImportsExactMainnetTransactionsAndProjectsExecutionFields(
        string provider, string endpoint, string chain, string firstHash, string secondHash, long height, long gasUsed)
    {
        Assert.AreEqual("true", Environment.GetEnvironmentVariable("GITHUB_ACTIONS"));
        var connection = new NativeConnection
        {
            ["rpcUrl"] = endpoint, ["chainId"] = chain, ["transactionHashes"] = secondHash + "," + firstHash
        };
        var type = Enum.Parse<ProviderType>(provider);
        var reader = new CometBftNativeTransactionReader(type);
        Assert.AreEqual(type, reader.NativeDataProviderType);
        var sources = await reader.ListNativeDataSourcesAsync(connection);
        Assert.IsFalse(sources.IsError, sources.Message);
        Assert.AreEqual(Source, sources.Result.Single().Name);

        var first = await reader.ReadNativeRecordsAsync(Source, null, 1, connection);
        Assert.IsFalse(first.IsError, first.Message);
        Assert.AreEqual(firstHash, first.Result.Records.Single().NativeKey);
        Assert.IsNotNull(first.Result.ContinuationToken);
        var second = await reader.ReadNativeRecordsAsync(Source, first.Result.ContinuationToken, 1, connection);
        Assert.IsFalse(second.IsError, second.Message);
        Assert.AreEqual(secondHash, second.Result.Records.Single().NativeKey);
        Assert.IsNull(second.Result.ContinuationToken);

        var selection = await reader.QueryNativeRecordsAsync(Source, "gasUsed", gasUsed, ["height", "resultCode"], 1, connection);
        Assert.IsFalse(selection.IsError, selection.Message);
        var record = selection.Result.Single();
        Assert.AreEqual(secondHash, record.NativeKey);
        Assert.AreEqual(height, record.Fields["height"]);
        Assert.AreEqual(0L, record.Fields["resultCode"]);
        Assert.IsFalse(record.Fields.ContainsKey("transactionBase64"));

        var changed = new NativeConnection(connection) { ["transactionHashes"] = secondHash };
        Assert.IsTrue((await reader.ReadNativeRecordsAsync(Source, first.Result.ContinuationToken, 1, changed)).IsError);
        var wrong = new NativeConnection(connection) { ["chainId"] = "wrong-chain" };
        Assert.AreEqual("NATIVE_IMPORT_CONNECTION_REFUSED", (await reader.ListNativeDataSourcesAsync(wrong)).ErrorCode);
    }
}
