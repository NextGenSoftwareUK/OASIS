using Microsoft.VisualStudio.TestTools.UnitTesting;
using NextGenSoftware.OASIS.API.Core.Enums;
using NextGenSoftware.OASIS.API.Core.Objects.NativeData;

namespace NextGenSoftware.OASIS.API.Providers.Web3CoreOASIS.UnitTests;

[TestClass]
public sealed class InfuraNativeBlockImportTests
{
    [TestMethod]
    public async Task ImportsAndProjectsExactFinalizedEthereumBlocks()
    {
        const string source = "infura-ethereum-finalized-blocks";
        const string firstHash = "0x0e42ed6929ae5178e03ad73fec225dd0dceace864efda637a64b7d6074ab04bc";
        const string nextHash = "0xe52523d65054dcb0285fee8409e42de0dd8a237dce8689d2778ef3d84c309156";
        var project = Environment.GetEnvironmentVariable("OASIS_INFURA_PROJECT_ID");
        var secret = Environment.GetEnvironmentVariable("OASIS_INFURA_PROJECT_SECRET");
        Assert.IsFalse(string.IsNullOrWhiteSpace(project), "The workflow must supply an Infura project ID.");
        var reader = new InfuraNativeBlockReader();
        var connection = new NativeConnection
        {
            ["projectId"] = project!,
            ["heights"] = "24031164,19694600"
        };
        if (!string.IsNullOrWhiteSpace(secret))
            connection["projectSecret"] = secret;
        Assert.AreEqual(ProviderType.InfuraOASIS, reader.NativeDataProviderType);
        Assert.AreEqual("https://mainnet.infura.io/", reader.DescribeNativeConnection(connection));

        var sources = await reader.ListNativeDataSourcesAsync(connection);
        Assert.IsFalse(sources.IsError, sources.Message);
        Assert.AreEqual(source, sources.Result.Single().Name);
        var first = await reader.ReadNativeRecordsAsync(source, null, 1, connection);
        Assert.IsFalse(first.IsError, first.Message);
        Assert.AreEqual("19694600", first.Result.Records.Single().NativeKey);
        Assert.AreEqual(firstHash, first.Result.Records.Single().Fields["EthereumBlockHash"]);
        Assert.IsNotNull(first.Result.ContinuationToken);

        var second = await reader.ReadNativeRecordsAsync(source, first.Result.ContinuationToken, 1, connection);
        Assert.IsFalse(second.IsError, second.Message);
        Assert.AreEqual("24031164", second.Result.Records.Single().NativeKey);
        Assert.AreEqual(nextHash, second.Result.Records.Single().Fields["EthereumBlockHash"]);
        Assert.IsNull(second.Result.ContinuationToken);

        var selected = await reader.QueryNativeRecordsAsync(source, "EthereumBlockNumber", 24031164L,
            ["EthereumBlockHash", "EthereumTimestampUnix", "EthereumTransactionCount"], 1, connection);
        Assert.IsFalse(selected.IsError, selected.Message);
        var match = selected.Result.Single();
        Assert.AreEqual("24031164", match.NativeKey);
        Assert.AreEqual(nextHash, match.Fields["EthereumBlockHash"]);
        Assert.AreEqual(1765960391L, match.Fields["EthereumTimestampUnix"]);
        Assert.AreEqual(304L, match.Fields["EthereumTransactionCount"]);
        Assert.AreEqual(3, match.Fields.Count);

        connection["heights"] = "24031164";
        var foreignPage = await reader.ReadNativeRecordsAsync(source, first.Result.ContinuationToken, 1, connection);
        Assert.IsTrue(foreignPage.IsError, "A cursor must reject a different block selection.");
    }
}
