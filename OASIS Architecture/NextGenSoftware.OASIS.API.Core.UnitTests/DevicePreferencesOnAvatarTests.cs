using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using NextGenSoftware.OASIS.API.Core.Managers;
using NextGenSoftware.OASIS.API.DNA;
using Xunit;

namespace NextGenSoftware.OASIS.API.Core.UnitTests;

/// <summary>Game and Our World preferences live on the avatar and start at their defaults.</summary>
public sealed class DevicePreferencesOnAvatarTests
{
    private static HolonManager Holons(PasswordResetRig rig)
        => new HolonManager(null, new OASISDNA(), new ProviderManager(null, new OASISDNA())) { PreferenceAccounts = () => rig.Manager };

    [Theory]
    [InlineData("game")]
    [InlineData("omniverse")]
    public async Task PreferencesStartEmptyAndAreMergedOnTheAvatar(string category)
    {
        var rig = new PasswordResetRig();
        var holons = Holons(rig);

        var before = await holons.GetAllSettingsAsync(rig.AvatarId, category);
        Assert.False(before.IsError, before.Message);
        Assert.Empty(before.Result);

        Assert.False((await holons.SaveSettingsAsync(rig.AvatarId, category, new Dictionary<string, object> { ["masterVolume"] = 0.5 })).IsError);
        Assert.False((await holons.SaveSettingAsync(rig.AvatarId, category, "voiceVolume", 0.25)).IsError);

        var after = (await holons.ReadAllSettingsAsync(rig.AvatarId, category)).Result;
        Assert.Equal(0.5, Convert.ToDouble(after["masterVolume"]));
        Assert.Equal(0.25, Convert.ToDouble(after["voiceVolume"]));
        Assert.True(rig.Stored.MetaData.ContainsKey("preferences"));
    }

    [Fact]
    public async Task SavingOneCategoryKeepsTheOthersAlreadyOnTheAvatar()
    {
        var rig = new PasswordResetRig();
        var holons = Holons(rig);
        await holons.SaveSettingAsync(rig.AvatarId, "omniverse", "theme", "dark");
        await holons.SaveSettingAsync(rig.AvatarId, "game", "masterVolume", 0.1);

        Assert.Equal("dark", (await holons.LoadSettingAsync<string>(rig.AvatarId, "omniverse", "theme")).Result);
    }
}
