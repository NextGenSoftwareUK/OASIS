using System.Collections.Generic;
using System.Linq;
using NextGenSoftware.OASIS.API.Core.Managers;
using Xunit;

namespace NextGenSoftware.OASIS.API.Core.UnitTests;

/// <summary>Only privacy settings the platform enforces are offered; the ones that guarded nothing are retired.</summary>
public class PrivacySettingsRetirementTests
{
    [Fact]
    public void OnlyProfileVisibilityAndShowKarmaAreOffered()
    {
        var settings = SettingsManager.PrivacySettingsFrom(new Dictionary<string, object>
        {
            ["profileVisibility"] = "private", ["showKarma"] = false, ["showGifts"] = false, ["allowChat"] = false
        });

        Assert.Equal(new[] { "profileVisibility", "showKarma" }, settings.Keys.OrderBy(k => k));
        Assert.Equal("private", settings["profileVisibility"]);
        Assert.Equal(false, settings["showKarma"]);
    }

    [Fact]
    public void WithNothingStoredTheDefaultsApply()
    {
        var settings = SettingsManager.PrivacySettingsFrom(null);

        Assert.Equal("public", settings["profileVisibility"]);
        Assert.Equal(true, settings["showKarma"]);
    }

    [Fact]
    public void EveryRetiredSettingIsListedOnceAndNoneOfTheEnforcedOnesIs()
    {
        Assert.Equal(7, SettingsManager.RetiredPrivacySettings.Count);
        Assert.DoesNotContain("showKarma", SettingsManager.RetiredPrivacySettings);
        Assert.DoesNotContain("profileVisibility", SettingsManager.RetiredPrivacySettings);
        Assert.DoesNotContain("requireTwoFactor", SettingsManager.RetiredSystemSettings);
        Assert.Equal(5, SettingsManager.RetiredSystemSettings.Count);
    }
}
