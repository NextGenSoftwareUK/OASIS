using System;
using System.Linq;
using System.Text.Json;
using System.Threading.Tasks;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using NextGenSoftware.OASIS.API.Core.Objects.NativeData;

namespace NextGenSoftware.OASIS.API.Providers.OrionProtocolOASIS.UnitTests;

[TestClass]
public sealed class OrionNativeTradeImportTests
{
    private static string Key()
    {
        var key = Environment.GetEnvironmentVariable("OASIS_BLOCKSCOUT_API_KEY");
        Assert.IsFalse(string.IsNullOrWhiteSpace(key), "NOT RUN: set OASIS_BLOCKSCOUT_API_KEY.");
        return key;
    }

    [TestMethod]
    public async Task RefusesToReadWithoutTheCallersBlockscoutKeyAndSaysHowToSupplyIt()
    {
        var connection = new NativeConnection
        {
            ["events"] = JsonSerializer.Serialize(new[] { new { 
                transactionHash = "0x" + new string('2', 64), blockHash = "0x" + new string('3', 64), blockNumber = 1L, logIndex = 0 } })
        };
        var result = await new OrionNativeTradeReader().ListNativeDataSourcesAsync(connection);
        Assert.IsTrue(result.IsError);
        Assert.AreEqual("NATIVE_IMPORT_READ_FAILED", result.ErrorCode);
        StringAssert.Contains(result.Message, "Supply apiKey");
        Assert.IsFalse(result.Message.Contains("://api.", StringComparison.Ordinal), result.Message);
    }

    [TestMethod, TestCategory("RequiresSetting")]
    public async Task ImportsExactOrionTradesAndProjectsNativeSettlementValues()
    {
        Assert.AreEqual("true", Environment.GetEnvironmentVariable("GITHUB_ACTIONS"));
        const string source = "orion-ethereum-trades";
        var firstEvent = new TradeIdentity("0xa51fad3a95a6b1e2054e76d7ffb7e00be95afde4d212966dab64653aa508599b",
            "0x0b12c8ef990702d986fbee23380d6df337110223c908a82fcb64e525578eb51f", 15500684, 65);
        var secondEvent = new TradeIdentity("0x5defa3704b8ee53b1cab33d0721ad14c2160da6a308f2fcc709dcfcc2f83b80e",
            "0xba65a75d0797079fa28beb4ed97e6cdfe0f93fe4c1eb7c2a304cb7d308e7d6f6", 15503530, 690);

        var reader = new OrionNativeTradeReader();
        var connection = For(secondEvent, firstEvent);
        var sources = await reader.ListNativeDataSourcesAsync(connection);
        Assert.IsFalse(sources.IsError, sources.Message);
        Assert.AreEqual(source, sources.Result.Single().Name);

        var firstPage = await reader.ReadNativeRecordsAsync(source, null, 1, connection);
        Assert.IsFalse(firstPage.IsError, firstPage.Message);
        var trade = firstPage.Result.Records.Single();
        Assert.AreEqual(firstEvent.TransactionHash + ":65", trade.NativeKey);
        Assert.AreEqual("0x3ca2070165b221fe655f27bfbbb814418d37844c", trade.Fields["OrionBuyer"]);
        Assert.AreEqual("0xdac17f958d2ee523a2206206994597c13d831ec7", trade.Fields["OrionQuoteAsset"]);
        Assert.AreEqual("169594000000", trade.Fields["OrionFilledPriceRaw"]);

        var secondPage = await reader.ReadNativeRecordsAsync(source, firstPage.Result.ContinuationToken, 1, connection);
        Assert.IsFalse(secondPage.IsError, secondPage.Message);
        Assert.AreEqual(secondEvent.TransactionHash + ":690", secondPage.Result.Records.Single().NativeKey);
        Assert.IsNull(secondPage.Result.ContinuationToken);

        var mapping = await reader.QueryNativeRecordsAsync(source, "OrionBlockNumber", secondEvent.BlockNumber,
            ["OrionFilledAmountRaw", "OrionQuoteAmountRaw"], 1, connection);
        Assert.IsFalse(mapping.IsError, mapping.Message);
        var mapped = mapping.Result.Single();
        Assert.AreEqual(secondEvent.TransactionHash + ":690", mapped.NativeKey);
        Assert.AreEqual("325000000000", mapped.Fields["OrionFilledAmountRaw"]);
        Assert.AreEqual("53463898300", mapped.Fields["OrionQuoteAmountRaw"]);
        Assert.IsFalse(mapped.Fields.ContainsKey("OrionBlockNumber"));

        Assert.IsTrue((await reader.ReadNativeRecordsAsync(source, null, 1,
            For(firstEvent with { LogIndex = firstEvent.LogIndex + 1 }))).IsError);
        Assert.IsTrue((await reader.ReadNativeRecordsAsync(source, firstPage.Result.ContinuationToken, 1,
            For(firstEvent))).IsError);
    }

    private static NativeConnection For(params TradeIdentity[] events) => new()
    {
        ["apiKey"] = Key(),
        ["events"] = JsonSerializer.Serialize(events, new JsonSerializerOptions { PropertyNamingPolicy = JsonNamingPolicy.CamelCase })
    };

    private sealed record TradeIdentity(string TransactionHash, string BlockHash, long BlockNumber, int LogIndex);
}
