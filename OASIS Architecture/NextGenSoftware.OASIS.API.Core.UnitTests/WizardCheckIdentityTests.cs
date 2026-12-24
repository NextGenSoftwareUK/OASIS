using System;
using System.Threading.Tasks;
using Moq;
using NextGenSoftware.OASIS.API.Core.Enums;
using NextGenSoftware.OASIS.API.Core.Helpers;
using NextGenSoftware.OASIS.API.Core.Interfaces;
using NextGenSoftware.OASIS.API.Core.Managers;
using NextGenSoftware.OASIS.API.DNA;
using NextGenSoftware.OASIS.Common;
using NextGenSoftware.Utilities;
using Xunit;

namespace NextGenSoftware.OASIS.API.Core.UnitTests;

/// <summary>A role counts only when the avatar the store returned is the one that was asked about.</summary>
public class WizardCheckIdentityTests
{
    private static HolonManager ManagerWhoseStoreReturns(IAvatar avatar)
    {
        var provider = new Mock<IOASISStorageProvider>();
        provider.SetupAllProperties();
        provider.SetupGet(p => p.ProviderType).Returns(new EnumValue<ProviderType>(ProviderType.MongoDBOASIS));
        provider.SetupGet(p => p.ProviderCategory).Returns(new EnumValue<ProviderCategory>(ProviderCategory.Storage));
        provider.SetupGet(p => p.ProviderName).Returns("fixture");
        provider.SetupGet(p => p.IsProviderActivated).Returns(true);
        provider.Setup(p => p.LoadAvatar(It.IsAny<Guid>(), It.IsAny<int>())).Returns(() => new OASISResult<IAvatar>(avatar) { IsLoaded = true });
        provider.Setup(p => p.LoadAvatarAsync(It.IsAny<Guid>(), It.IsAny<int>())).ReturnsAsync(() => new OASISResult<IAvatar>(avatar) { IsLoaded = true });

        var dna = new OASISDNA();
        dna.OASIS.HyperDriveMode = HyperDriveModes.Legacy;
        dna.OASIS.StorageProviders = new StorageProviderSettings { ProviderMethodCallTimeOutSeconds = 30 };
        var routing = new ProviderManager(null, dna) { IsAutoFailOverEnabled = false, IsAutoReplicationEnabled = false, IsAutoLoadBalanceEnabled = false };
        Assert.True(routing.RegisterProvider(provider.Object));
        Assert.False(routing.SetAndActivateCurrentStorageProvider(provider.Object).IsError);
        return new HolonManager(provider.Object, dna, routing);
    }

    private static Holons.Avatar Wizard() => new() { Id = Guid.NewGuid(), AvatarType = new EnumValue<AvatarType>(AvatarType.Wizard) };

    [Fact]
    public async Task TheStoredWizardIsAWizard()
    {
        var wizard = Wizard();
        var manager = ManagerWhoseStoreReturns(wizard);

        Assert.True(await manager.IsAvatarWizardAsync(wizard.Id));
        Assert.True(manager.IsAvatarWizard(wizard.Id));
    }

    [Fact]
    public async Task AnotherAvatarsRecordGivesNoRole()
    {
        var manager = ManagerWhoseStoreReturns(Wizard());
        var someoneElse = Guid.NewGuid();

        Assert.False(await manager.IsAvatarWizardAsync(someoneElse));
        Assert.False(manager.IsAvatarWizard(someoneElse));
    }
}
