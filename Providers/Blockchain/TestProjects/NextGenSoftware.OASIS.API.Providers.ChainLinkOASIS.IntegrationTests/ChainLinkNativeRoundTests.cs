using Xunit;
using NextGenSoftware.OASIS.API.Core.Objects.NativeData;

namespace NextGenSoftware.OASIS.API.Providers.ChainLinkOASIS.IntegrationTests;

public class ChainLinkNativeRoundTests
{
    [Fact]
    public async Task ImportsExactFinalizedEthereumFeedRoundsAndProjectsLosslessAnswers()
    {
        Assert.Equal("true", Environment.GetEnvironmentVariable("GITHUB_ACTIONS"));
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
        Assert.False(sources.IsError, sources.Message);
        Assert.Equal(source, sources.Result.Single().Name);
        var first = await reader.ReadNativeRecordsAsync(source, null, 1, connection);
        Assert.False(first.IsError, first.Message);
        Assert.Equal(feed + ":" + firstId, first.Result.Records.Single().NativeKey);
        Assert.NotNull(first.Result.ContinuationToken);
        var next = await reader.ReadNativeRecordsAsync(source, first.Result.ContinuationToken, 1, connection);
        Assert.False(next.IsError, next.Message);
        Assert.Equal(feed + ":" + secondId, next.Result.Records.Single().NativeKey);
        Assert.Null(next.Result.ContinuationToken);

        var mapped = await reader.QueryNativeRecordsAsync(source, "roundId", secondId,
            ["answerAtomic", "decimals", "updatedAtUnixSeconds", "answeredInRound"], 1, connection);
        Assert.False(mapped.IsError, mapped.Message);
        var row = mapped.Result.Single();
        Assert.Equal(feed + ":" + secondId, row.NativeKey);
        Assert.Equal("139089000000", row.Fields["answerAtomic"]);
        Assert.Equal(8L, row.Fields["decimals"]);
        Assert.Equal(1796466647L, row.Fields["updatedAtUnixSeconds"]);
        Assert.Equal(secondId, row.Fields["answeredInRound"]);
        Assert.False(row.Fields.ContainsKey("observationBlockHash"));

        var otherSelection = new NativeConnection(connection) { ["roundIds"] = secondId };
        var invalidCursor = await reader.ReadNativeRecordsAsync(source, first.Result.ContinuationToken, 1, otherSelection);
        Assert.True(invalidCursor.IsError);
    }
}
