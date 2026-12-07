using Moq;
using NextGenSoftware.OASIS.API.Core.Enums;
using NextGenSoftware.OASIS.API.Core.Helpers;
using NextGenSoftware.OASIS.API.Core.Holons;
using NextGenSoftware.OASIS.API.Core.Interfaces;
using NextGenSoftware.OASIS.API.Core.Managers;
using NextGenSoftware.OASIS.API.DNA;
using NextGenSoftware.OASIS.Common;

namespace NextGenSoftware.OASIS.API.Core.UnitTests.HyperDrive;

public sealed partial class HyperDriveProviderExecutionTests
{
    // The provider refused the name: no other provider may be offered the account, and the caller sees that reason.
    [Theory]
    [InlineData(HyperDriveModes.Legacy)]
    [InlineData(HyperDriveModes.V2)]
    public async Task ARefusedNameIsNeverSavedElsewhereAndReturnsNoAvatar(string mode)
    {
        const string message = "Sorry, the username someone is already in use, please use another one.";
        var first = CreateActiveProvider(ProviderType.LocalFileOASIS, "first");
        var second = CreateActiveProvider(ProviderType.SQLLiteDBOASIS, "second");
        first.Setup(p => p.LoadAvatarByEmail("someone@example.com", 0)).Returns(() => new OASISResult<IAvatar>());
        first.Setup(p => p.LoadAvatarByUsername("someone", 0)).Returns(() => new OASISResult<IAvatar>());
        first.Setup(p => p.SaveAvatarAsync(It.IsAny<IAvatar>())).ReturnsAsync(() => AvatarNameClaim.Taken<IAvatar>(message));
        var dna = CreateDna(mode);
        var providers = new ProviderManager(null, dna) { IsAutoFailOverEnabled = true, IsAutoLoadBalanceEnabled = false, IsAutoReplicationEnabled = false };
        providers.RegisterProvider(first.Object);
        providers.RegisterProvider(second.Object);
        providers.SetAndReplaceAutoFailOverListForProviders(new[] { new NextGenSoftware.Utilities.EnumValue<ProviderType>(ProviderType.LocalFileOASIS), new NextGenSoftware.Utilities.EnumValue<ProviderType>(ProviderType.SQLLiteDBOASIS) });
        providers.SetAndActivateCurrentStorageProvider(first.Object);

        var registered = await new AvatarManager(first.Object, dna, providers).RegisterAsync("Mx", "Some", "One",
            "someone@example.com", "correct horse battery", "someone", AvatarType.User, OASISType.OASISAPIREST);

        Assert.True(registered.IsError);
        Assert.Null(registered.Result);
        Assert.Equal(OASISResultErrorCodes.AvatarNameTaken, registered.ErrorCode);
        Assert.Contains("already in use", registered.Message);
        Assert.DoesNotContain(second.Invocations, call => call.Method.Name.StartsWith("Save", StringComparison.Ordinal));
        Assert.DoesNotContain(first.Invocations, call => call.Method.Name.StartsWith("SaveAvatarDetail", StringComparison.Ordinal));
    }

    // With the claim on, only a save that keeps its names may fail over: another provider does not hold the claims.
    [Theory]
    [InlineData(HyperDriveModes.Legacy, true)]
    [InlineData(HyperDriveModes.Legacy, false)]
    [InlineData(HyperDriveModes.V2, true)]
    [InlineData(HyperDriveModes.V2, false)]
    public async Task DuringAnOutageOnlySavesThatKeepTheirNamesFailOver(string mode, bool renames)
    {
        var first = CreateActiveProvider(ProviderType.LocalFileOASIS, "first");
        var second = CreateActiveProvider(ProviderType.SQLLiteDBOASIS, "second");
        var id = Guid.NewGuid();
        Avatar Stored() => new Avatar { Id = id, Username = "someone", Email = "someone@example.com", Password = "x" };
        OASISResult<IAvatar> Down() => new OASISResult<IAvatar> { IsError = true, Message = "provider unavailable" };
        first.Setup(p => p.LoadAvatarAsync(id, 0)).ReturnsAsync(() => Down());
        first.Setup(p => p.SaveAvatarAsync(It.IsAny<IAvatar>())).ReturnsAsync(() => Down());
        second.Setup(p => p.LoadAvatarAsync(id, 0)).ReturnsAsync(() => new OASISResult<IAvatar>(Stored()));
        second.Setup(p => p.SaveAvatarAsync(It.IsAny<IAvatar>())).ReturnsAsync((IAvatar saved) => new OASISResult<IAvatar>(saved) { IsSaved = true });
        var dna = CreateDna(mode);
        dna.OASIS.Security ??= new SecuritySettings();
        dna.OASIS.Security.UniqueAvatarNames = true;
        var providers = new ProviderManager(null, dna) { IsAutoFailOverEnabled = true, IsAutoLoadBalanceEnabled = false, IsAutoReplicationEnabled = false };
        providers.RegisterProvider(first.Object);
        providers.RegisterProvider(second.Object);
        providers.SetAndReplaceAutoFailOverListForProviders(new[] { new NextGenSoftware.Utilities.EnumValue<ProviderType>(ProviderType.LocalFileOASIS), new NextGenSoftware.Utilities.EnumValue<ProviderType>(ProviderType.SQLLiteDBOASIS) });
        providers.SetAndActivateCurrentStorageProvider(first.Object);

        var avatar = Stored();
        if (renames) avatar.Username = "renamed";
        var saved = await new AvatarManager(first.Object, dna, providers).SaveAvatarAsync(avatar);

        if (renames)
        {
            Assert.Equal(OASISResultErrorCodes.AvatarSaveUnavailable, saved.ErrorCode);
            Assert.Contains("try again shortly", saved.Message);
            Assert.DoesNotContain(second.Invocations, call => call.Method.Name.StartsWith("SaveAvatar", StringComparison.Ordinal));
        }
        else
        {
            Assert.False(saved.IsError, saved.Message);
            Assert.Contains(second.Invocations, call => call.Method.Name == "SaveAvatarAsync");
        }
    }
}
