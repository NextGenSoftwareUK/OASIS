using NextGenSoftware.OASIS.API.Core.Objects.NativeData;
using Xunit;

namespace NextGenSoftware.OASIS.API.Providers.SOLIDOASIS.UnitTests;

public sealed class SolidPublicResourceImportTests
{
    [Fact]
    public async Task ImportsActualWebAclResourcesAndProjectsTheirExactScalarMetadata()
    {
        const string pod = "https://127.0.0.1:19443/";
        const string container = "records/";
        Assert.Equal(pod, Environment.GetEnvironmentVariable("OASIS_SOLID_TRACK4_POD"));
        using var reader = new SOLIDOASIS("https://reader.invalid", "");
        var settings = new NativeConnection { ["podUrl"] = pod, ["containers"] = container };
        var previous = NativeConnectionGuard.AllowPrivateOverride;
        NativeConnectionGuard.AllowPrivateOverride = true;
        try
        {
            var sources = await reader.ListNativeDataSourcesAsync(settings);
            Assert.False(sources.IsError, sources.Message);
            var source = Assert.Single(sources.Result);
            Assert.Equal(container, source.Name);
            Assert.Equal(2L, source.EstimatedRecordCount);

            var first = await reader.ReadNativeRecordsAsync(container, null, 1, settings);
            Assert.False(first.IsError, first.Message);
            var alpha = Assert.Single(first.Result.Records);
            Assert.Equal("records/alpha.txt", alpha.NativeKey);
            Assert.Equal(5L, alpha.Fields["size"]);
            Assert.NotNull(first.Result.ContinuationToken);

            var second = await reader.ReadNativeRecordsAsync(container, first.Result.ContinuationToken, 1, settings);
            Assert.False(second.IsError, second.Message);
            Assert.Equal("records/beta.txt", Assert.Single(second.Result.Records).NativeKey);
            Assert.Null(second.Result.ContinuationToken);

            var selected = await reader.QueryNativeRecordsAsync(container, "size", 11L,
                ["contentType", "size"], 1, settings);
            Assert.False(selected.IsError, selected.Message);
            var record = Assert.Single(selected.Result);
            Assert.Equal("records/beta.txt", record.NativeKey);
            Assert.Equal("text/plain", record.Fields["contentType"]);
            Assert.Equal(11L, record.Fields["size"]);
            Assert.Equal(2, record.Fields.Count);
        }
        finally
        {
            NativeConnectionGuard.AllowPrivateOverride = previous;
        }
    }
}
