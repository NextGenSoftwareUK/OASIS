using Microsoft.VisualStudio.TestTools.UnitTesting;
using NextGenSoftware.OASIS.API.Core.Objects.NativeData;

namespace NextGenSoftware.OASIS.API.Providers.ChainLinkOASIS.IntegrationTests;

[TestClass]
public class ChainLinkNativeRoundTests
{
    [TestMethod]
    public async Task ImportsExactFinalizedEthereumFeedRoundsAndProjectsLosslessAnswers()
    {
        Assert.AreEqual("true", Environment.GetEnvironmentVariable("GITHUB_ACTIONS"));
        const string source = "aggregator-rounds";
        const string firstId = "129127208515966898291";
        const string secondId = "129127208515966898292";
        const string feed = "0x5f4ec3df9cbd43714fe2740f5e3616155c5b8419";
        var connection = new NativeConnection
        {
            ["rpcUrl"] = "https://ethereum-rpc.publicnode.com/", ["feed"] = feed, ["roundIds"] = secondId + "," + firstId
        };
        var reader = new ChainLinkNativeRoundReader();
        var sources = await reader.ListNativeDataSourcesAsync(connection);
        Assert.IsFalse(sources.IsError, sources.Message);
        Assert.AreEqual(source, sources.Result.Single().Name);
        var first = await reader.ReadNativeRecordsAsync(source, null, 1, connection);
        Assert.IsFalse(first.IsError, first.Message);
        Assert.AreEqual(feed + ":" + firstId, first.Result.Records.Single().NativeKey);
        Assert.IsNotNull(first.Result.ContinuationToken);
        var next = await reader.ReadNativeRecordsAsync(source, first.Result.ContinuationToken, 1, connection);
        Assert.IsFalse(next.IsError, next.Message);
        Assert.AreEqual(feed + ":" + secondId, next.Result.Records.Single().NativeKey);
        Assert.IsNull(next.Result.ContinuationToken);

        var mapped = await reader.QueryNativeRecordsAsync(source, "roundId", secondId,
            ["answerAtomic", "decimals", "updatedAtUnixSeconds", "answeredInRound"], 1, connection);
        Assert.IsFalse(mapped.IsError, mapped.Message);
        var row = mapped.Result.Single();
        Assert.AreEqual(feed + ":" + secondId, row.NativeKey);
        Assert.AreEqual("139089000000", row.Fields["answerAtomic"]);
        Assert.AreEqual(8L, row.Fields["decimals"]);
        Assert.AreEqual(1796466647L, row.Fields["updatedAtUnixSeconds"]);
        Assert.AreEqual(secondId, row.Fields["answeredInRound"]);
        Assert.IsFalse(row.Fields.ContainsKey("observationBlockHash"));

        var otherSelection = new NativeConnection(connection) { ["roundIds"] = secondId };
        var invalidCursor = await reader.ReadNativeRecordsAsync(source, first.Result.ContinuationToken, 1, otherSelection);
        Assert.IsTrue(invalidCursor.IsError);
    }
}
