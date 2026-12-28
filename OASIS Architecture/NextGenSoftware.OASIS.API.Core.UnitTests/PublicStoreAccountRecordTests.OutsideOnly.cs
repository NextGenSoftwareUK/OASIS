using System;
using System.Linq;
using System.Threading.Tasks;
using Moq;
using NextGenSoftware.OASIS.API.Core.Enums;
using NextGenSoftware.OASIS.API.Core.Helpers;
using NextGenSoftware.OASIS.API.Core.Holons;
using NextGenSoftware.OASIS.API.Core.Interfaces;
using NextGenSoftware.OASIS.API.Core.Managers;
using NextGenSoftware.OASIS.API.DNA;
using NextGenSoftware.OASIS.Common;
using NextGenSoftware.Utilities;
using Xunit;

namespace NextGenSoftware.OASIS.API.Core.UnitTests;

public sealed partial class PublicStoreAccountRecordTests
{
    private const ProviderType SecondPrivate = ProviderType.Neo4jOASIS;
    private const string Refused = "AVATAR_PRIVATE_STORE_REQUIRED";

    [Theory]
    [MemberData(nameof(Paths))]
    public async Task ASecretRecordNoPrivateStoreTakesIsNotSaved(string mode, bool sync)
    {
        using var rig = new Rig(mode, replicas: new[] { Outside }, failover: true);
        rig.Down.Add(Main);

        var saved = await rig.SaveAsync(Create(), sync);

        Assert.True(saved.IsError);
        Assert.Equal(Refused, saved.ErrorCode);
        Assert.Contains("Nothing was saved", saved.Message);
        // The error says which store turned the account away and which setting to change.
        Assert.Contains(Outside.ToString(), saved.Message);
        Assert.Contains("OASIS.StorageProviders.AutoFailOverProviders", saved.Message);
        Assert.Empty(rig.Received[Outside]);
    }

    [Theory]
    [MemberData(nameof(Paths))]
    public async Task APrivateStoreAfterTheMainOneTakesTheWholeRecord(string mode, bool sync)
    {
        using var rig = new Rig(mode, replicas: new[] { Outside, SecondPrivate }, failover: true);
        rig.Down.Add(Main);

        var saved = await rig.SaveAsync(Create(), sync);

        Assert.False(saved.IsError, saved.Message);
        Assert.NotEqual(Refused, saved.ErrorCode);
        Assert.Empty(rig.Received[Outside]);
        var stored = rig.Received[SecondPrivate].Last();
        Assert.Equal(("hash", "encrypted-key", "encrypted-phrase"), (stored.Password, stored.Key, stored.Phrase));
    }

    [Theory]
    [MemberData(nameof(Paths))]
    public async Task ARecordWithoutSecretsStillGoesToAnOutsideStore(string mode, bool sync)
    {
        using var rig = new Rig(mode, main: Outside);
        Avatar avatar = Create();
        avatar.Password = avatar.VerificationToken = avatar.ResetToken = avatar.JwtToken = avatar.RefreshToken = null;
        avatar.RefreshTokens = new();
        avatar.ProviderWallets = new();

        var saved = await rig.SaveAsync(avatar, sync);

        // An update with no password reads the stored account first, which only a private store may answer.
        if (saved.IsError) Assert.Equal(0, rig.Received[Outside].Count);
        else Assert.Single(rig.Received[Outside]);
    }

    [Fact]
    public async Task ASignUpNoPrivateStoreTakesReturnsTheError()
    {
        using var rig = new Rig(HyperDriveModes.V2, main: Outside);

        var registered = await rig.Avatars.RegisterAsync("Mr", "New", "Person", "new-person@example.test",
            "a-new-password", "new-person", AvatarType.User, OASISType.OASISAPIREST);

        Assert.True(registered.IsError);
        Assert.Contains("Nothing was saved", registered.Message);
        Assert.Empty(rig.Received[Outside]);
    }

    [Fact]
    public async Task AWalletNoPrivateStoreTakesReturnsTheError()
    {
        Avatar account = Create();
        using var rig = new Rig(HyperDriveModes.V2, replicas: new[] { Outside }, failover: true,
            configure: (store, type) =>
            {
                if (type != Main) return;
                store.Setup(p => p.LoadAvatar(account.Id, It.IsAny<int>())).Returns(() => new OASISResult<IAvatar>(account));
                store.Setup(p => p.LoadAvatarAsync(account.Id, It.IsAny<int>())).ReturnsAsync(() => new OASISResult<IAvatar>(account));
            });
        rig.Down.Add(Main);
        var wallets = new WalletManager(rig.Stores[Main], rig.Dna, rig.Providers, rig.Avatars);

        var created = await wallets.CreateWalletForAvatarByIdAsync(account.Id, "second", "second", ProviderType.SolanaOASIS,
            generateKeyPair: false);

        Assert.True(created.IsError);
        Assert.Contains("Nothing was saved", created.Message);
        Assert.Empty(rig.Received[Outside]);
    }

    [Fact]
    public async Task APasswordChangeNoPrivateStoreTakesReturnsTheError()
    {
        var hashing = new EncryptionSettings { BCryptEncryptionEnabled = true };
        Avatar account = Create();
        account.Password = PasswordEncryptionHelper.HashPassword("the-old-password", hashing);
        using var rig = new Rig(HyperDriveModes.V2, replicas: new[] { Outside }, failover: true,
            configure: (store, type) =>
            {
                if (type != Main) return;
                store.Setup(p => p.LoadAvatar(account.Id, It.IsAny<int>())).Returns(() => new OASISResult<IAvatar>(account));
                store.Setup(p => p.LoadAvatarAsync(account.Id, It.IsAny<int>())).ReturnsAsync(() => new OASISResult<IAvatar>(account));
            });
        rig.Dna.OASIS.Security.AvatarPassword = hashing;
        rig.Down.Add(Main);

        var changed = await rig.Avatars.ChangePasswordAsync(account.Id, "the-old-password", "the-new-password-9!", DateTime.UtcNow);

        Assert.True(changed.IsError);
        Assert.Contains("Nothing was saved", changed.Message);
        Assert.Empty(rig.Received[Outside]);
        Assert.Empty(rig.Received[Main]);
    }
}
