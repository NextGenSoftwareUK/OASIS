using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text.Json;
using System.Threading.Tasks;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using NextGenSoftware.OASIS.API.Core.Objects.NativeData;

namespace NextGenSoftware.OASIS.API.Providers.MotherDuckOASIS.UnitTests;

[TestClass]
public sealed class MotherDuckNativeTableImportTests
{
    [TestMethod, TestCategory("RequiresSetting")]
    public async Task ImportsAndProjectsTheApprovedMotherDuckApplicationTable()
    {
        var token = Environment.GetEnvironmentVariable("MOTHERDUCK_TRACK4_READ_TOKEN");
        var json = Environment.GetEnvironmentVariable("MOTHERDUCK_TRACK4_FIXTURE_JSON");
        Assert.IsFalse(string.IsNullOrWhiteSpace(token) || string.IsNullOrWhiteSpace(json),
            "The approved MotherDuck Read Scaling token and application table are required.");

        Dictionary<string, string>? settings;
        try
        {
            settings = JsonSerializer.Deserialize<Dictionary<string, string>>(json!);
        }
        catch (JsonException)
        {
            Assert.Fail("The MotherDuck table settings must be a JSON object of strings.");
            return;
        }
        Assert.IsNotNull(settings);
        var connection = new NativeConnection(settings!) { ["readerToken"] = token! };
        var source = connection.Require("table");
        var key = connection.Require("keyColumn");
        var reader = new MotherDuckNativeTableReader();

        var sources = await reader.ListNativeDataSourcesAsync(connection);
        Assert.IsFalse(sources.IsError, sources.Message);
        Assert.AreEqual(source, sources.Result.Single().Name);

        var first = await reader.ReadNativeRecordsAsync(source, null, 1, connection);
        Assert.IsFalse(first.IsError, first.Message);
        Assert.IsNotNull(first.Result.ContinuationToken);
        var second = await reader.ReadNativeRecordsAsync(source, first.Result.ContinuationToken, 1, connection);
        Assert.IsFalse(second.IsError, second.Message);
        var row = second.Result.Records.Single();
        Assert.AreNotEqual(first.Result.Records.Single().NativeKey, row.NativeKey);
        var keyValue = Convert.ToInt64(row.Fields[key], CultureInfo.InvariantCulture);
        Assert.AreEqual(FormattableString.Invariant($"[{keyValue}]"), row.NativeKey);

        var projected = await reader.QueryNativeRecordsAsync(source, key, keyValue, [key], 1, connection);
        Assert.IsFalse(projected.IsError, projected.Message);
        var match = projected.Result.Single();
        Assert.AreEqual(row.NativeKey, match.NativeKey);
        Assert.AreEqual(row.Fields[key], match.Fields[key]);
        Assert.AreEqual(1, match.Fields.Count);
    }
}
