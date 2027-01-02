using Moq;
using NextGenSoftware.OASIS.API.Core.Enums;
using NextGenSoftware.OASIS.API.Core.Helpers;
using NextGenSoftware.OASIS.API.Core.Holons;
using NextGenSoftware.OASIS.API.Core.Interfaces;
using NextGenSoftware.OASIS.API.Core.Managers;
using NextGenSoftware.OASIS.API.Core.Objects;
using NextGenSoftware.OASIS.API.DNA;
using NextGenSoftware.OASIS.Common;
using NextGenSoftware.Utilities;

namespace NextGenSoftware.OASIS.API.Core.UnitTests;

/// <summary>Saving an account keeps every refresh token that still works, whatever the retention setting says.</summary>
public sealed class AvatarSaveKeepsWorkingRefreshTokensTests
{
    public static TheoryData<string, bool> Paths => new()
    {
        { HyperDriveModes.V2, true }, { HyperDriveModes.V2, false }, { HyperDriveModes.Legacy, true }, { HyperDriveModes.Legacy, false }
    };

    [Theory]
    [MemberData(nameof(Paths))]
    public async Task ASaveRemovesOnlySpentTokensPastRetention(string mode, bool sync)
    {
        IAvatar? stored = null;
        var store = new Mock<IOASISStorageProvider>();
        store.As<IPrivateAccountStore>();
        store.SetupAllProperties();
        store.Object.ProviderType = new EnumValue<ProviderType>(ProviderType.MongoDBOASIS);
        store.Object.ProviderCategory = new EnumValue<ProviderCategory>(ProviderCategory.StorageAndNetwork);
        store.Object.ProviderName = "avatar-save-tokens";
        store.Object.IsProviderActivated = true;
        OASISResult<IAvatar> Load() => stored == null
            ? new OASISResult<IAvatar> { IsError = true, ErrorCount = 1, ErrorCode = OASISResultErrorCodes.RecordNotFound, Message = "not found" }
            : new OASISResult<IAvatar>(stored) { IsLoaded = true };
        OASISResult<IAvatar> Save(IAvatar avatar)
        {
            stored = avatar;
            return new OASISResult<IAvatar>(avatar) { IsSaved = true };
        }
        var noDetail = new OASISResult<IAvatarDetail> { IsError = true, ErrorCount = 1, Message = "not found" };
        store.Setup(p => p.ActivateProvider()).Returns(new OASISResult<bool>(true));
        store.Setup(p => p.ActivateProviderAsync()).ReturnsAsync(new OASISResult<bool>(true));
        store.Setup(p => p.LoadAvatar(It.IsAny<Guid>(), It.IsAny<int>())).Returns(() => Load());
        store.Setup(p => p.LoadAvatarAsync(It.IsAny<Guid>(), It.IsAny<int>())).ReturnsAsync(() => Load());
        store.Setup(p => p.LoadAvatarDetail(It.IsAny<Guid>(), It.IsAny<int>())).Returns(noDetail);
        store.Setup(p => p.LoadAvatarDetailAsync(It.IsAny<Guid>(), It.IsAny<int>())).ReturnsAsync(noDetail);
        store.Setup(p => p.SaveAvatar(It.IsAny<IAvatar>())).Returns((IAvatar avatar) => Save(avatar));
        store.Setup(p => p.SaveAvatarAsync(It.IsAny<IAvatar>())).ReturnsAsync((IAvatar avatar) => Save(avatar));
        var dna = new OASISDNA { OASIS = new NextGenSoftware.OASIS.API.DNA.OASIS
        {
            HyperDriveMode = mode,
            StorageProviders = new StorageProviderSettings { LogSwitchingProviders = false },
            Security = new SecuritySettings { RemoveOldRefreshTokensAfterXDays = 0 }
        } };
        var providers = new ProviderManager(null, dna) { IsAutoFailOverEnabled = false, IsAutoLoadBalanceEnabled = false, IsAutoReplicationEnabled = false };
        providers.RegisterProvider(store.Object);
        Assert.False(providers.SetAndActivateCurrentStorageProvider(store.Object).IsError);
        var avatars = new AvatarManager(store.Object, dna, providers);

        var id = Guid.NewGuid();
        DateTime now = DateTime.UtcNow;
        var account = new Avatar
        {
            Id = id, Username = "owner-" + id.ToString("N"), Email = id.ToString("N") + "@example.test", IsActive = true, CreatedDate = now, Version = 1,
            VersionId = Guid.NewGuid(), AvatarType = new EnumValue<AvatarType>(AvatarType.User), Password = BCrypt.Net.BCrypt.HashPassword("made up", 4),
            RefreshTokens = new()
            {
                new RefreshToken { Token = "current", Created = now.AddDays(-2), Expires = now.AddDays(1) },
                new RefreshToken { Token = "working-old", Created = now.AddDays(-30), Expires = now.AddDays(1) },
                new RefreshToken { Token = "spent-recent", Created = now.AddDays(-2), Expires = now.AddDays(-1) },
                new RefreshToken { Token = "spent-old", Created = now.AddDays(-30), Expires = now.AddDays(-20) }
            }
        };

        var saved = sync ? avatars.SaveAvatar(account) : await avatars.SaveAvatarAsync(account);

        Assert.False(saved.IsError, saved.Message);
        Assert.Equal(new[] { "current", "spent-recent", "working-old" },
            stored!.RefreshTokens.Select(t => t.Token).OrderBy(t => t, StringComparer.Ordinal));
    }
}
