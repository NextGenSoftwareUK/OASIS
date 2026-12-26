using Moq;
using NextGenSoftware.OASIS.API.Core.Enums;
using NextGenSoftware.OASIS.API.Core.Holons;
using NextGenSoftware.OASIS.API.Core.Interfaces;
using NextGenSoftware.OASIS.API.Core.Managers;
using NextGenSoftware.OASIS.API.DNA;
using NextGenSoftware.OASIS.Common;

namespace NextGenSoftware.OASIS.API.Core.UnitTests.HyperDrive;

public sealed partial class HyperDriveProviderExecutionTests
{
    [Fact]
    public async Task ARefusedSignUpReturnsNoAvatarAndSavesNothing()
    {
        var store = CreateActiveProvider(ProviderType.LocalFileOASIS, "first");
        store.Setup(p => p.LoadAvatarByEmail("someone@example.com", 0)).Returns(() => new OASISResult<IAvatar>());
        store.Setup(p => p.LoadAvatarByUsername("someone", 0)).Returns(() => new OASISResult<IAvatar>(new Avatar { Username = "someone" }));
        var dna = CreateDna(HyperDriveModes.Legacy);
        var providers = new ProviderManager(null, dna) { IsAutoFailOverEnabled = false, IsAutoLoadBalanceEnabled = false, IsAutoReplicationEnabled = false };
        providers.RegisterProvider(store.Object);
        providers.SetAndActivateCurrentStorageProvider(store.Object);

        var refused = await new AvatarManager(store.Object, dna, providers).RegisterAsync("Mx", "Some", "One",
            "someone@example.com", "correct horse battery", "someone", AvatarType.User, OASISType.OASISAPIREST);

        Assert.True(refused.IsError);
        Assert.Null(refused.Result);
        Assert.DoesNotContain(store.Invocations, call => call.Method.Name.StartsWith("Save", StringComparison.Ordinal));
    }
}
