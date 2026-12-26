using NextGenSoftware.OASIS.API.Core.Enums;
using NextGenSoftware.OASIS.API.Core.Managers;
using Xunit;

namespace NextGenSoftware.OASIS.API.Core.UnitTests;

/// <summary>The karma text bounds are Core's, so REST, GraphQL, gRPC and MCP are all held to them.</summary>
public class KarmaSourceTextBoundsTests
{
    [Theory]
    [InlineData(200, 2000, true)]
    [InlineData(201, 10, false)]
    [InlineData(10, 2001, false)]
    public void TheManagerBoundsTitleAndDescriptionLength(int title, int description, bool allowed)
    {
        string? reason = KarmaManager.CheckKarmaSourceText(new string('t', title), new string('d', description));

        Assert.Equal(allowed, reason == null);
    }

    [Fact]
    public void NoTextIsAllowed() => Assert.Null(KarmaManager.CheckKarmaSourceText(null, null));

    [Fact]
    public async Task AnOverlongChangeIsRefusedBeforeAnyAvatarIsLoaded()
    {
        var dna = new NextGenSoftware.OASIS.API.DNA.OASISDNA
        {
            OASIS = new NextGenSoftware.OASIS.API.DNA.OASIS { HyperDriveMode = NextGenSoftware.OASIS.API.DNA.HyperDriveModes.Legacy,
                StorageProviders = new NextGenSoftware.OASIS.API.DNA.StorageProviderSettings { LogSwitchingProviders = false } }
        };
        var provider = new Moq.Mock<NextGenSoftware.OASIS.API.Core.Interfaces.IOASISStorageProvider>();
        provider.SetupAllProperties();
        provider.Object.ProviderType = new NextGenSoftware.Utilities.EnumValue<NextGenSoftware.OASIS.API.Core.Enums.ProviderType>(NextGenSoftware.OASIS.API.Core.Enums.ProviderType.MongoDBOASIS);
        provider.Object.ProviderCategory = new NextGenSoftware.Utilities.EnumValue<NextGenSoftware.OASIS.API.Core.Enums.ProviderCategory>(NextGenSoftware.OASIS.API.Core.Enums.ProviderCategory.Storage);
        provider.Object.ProviderName = "test-mongo";
        provider.Object.IsProviderActivated = true;
        var providers = new ProviderManager(null, dna);
        providers.RegisterProvider(provider.Object);
        providers.SetAndActivateCurrentStorageProvider(provider.Object);
        var manager = new KarmaManager(provider.Object, dna, providers);
        string longTitle = new('t', KarmaManager.MaxSourceTitleLength + 1);

        var added = await manager.AddKarmaToAvatarAsync(Guid.NewGuid(), KarmaTypePositive.Other, KarmaSourceType.Other, longTitle, "d", karmaOverride: 5);
        var removed = await manager.RemoveKarmaFromAvatarAsync(Guid.NewGuid(), KarmaTypeNegative.Other, KarmaSourceType.Other, longTitle, "d", karmaOverride: 5);
        var addedSync = manager.AddKarmaToAvatar(Guid.NewGuid(), KarmaTypePositive.Other, KarmaSourceType.Other, longTitle, "d", karmaOverride: 5);

        Assert.True(added.IsError); Assert.Contains("title", added.Message);
        Assert.True(removed.IsError); Assert.Contains("title", removed.Message);
        Assert.True(addedSync.IsError); Assert.Contains("title", addedSync.Message);
    }
}
