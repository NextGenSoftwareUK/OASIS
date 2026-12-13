using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using System.Threading.Tasks;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using NextGenSoftware.OASIS.API.Core.Objects.NativeData;

namespace NextGenSoftware.OASIS.API.Providers.NansenOASIS.UnitTests;

[TestClass]
public sealed class NansenNativeHistoricalBalanceTests
{
    [TestMethod, TestCategory("RequiresSetting")]
    public async Task ImportsAndProjectsApprovedHistoricalEthereumBalances()
    {
        var apiKey = Environment.GetEnvironmentVariable("NANSEN_API_KEY");
        var json = Environment.GetEnvironmentVariable("NANSEN_TRACK4_FIXTURE_JSON");
        Assert.IsFalse(string.IsNullOrWhiteSpace(apiKey) || string.IsNullOrWhiteSpace(json),
            "The approved Nansen key and historical balance fixture are required.");

        Dictionary<string, string>? settings;
        try
        {
            settings = JsonSerializer.Deserialize<Dictionary<string, string>>(json!);
        }
        catch (JsonException)
        {
            Assert.Fail("The protected Nansen historical fixture must be a JSON object of strings.");
            return;
        }
        Assert.IsNotNull(settings);
        var connection = new NativeConnection(settings!) { ["apiKey"] = apiKey! };
        const string source = "nansen-ethereum-historical-balances";
        var reader = new NansenNativeHistoricalBalanceReader();

        var listed = await reader.ListNativeDataSourcesAsync(connection);
        Assert.IsFalse(listed.IsError, listed.Message);
        var data = listed.Result.Single();
        Assert.AreEqual(source, data.Name);
        Assert.IsTrue(data.EstimatedRecordCount >= 2, "Choose an approved fixture with two historical balance observations.");

        var first = await reader.ReadNativeRecordsAsync(source, null, 1, connection);
        Assert.IsFalse(first.IsError, first.Message);
        Assert.IsNotNull(first.Result.ContinuationToken);
        var second = await reader.ReadNativeRecordsAsync(source, first.Result.ContinuationToken, 1, connection);
        Assert.IsFalse(second.IsError, second.Message);
        var expected = second.Result.Records.Single();
        Assert.AreNotEqual(first.Result.Records.Single().NativeKey, expected.NativeKey);
        Assert.AreEqual(connection["address"].ToLowerInvariant(), expected.Fields["NansenWalletAddress"]);
        Assert.AreEqual(DateTimeKind.Utc, ((DateTime)expected.Fields["NansenBlockTimestampUtc"]).Kind);

        KeyValuePair<string, object>[] predicates =
        [
            new("NansenBlockTimestampUtc", expected.Fields["NansenBlockTimestampUtc"]),
            new("NansenTokenAddress", expected.Fields["NansenTokenAddress"])
        ];
        var projected = await reader.QueryNativeRecordsAsync(source, predicates, ["NansenTokenSymbol", "NansenTokenAmount"], 1, connection);
        Assert.IsFalse(projected.IsError, projected.Message);
        var match = projected.Result.Single();
        Assert.AreEqual(expected.NativeKey, match.NativeKey);
        Assert.AreEqual(expected.Fields["NansenTokenSymbol"], match.Fields["NansenTokenSymbol"]);
        Assert.AreEqual(expected.Fields["NansenTokenAmount"], match.Fields["NansenTokenAmount"]);
        Assert.AreEqual(2, match.Fields.Count);
    }
}
