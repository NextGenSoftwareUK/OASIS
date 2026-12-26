using NextGenSoftware.OASIS.API.Core.Enums;
using NextGenSoftware.OASIS.API.Core.Interfaces;
using NextGenSoftware.OASIS.API.Core.Managers;
using NextGenSoftware.OASIS.API.DNA;
using NextGenSoftware.Utilities;
using Xunit;

namespace NextGenSoftware.OASIS.API.Core.UnitTests;

/// <summary>An avatar's social feed and shares reach only its own providers; registering during a feed is safe; settings are never read back.</summary>
public class SocialProviderIsolationTests
{
    private static SocialManager Create()
    {
        var dna = new OASISDNA
        {
            OASIS = new NextGenSoftware.OASIS.API.DNA.OASIS { HyperDriveMode = HyperDriveModes.Legacy, StorageProviders = new StorageProviderSettings { LogSwitchingProviders = false } }
        };
        var provider = new Moq.Mock<IOASISStorageProvider>();
        provider.SetupAllProperties();
        provider.Object.ProviderType = new EnumValue<ProviderType>(ProviderType.MongoDBOASIS);
        provider.Object.ProviderCategory = new EnumValue<ProviderCategory>(ProviderCategory.Storage);
        provider.Object.ProviderName = "test-mongo";
        provider.Object.IsProviderActivated = true;
        var providers = new ProviderManager(null, dna);
        providers.RegisterProvider(provider.Object);
        providers.SetAndActivateCurrentStorageProvider(provider.Object);
        return new SocialManager(provider.Object, dna, providers);
    }

    [Fact]
    public async Task AnAvatarsFeedHoldsOnlyPostsFromItsOwnProviders()
    {
        var manager = Create();
        var mine = Guid.NewGuid(); var other = Guid.NewGuid();
        await manager.RegisterSocialProviderAsync(mine, "mastodon", "token-a");
        await manager.RegisterSocialProviderAsync(other, "bluesky", "token-b");

        var feed = await manager.GetSocialFeedAsync(mine);

        Assert.False(feed.IsError, feed.Message);
        Assert.NotEmpty(feed.Result);
        Assert.All(feed.Result, post => Assert.Equal("mastodon", post.ProviderName));
    }

    [Fact]
    public async Task RegisteringWhileFeedsAreBeingReadNeverBreaksARead()
    {
        var manager = Create();
        var avatar = Guid.NewGuid();
        await manager.RegisterSocialProviderAsync(avatar, "mastodon", "token");
        using var stop = new CancellationTokenSource();

        var registering = Task.Run(async () =>
        {
            for (int i = 0; i < 400 && !stop.IsCancellationRequested; i++)
                await manager.RegisterSocialProviderAsync(Guid.NewGuid(), "p" + i, "token");
        });
        var failures = new List<string>();
        for (int i = 0; i < 20; i++)
        {
            var feed = await manager.GetSocialFeedAsync(avatar);
            if (feed.IsError) failures.Add(feed.Message);
        }
        stop.Cancel();
        await registering;

        Assert.Empty(failures);
    }

    [Fact]
    public async Task TheListShowsWhichSettingsAreSetButNeverTheirValues()
    {
        var manager = Create();
        var avatar = Guid.NewGuid();
        await manager.RegisterSocialProviderAsync(avatar, "mastodon", "token", new Dictionary<string, object> { ["clientSecret"] = "very-secret" });

        var listed = await manager.GetRegisteredProvidersAsync(avatar);

        var provider = Assert.Single(listed.Result);
        Assert.True(provider.Settings.ContainsKey("clientSecret"));
        Assert.DoesNotContain("very-secret", provider.Settings.Values.Select(v => v?.ToString()));
        Assert.NotEqual("token", provider.AccessToken);
    }
}
