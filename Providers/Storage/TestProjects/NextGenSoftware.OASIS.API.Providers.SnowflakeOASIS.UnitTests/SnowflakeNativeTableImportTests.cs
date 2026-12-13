using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using System.Threading.Tasks;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using NextGenSoftware.OASIS.API.Core.Objects.NativeData;

namespace NextGenSoftware.OASIS.API.Providers.SnowflakeOASIS.UnitTests;

[TestClass]
public sealed class SnowflakeNativeTableImportTests
{
    [TestMethod]
    [TestCategory("RequiresSetting")]
    public async Task ImportsAndProjectsSnowflakesPublishedRegionTable()
    {
        var json = Environment.GetEnvironmentVariable("SNOWFLAKE_TRACK4_READER_JSON");
        Assert.IsFalse(string.IsNullOrWhiteSpace(json), "The protected Snowflake Track 4 reader is required.");
        Dictionary<string, string>? settings;
        try
        {
            settings = JsonSerializer.Deserialize<Dictionary<string, string>>(json!);
        }
        catch (JsonException)
        {
            Assert.Fail("The protected Snowflake Track 4 reader must be a JSON object of strings.");
            return;
        }
        Assert.IsNotNull(settings);
        const string table = "REGION";
        var connection = new NativeConnection(settings!)
        {
            ["database"] = "SNOWFLAKE_SAMPLE_DATA",
            ["schema"] = "TPCH_SF1",
            ["table"] = table,
            ["key"] = "R_REGIONKEY"
        };
        var provider = new SnowflakeNativeTableReader();

        var sources = await provider.ListNativeDataSourcesAsync(connection);
        Assert.IsFalse(sources.IsError, sources.Message);
        Assert.AreEqual(table, sources.Result.Single().Name);

        var first = await provider.ReadNativeRecordsAsync(table, null, 1, connection);
        Assert.IsFalse(first.IsError, first.Message);
        Assert.AreEqual("[0]", first.Result.Records.Single().NativeKey);
        Assert.AreEqual("AFRICA", first.Result.Records.Single().Fields["R_NAME"]);
        Assert.IsNotNull(first.Result.ContinuationToken);

        var second = await provider.ReadNativeRecordsAsync(table, first.Result.ContinuationToken, 1, connection);
        Assert.IsFalse(second.IsError, second.Message);
        Assert.AreEqual("[1]", second.Result.Records.Single().NativeKey);
        Assert.AreEqual("AMERICA", second.Result.Records.Single().Fields["R_NAME"]);

        var projected = await provider.QueryNativeRecordsAsync(table, "R_REGIONKEY", 1L, ["R_NAME"], 1, connection);
        Assert.IsFalse(projected.IsError, projected.Message);
        var match = projected.Result.Single();
        Assert.AreEqual(second.Result.Records.Single().NativeKey, match.NativeKey);
        Assert.AreEqual("AMERICA", match.Fields["R_NAME"]);
        Assert.AreEqual(1, match.Fields.Count);
    }
}
