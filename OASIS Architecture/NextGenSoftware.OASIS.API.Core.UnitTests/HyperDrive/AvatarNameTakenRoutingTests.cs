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
}
