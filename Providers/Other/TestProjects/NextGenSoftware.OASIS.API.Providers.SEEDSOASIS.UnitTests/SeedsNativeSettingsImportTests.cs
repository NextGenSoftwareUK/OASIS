using System;
using System.Globalization;
using System.Linq;
using System.Threading.Tasks;
using NextGenSoftware.OASIS.API.Core.Objects.NativeData;
using Xunit;

namespace NextGenSoftware.OASIS.API.Providers.SEEDSOASIS.UnitTests;

public sealed class SeedsNativeSettingsImportTests
{
    [Fact, Trait("Category", "RequiresSetting")]
    public async Task ImportsReviewedTelosSettingsAndProjectsTheObservedNativeRow()
    {
        Assert.Equal("true", Environment.GetEnvironmentVariable("GITHUB_ACTIONS"));
        const string source = "seeds/telos/config";
        var connection = new NativeConnection { ["settingKeys"] = "unity.medium,unity.high,unity.low" };
        var reader = new SeedsNativeSettingsReader();
        var sources = await reader.ListNativeDataSourcesAsync(connection);
        Assert.False(sources.IsError, sources.Message);
        Assert.Equal(source, sources.Result.Single().Name);

        var first = await reader.ReadNativeRecordsAsync(source, null, 1, connection);
        Assert.False(first.IsError, first.Message);
        Assert.Equal("unity.high", first.Result.Records.Single().NativeKey);
        Assert.NotNull(first.Result.ContinuationToken);
        var next = await reader.ReadNativeRecordsAsync(source, first.Result.ContinuationToken, 2, connection);
        Assert.False(next.IsError, next.Message);
        Assert.Equal(new[] { "unity.low", "unity.medium" }, next.Result.Records.Select(row => row.NativeKey));
        Assert.Null(next.Result.ContinuationToken);

        var projected = await reader.QueryNativeRecordsAsync(source, "SeedsSettingKey", "unity.low",
            ["SeedsSettingValue", "SeedsChainId", "SeedsObservedHeadId"], 1, connection);
        Assert.False(projected.IsError, projected.Message);
        var row = projected.Result.Single();
        Assert.Equal("unity.low", row.NativeKey);
        Assert.Equal(SeedsSettingsQuerySource.ChainId, Assert.IsType<string>(row.Fields["SeedsChainId"]));
        Assert.Equal(64, Assert.IsType<string>(row.Fields["SeedsObservedHeadId"]).Length);
        Assert.True(ulong.TryParse(Assert.IsType<string>(row.Fields["SeedsSettingValue"]), NumberStyles.None,
            CultureInfo.InvariantCulture, out _));
        Assert.False(row.Fields.ContainsKey("SeedsSettingKey"));

        var changed = new NativeConnection(connection) { ["settingKeys"] = "unity.high" };
        Assert.True((await reader.ReadNativeRecordsAsync(source, first.Result.ContinuationToken, 1, changed)).IsError);
        var unknown = new NativeConnection { ["settingKeys"] = "unreviewed" };
        Assert.True((await reader.ListNativeDataSourcesAsync(unknown)).IsError);
    }
}
