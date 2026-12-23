using Moq;
using NextGenSoftware.OASIS.API.Core.Enums;
using NextGenSoftware.OASIS.API.Core.Interfaces;
using NextGenSoftware.OASIS.API.Core.Managers;
using NextGenSoftware.OASIS.API.DNA;
using NextGenSoftware.OASIS.Common;

namespace NextGenSoftware.OASIS.API.Core.UnitTests.HyperDrive;

public sealed partial class HyperDriveProviderExecutionTests
{

    private const string SaveFailureCode = "SAVE_FAILED_FOR_TEST";

    private AvatarManager ManagerWhoseSaveFails(Mock<IOASISStorageProvider> provider)
    {
        provider.Setup(p => p.LoadAvatarByEmail("someone@example.com", 0)).Returns(() => LookupAnswer(Lookup.Missing));
        provider.Setup(p => p.LoadAvatarByUsername("someone", 0)).Returns(() => LookupAnswer(Lookup.Missing));
        provider.Setup(p => p.SaveAvatar(It.IsAny<IAvatar>())).Returns(() => new OASISResult<IAvatar>
            { IsError = true, IsSaved = false, ErrorCode = SaveFailureCode, Message = "the store refused the save" });
        provider.Setup(p => p.SaveAvatarAsync(It.IsAny<IAvatar>())).ReturnsAsync(() => new OASISResult<IAvatar>
            { IsError = true, IsSaved = false, ErrorCode = SaveFailureCode, Message = "the store refused the save" });
        var dna = CreateDna(HyperDriveModes.Legacy);
        var providers = new ProviderManager(null, dna) { IsAutoFailOverEnabled = false, IsAutoLoadBalanceEnabled = false, IsAutoReplicationEnabled = false };
        providers.RegisterProvider(provider.Object);
        providers.SetAndActivateCurrentStorageProvider(provider.Object);
        return new AvatarManager(provider.Object, dna, providers);
    }

    // A sign-up whose save fails hands back no avatar and keeps the save error code.
    [Fact]
    public async Task AFailedSignUpReturnsNoAvatarAndTheSaveErrorCodeAsync()
    {
        var manager = ManagerWhoseSaveFails(CreateActiveProvider(ProviderType.LocalFileOASIS, "first"));

        var registered = await manager.RegisterAsync("Mx", "Some", "One", "someone@example.com", "correct horse battery",
            "someone", AvatarType.User, OASISType.OASISAPIREST);

        Assert.True(registered.IsError);
        Assert.Null(registered.Result);
        Assert.Equal(SaveFailureCode, registered.ErrorCode);
    }

    [Fact]
    public void AFailedSignUpReturnsNoAvatarAndTheSaveErrorCode()
    {
        var manager = ManagerWhoseSaveFails(CreateActiveProvider(ProviderType.LocalFileOASIS, "first"));

        var registered = manager.Register("Mx", "Some", "One", "someone@example.com", "correct horse battery",
            "someone", AvatarType.User, OASISType.OASISAPIREST);

        Assert.True(registered.IsError);
        Assert.Null(registered.Result);
        Assert.Equal(SaveFailureCode, registered.ErrorCode);
    }
}
