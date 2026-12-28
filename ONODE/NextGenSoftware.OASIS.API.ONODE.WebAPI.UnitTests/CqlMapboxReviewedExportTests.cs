using NextGenSoftware.OASIS.API.Core.Enums;
using NextGenSoftware.OASIS.API.ONODE.WebAPI.Services.Cql;

namespace NextGenSoftware.OASIS.API.ONODE.WebAPI.UnitTests;

public sealed class CqlMapboxReviewedExportTests
{
    [Fact]
    [Trait("Category", "RequiresSetting")]
    public async Task OfficialBasicExportReturnsExactRowsThroughTypedCqlAndSql()
    {
        const ProviderType provider = ProviderType.MapboxOASIS;
        var archive = Environment.GetEnvironmentVariable("OASIS_MAPBOX_BASIC_STYLE")
            ?? throw new InvalidOperationException("The reviewed official Mapbox style export is required.");
        var owner = Guid.NewGuid();
        var expected = new Dictionary<Guid, string>
        {
            [Guid.ParseExact("a99053da23dc3c4ae17b39c261d6f15f", "N")] = "background",
            [Guid.ParseExact("05628267b37c6208b06aaf5cf480722f", "N")] = "landuse_overlay_national_park",
            [Guid.ParseExact("2e48c004d58e74d986f1351bf9f4c0c2", "N")] = "landuse_park"
        };
        var encoded = Convert.ToBase64String(await File.ReadAllBytesAsync(archive));
        var source = ReviewedNativeCatalogueQuerySource.MapboxBasicStyle(owner, encoded);
        using var deadline = new CancellationTokenSource(TimeSpan.FromSeconds(90));
        var activation = await source.ActivateQuerySourceAsync(deadline.Token);
        Assert.True(activation.Result && !activation.IsError, activation.ErrorCode);
        await ReviewedNativeCatalogueCqlProbe.AssertExactRowsAsync(source, provider, owner, expected.Keys.ToArray(), row =>
        {
            Assert.Equal("basic-v8", row.MetaData["MapboxStyleId"]?.ToString());
            Assert.Equal(expected[row.Id], row.MetaData["MapboxLayerId"]?.ToString());
            Assert.False(string.IsNullOrWhiteSpace(row.MetaData["MapboxLayerType"]?.ToString()));
        }, deadline.Token);
    }
}
