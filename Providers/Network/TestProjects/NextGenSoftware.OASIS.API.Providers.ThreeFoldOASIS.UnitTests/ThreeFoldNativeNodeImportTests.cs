using System;
using System.Globalization;
using System.Linq;
using System.Threading.Tasks;
using NextGenSoftware.OASIS.API.Core.Objects.NativeData;
using Xunit;

namespace NextGenSoftware.OASIS.API.Providers.ThreeFoldOASIS.UnitTests;

public sealed class ThreeFoldNativeNodeImportTests
{
    [Fact, Trait("Category", "RequiresSetting")]
    public async Task ImportsSelectedPublicNodesAndProjectsReportedGridMetadata()
    {
        Assert.Equal("true", Environment.GetEnvironmentVariable("GITHUB_ACTIONS"));
        const string source = "threefold-mainnet-grid-proxy:https://gridproxy.grid.tf/";
        var connection = new NativeConnection { ["nodeIds"] = "100,1,83" };
        var reader = new ThreeFoldNativeNodeReader();
        var sources = await reader.ListNativeDataSourcesAsync(connection);
        Assert.False(sources.IsError, sources.Message);
        Assert.Equal(source, sources.Result.Single().Name);

        var first = await reader.ReadNativeRecordsAsync(source, null, 1, connection);
        Assert.False(first.IsError, first.Message);
        Assert.Equal("1", first.Result.Records.Single().NativeKey);
        Assert.NotNull(first.Result.ContinuationToken);
        var second = await reader.ReadNativeRecordsAsync(source, first.Result.ContinuationToken, 2, connection);
        Assert.False(second.IsError, second.Message);
        Assert.Equal(new[] { "83", "100" }, second.Result.Records.Select(row => row.NativeKey));
        Assert.Null(second.Result.ContinuationToken);

        var query = await reader.QueryNativeRecordsAsync(source, "ThreeFoldNodeId", "83",
            ["ThreeFoldFarmId", "ThreeFoldGridVersion"], 1, connection);
        Assert.False(query.IsError, query.Message);
        var row = query.Result.Single();
        Assert.Equal("83", row.NativeKey);
        Assert.True(uint.TryParse(Assert.IsType<string>(row.Fields["ThreeFoldFarmId"]), NumberStyles.None,
            CultureInfo.InvariantCulture, out var farm) && farm != 0);
        Assert.True(uint.TryParse(Assert.IsType<string>(row.Fields["ThreeFoldGridVersion"]), NumberStyles.None,
            CultureInfo.InvariantCulture, out var version) && version != 0);
        Assert.False(row.Fields.ContainsKey("ThreeFoldNodeId"));

        var changed = new NativeConnection(connection) { ["nodeIds"] = "83" };
        Assert.True((await reader.ReadNativeRecordsAsync(source, first.Result.ContinuationToken, 1, changed)).IsError);
        var malformed = new NativeConnection(connection) { ["nodeIds"] = "0001" };
        Assert.True((await reader.ListNativeDataSourcesAsync(malformed)).IsError);
    }
}
