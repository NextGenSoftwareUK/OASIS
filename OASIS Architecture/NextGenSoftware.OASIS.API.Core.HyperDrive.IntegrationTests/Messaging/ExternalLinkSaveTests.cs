using NextGenSoftware.OASIS.API.Core.Enums;
using NextGenSoftware.OASIS.API.Core.Helpers;
using NextGenSoftware.OASIS.API.Core.Holons;
using Xunit;

namespace NextGenSoftware.OASIS.API.Core.HyperDrive.IntegrationTests.Messaging;

/// <summary>
/// Games open the links of quest and GeoHotSpot records, so an ordinary save (the data API and native import) refuses
/// the ones they must not open. Real legacy and V2 managers over the real SQLite store.
/// </summary>
public sealed partial class MessagingSqliteTests
{
    private const string LinkedObjectives = "[{\"CrossGameEventsOnComplete\":[{\"WebsiteUrl\":\"URL\"}]}]";

    private static Holon Linking(HolonType type, string key, object value)
    {
        var holon = new Holon(type) { Id = Guid.NewGuid(), Name = "linked" };
        holon.MetaData[key] = value;
        return holon;
    }

    [Theory]
    [InlineData(HolonType.Quest, "WebsiteUrl", "file:///c:/windows/system32/calc.exe")]
    [InlineData(HolonType.GeoHotSpot, "websiteurl", "https://example.com/a\" & calc")]
    [InlineData(HolonType.GeoHotSpot, "AudioUrl", "javascript:alert(1)")]
    [InlineData(HolonType.Mission, "VideoUrl", "https://user@example.com/")]
    public async Task OrdinarySave_RefusesALinkGamesMustNotOpen(HolonType type, string key, string url)
    {
        var legacy = await _legacy.SaveHolonAsync(Linking(type, key, url), _carol);
        var v2 = await _holons.SaveHolonAsync(Linking(type, key, url), _carol);

        Assert.True(legacy.IsError);
        Assert.Equal(ExternalLinks.RefusedErrorCode, legacy.ErrorCode);
        Assert.True(v2.IsError);
    }

    [Theory]
    [InlineData(HolonType.Quest)]
    [InlineData(HolonType.Chapter)]
    public async Task OrdinarySave_RefusesALinkInsideAnObjective(HolonType type)
    {
        var holon = Linking(type, "Objectives", LinkedObjectives.Replace("URL", "ms-msdt:/id"));

        var saved = await _legacy.SaveHolonAsync(holon, _carol);

        Assert.True(saved.IsError);
        Assert.Equal(ExternalLinks.RefusedErrorCode, saved.ErrorCode);
    }

    [Fact]
    public async Task OrdinarySave_AcceptsWebLinks_AndLeavesOtherHolonsAlone()
    {
        var quest = Linking(HolonType.Quest, "Objectives", LinkedObjectives.Replace("URL", "https://example.com/page?a=1"));
        var spot = Linking(HolonType.GeoHotSpot, "WebsiteUrl", "http://example.com/");
        var other = Linking(HolonType.Holon, "WebsiteUrl", "ftp://example.com/");

        foreach (var holon in new[] { quest, spot, other })
        {
            var saved = await _legacy.SaveHolonAsync(holon, _carol);
            Assert.False(saved.IsError, saved.Message);
        }
    }
}
