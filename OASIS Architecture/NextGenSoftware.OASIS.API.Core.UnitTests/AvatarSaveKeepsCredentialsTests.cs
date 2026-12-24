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
using WalletMap = System.Collections.Generic.Dictionary<NextGenSoftware.OASIS.API.Core.Enums.ProviderType, System.Collections.Generic.List<NextGenSoftware.OASIS.API.Core.Interfaces.IProviderWallet>>;

namespace NextGenSoftware.OASIS.API.Core.UnitTests;

/// <summary>Rules for saving an avatar that came without its secrets, in both HyperDrive modes. The same rules are checked against a real
/// database in HyperDrive.IntegrationTests/AvatarSaveKeepsCredentialsTests.</summary>
public sealed class AvatarSaveKeepsCredentialsTests
{
    private const ProviderType Chain = ProviderType.TRONOASIS;

    public static TheoryData<bool, string> SyncAndAsync => new()
    {
        { true, HyperDriveModes.V2 }, { false, HyperDriveModes.V2 }, { true, HyperDriveModes.Legacy }, { false, HyperDriveModes.Legacy }
    };

    [Theory]
    [MemberData(nameof(SyncAndAsync))]
    public async Task TheSessionAvatarKeepsEverySecretHoweverOftenItIsHidden(bool sync, string mode)
    {
        var rig = new Rig(mode);
        Avatar stored = rig.Seed();
        IAvatar session = rig.Avatars.HideAuthDetails(rig.Avatars.HideAuthDetails(Rig.Copy(stored), true, true, true, true), hideVerificationToken: false, hideRefreshTokens: false);
        session.FirstName = "Renamed";

        var saved = await rig.SaveAsync(session, sync);

        Assert.False(saved.IsError, saved.Message);
        IAvatar now = rig.Stored[stored.Id];
        Assert.Equal("Renamed", now.FirstName);
        AssertSameSecrets(stored, now);
        Assert.Null(session.ProviderWallets[Chain].Single().PrivateKey);
        Assert.Null(session.VerificationToken);
    }

    [Theory]
    [MemberData(nameof(SyncAndAsync))]
    public async Task SavingWalletsWithoutTheirKeysKeepsTheStoredKeys(bool sync, string mode)
    {
        var rig = new Rig(mode);
        Avatar stored = rig.Seed();
        WalletMap withoutKeys = rig.Avatars.HideAuthDetails(Rig.Copy(stored)).ProviderWallets;
        withoutKeys[Chain].Single().Name = "renamed";

        var saved = sync
            ? rig.Wallets.SaveProviderWalletsForAvatarById(stored.Id, withoutKeys)
            : await rig.Wallets.SaveProviderWalletsForAvatarByIdAsync(stored.Id, withoutKeys);

        Assert.False(saved.IsError, saved.Message);
        Assert.Equal("renamed", rig.Stored[stored.Id].ProviderWallets[Chain].Single().Name);
        AssertSameSecrets(stored, rig.Stored[stored.Id]);
    }

    [Theory]
    [MemberData(nameof(SyncAndAsync))]
    public async Task ATokenThatWasShownAndThenClearedStaysCleared(bool sync, string mode)
    {
        var rig = new Rig(mode);
        Avatar stored = rig.Seed();
        IAvatar registered = rig.Avatars.HideAuthDetails(Rig.Copy(stored), hideVerificationToken: false);
        registered.Verified = DateTime.UtcNow;
        registered.VerificationToken = null;

        var saved = await rig.SaveAsync(registered, sync);

        Assert.False(saved.IsError, saved.Message);
        Assert.Null(rig.Stored[stored.Id].VerificationToken);
        Assert.Equal(stored.ProviderWallets[Chain].Single().PrivateKey, rig.Stored[stored.Id].ProviderWallets[Chain].Single().PrivateKey);
    }

    [Theory]
    [MemberData(nameof(SyncAndAsync))]
    public async Task ASaveThatCouldBlankAKeyIsRefusedWhenTheStoredAvatarCannotBeRead(bool sync, string mode)
    {
        var rig = new Rig(mode);
        Avatar stored = rig.Seed();
        IAvatar withoutKey = Rig.Copy(stored);
        withoutKey.ProviderWallets[Chain].Single().PrivateKey = null;
        rig.Unreadable = true;

        var saved = await rig.SaveAsync(withoutKey, sync);

        Assert.True(saved.IsError);
        Assert.Equal(0, rig.Saves);
        AssertSameSecrets(stored, rig.Stored[stored.Id]);
    }

    [Theory]
    [MemberData(nameof(SyncAndAsync))]
    public async Task ANewAvatarWithAWatchOnlyWalletIsSaved(bool sync, string mode)
    {
        var rig = new Rig(mode);
        Avatar avatar = Rig.Create();
        avatar.ProviderWallets[Chain].Single().PrivateKey = null;

        var saved = await rig.SaveAsync(avatar, sync);

        Assert.False(saved.IsError, saved.Message);
        Assert.True(string.IsNullOrEmpty(rig.Stored[avatar.Id].ProviderWallets[Chain].Single().PrivateKey));
    }

    [Theory]
    [MemberData(nameof(SyncAndAsync))]
    public async Task AnAvatarWithAllItsSecretsReadsTheStoredOneOnlyForItsResetState(bool sync, string mode)
    {
        var rig = new Rig(mode);
        Avatar stored = rig.Seed();
        IAvatar full = Rig.Copy(stored);
        full.ProviderWallets[Chain].Single().PrivateKey = "a-new-encrypted-key";

        var saved = await rig.SaveAsync(full, sync);

        Assert.False(saved.IsError, saved.Message);
        // One read: every ordinary save takes the pending password reset from the stored avatar.
        Assert.Equal(1, rig.Loads);
        Assert.Equal("a-new-encrypted-key", rig.Stored[stored.Id].ProviderWallets[Chain].Single().PrivateKey);
    }

    [Theory]
    [MemberData(nameof(SyncAndAsync))]
    public async Task AnEmailChangeFromASessionCopyEndsThePendingPasswordReset(bool sync, string mode)
    {
        var rig = new Rig(mode);
        Avatar stored = rig.Seed();
        IAvatar session = rig.Avatars.HideAuthDetails(Rig.Copy(stored), hideVerificationToken: false, hideRefreshTokens: false);
        session.Email = "moved." + session.Email;

        var saved = await rig.SaveAsync(session, sync);

        Assert.False(saved.IsError, saved.Message);
        Assert.Null(rig.Stored[stored.Id].ResetToken);
        Assert.Null(rig.Stored[stored.Id].ResetTokenExpires);
    }

    // The stored reset fields are written back with the save; the caller, who was not given them, does not get them.
    [Theory]
    [MemberData(nameof(SyncAndAsync))]
    public async Task ASaveFromASessionCopyKeepsThePendingResetAndDoesNotHandItToTheCaller(bool sync, string mode)
    {
        var rig = new Rig(mode);
        Avatar stored = rig.Seed();
        IAvatar session = rig.Avatars.HideAuthDetails(Rig.Copy(stored), hideVerificationToken: false, hideRefreshTokens: false);
        session.FirstName = "Renamed";

        var saved = await rig.SaveAsync(session, sync);

        Assert.False(saved.IsError, saved.Message);
        Assert.Equal(stored.ResetToken, rig.Stored[stored.Id].ResetToken);
        Assert.Equal(stored.ResetTokenExpires, rig.Stored[stored.Id].ResetTokenExpires);
        Assert.Null(session.ResetToken);
        Assert.Null(session.ResetTokenExpires);
    }

    private static void AssertSameSecrets(IAvatar expected, IAvatar actual)
    {
        IProviderWallet before = expected.ProviderWallets[Chain].Single(), now = Assert.Single(actual.ProviderWallets[Chain]);
        Assert.Equal(before.PrivateKey, now.PrivateKey);
        Assert.Equal(before.SecretRecoveryPhrase, now.SecretRecoveryPhrase);
        Assert.Equal(before.WalletAddress, now.WalletAddress);
        Assert.Equal(expected.Password, actual.Password);
        Assert.Equal(expected.VerificationToken, actual.VerificationToken);
        Assert.Equal(expected.ResetToken, actual.ResetToken);
        Assert.Equal(expected.ResetTokenExpires, actual.ResetTokenExpires);
        Assert.Equal(expected.RefreshToken, actual.RefreshToken);
        Assert.Equal(Assert.Single(expected.RefreshTokens).Token, Assert.Single(actual.RefreshTokens).Token);
    }

    /// <summary>A database that is not a local store, as MongoDB is on the servers: wallets are part of the avatar record.</summary>
    private sealed class Rig
    {
        public readonly Dictionary<Guid, IAvatar> Stored = new();
        public readonly AvatarManager Avatars;
        public readonly WalletManager Wallets;
        public bool Unreadable;
        public int Loads, Saves;

        public Rig(string mode)
        {
            var store = new Mock<IOASISStorageProvider>();
            store.As<IPrivateAccountStore>();
            store.SetupAllProperties();
            store.Object.ProviderType = new EnumValue<ProviderType>(ProviderType.MongoDBOASIS);
            store.Object.ProviderCategory = new EnumValue<ProviderCategory>(ProviderCategory.StorageAndNetwork);
            store.Object.ProviderName = "avatar-save-secrets";
            store.Object.IsProviderActivated = true;
            store.Setup(p => p.ActivateProvider()).Returns(new OASISResult<bool>(true));
            store.Setup(p => p.ActivateProviderAsync()).ReturnsAsync(new OASISResult<bool>(true));
            store.Setup(p => p.LoadAvatar(It.IsAny<Guid>(), It.IsAny<int>())).Returns((Guid id, int _) => Load(id));
            store.Setup(p => p.LoadAvatarAsync(It.IsAny<Guid>(), It.IsAny<int>())).ReturnsAsync((Guid id, int _) => Load(id));
            store.Setup(p => p.SaveAvatar(It.IsAny<IAvatar>())).Returns((IAvatar avatar) => Save(avatar));
            store.Setup(p => p.SaveAvatarAsync(It.IsAny<IAvatar>())).ReturnsAsync((IAvatar avatar) => Save(avatar));
            var dna = new OASISDNA { OASIS = new NextGenSoftware.OASIS.API.DNA.OASIS
            {
                HyperDriveMode = mode,
                StorageProviders = new StorageProviderSettings { LogSwitchingProviders = false },
                Security = new SecuritySettings()
            } };
            var providers = new ProviderManager(null, dna) { IsAutoFailOverEnabled = false, IsAutoLoadBalanceEnabled = false, IsAutoReplicationEnabled = false };
            providers.RegisterProvider(store.Object);
            Assert.False(providers.SetAndActivateCurrentStorageProvider(store.Object).IsError);
            Avatars = new AvatarManager(store.Object, dna, providers);
            Wallets = new WalletManager(store.Object, dna, providers, Avatars);
        }

        public static Avatar Create()
        {
            var id = Guid.NewGuid();
            return new Avatar
            {
                Id = id, Username = "owner-" + id.ToString("N"), Email = id.ToString("N") + "@example.test", IsActive = true, CreatedDate = DateTime.UtcNow, Version = 1,
                VersionId = Guid.NewGuid(), AvatarType = new EnumValue<AvatarType>(AvatarType.User), Password = PasswordHash, VerificationToken = "verify-" + id.ToString("N"),
                ResetToken = "reset-" + id.ToString("N"), ResetTokenExpires = DateTime.UtcNow.AddHours(1), RefreshToken = "refresh-" + id.ToString("N"),
                RefreshTokens = new() { new RefreshToken { Token = "refresh-" + id.ToString("N"), Created = DateTime.UtcNow, Expires = DateTime.UtcNow.AddDays(7) } },
                ProviderWallets = new() { [Chain] = new() { new ProviderWallet
                {
                    WalletId = Guid.NewGuid(), AvatarId = id, ProviderType = Chain, WalletAddress = "address", PublicKey = "public-key", PrivateKey = "encrypted-key",
                    SecretRecoveryPhrase = "encrypted-phrase", IsDefaultWallet = true
                } } }
            };
        }

        public Avatar Seed()
        {
            Avatar avatar = Create();
            Stored[avatar.Id] = Copy(avatar);
            return avatar;
        }

        public Task<OASISResult<IAvatar>> SaveAsync(IAvatar avatar, bool sync)
            => sync ? Task.FromResult(Avatars.SaveAvatar(avatar)) : Avatars.SaveAvatarAsync(avatar);

        // A database hands out its own objects every time, so nothing here is shared with what is stored.
        public static IAvatar Copy(IAvatar avatar) => AvatarAuthResponse.DetachForProfile(avatar);

        private static readonly string PasswordHash = BCrypt.Net.BCrypt.HashPassword("correct horse battery", 4);

        private OASISResult<IAvatar> Load(Guid id)
        {
            Loads++;
            if (Unreadable)
                return new OASISResult<IAvatar> { IsError = true, ErrorCount = 1, Message = "the store cannot be read" };
            return Stored.TryGetValue(id, out IAvatar? avatar)
                ? new OASISResult<IAvatar>(Copy(avatar)) { IsLoaded = true }
                : new OASISResult<IAvatar> { IsError = true, ErrorCount = 1, ErrorCode = OASISResultErrorCodes.RecordNotFound, Message = "not found" };
        }

        private OASISResult<IAvatar> Save(IAvatar avatar)
        {
            Saves++;
            Stored[avatar.Id] = Copy(avatar);
            return new OASISResult<IAvatar>(avatar) { IsSaved = true };
        }
    }
}
