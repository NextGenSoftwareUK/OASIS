using FluentAssertions;
using MongoDB.Driver;
using NextGenSoftware.OASIS.API.Core.Enums;
using NextGenSoftware.OASIS.API.Core.Helpers;
using NextGenSoftware.OASIS.API.Core.Holons;
using NextGenSoftware.OASIS.API.Core.Interfaces;
using NextGenSoftware.OASIS.API.Core.Managers;
using NextGenSoftware.OASIS.API.Core.Objects;
using NextGenSoftware.OASIS.API.DNA;
using NextGenSoftware.OASIS.Common;
using NextGenSoftware.OASIS.API.Providers.MongoDBOASIS;
using NextGenSoftware.OASIS.API.Providers.SQLLiteDBOASIS;
using NextGenSoftware.OASIS.API.Providers.TRONOASIS;
using NextGenSoftware.Utilities;
using BindingFlags = System.Reflection.BindingFlags;
using RandomNumberGenerator = System.Security.Cryptography.RandomNumberGenerator;
using WalletMap = System.Collections.Generic.Dictionary<NextGenSoftware.OASIS.API.Core.Enums.ProviderType, System.Collections.Generic.List<NextGenSoftware.OASIS.API.Core.Interfaces.IProviderWallet>>;
using Xunit;

namespace NextGenSoftware.OASIS.API.Core.HyperDrive.IntegrationTests;

/// <summary>
/// An avatar is normally loaded with its secrets hidden. Saving such a copy in HyperDrive V2 must keep the secrets that are
/// stored. Every check here reads the avatar back from a real database, new for each test. Wallet keys are made by the TRON
/// provider, which generates them locally; it is registered but never activated, so nothing contacts a chain.
/// </summary>
public abstract class AvatarSaveKeepsCredentials
{
    private const ProviderType Chain = ProviderType.TRONOASIS;

    public static TheoryData<bool> SyncAndAsync => new() { true, false };

    [Theory]
    [MemberData(nameof(SyncAndAsync))]
    public Task SavingAvatarDataKeepsTheSecrets(bool sync) => WithStoreAsync(async rig =>
    {
        (IAvatar before, IProviderWallet wallet) = await rig.SeedAvatarWithWalletAsync();

        var saved = sync ? rig.Avatars.SaveData("colour", "green", before.Id) : await rig.Avatars.SaveDataAsync("colour", "green", before.Id);

        saved.IsError.Should().BeFalse(saved.Message);
        IAvatar stored = await rig.StoredAvatarAsync(before.Id);
        stored.MetaData["colour"].ToString().Should().Be("green");
        ShouldHaveTheSecretsOf(before, wallet, stored);
    });

    // Voice enrolment and HerzID save the avatar of the session or one loaded with the defaults; both have the secrets hidden.
    [Theory]
    [MemberData(nameof(SyncAndAsync))]
    public Task SavingAnAvatarWhoseSecretsWereHiddenKeepsThem(bool sync) => WithStoreAsync(async rig =>
    {
        (IAvatar before, IProviderWallet wallet) = await rig.SeedAvatarWithWalletAsync();
        IAvatar hidden = (await rig.Avatars.LoadAvatarAsync(before.Id)).Result;
        hidden.ProviderWallets[Chain].Single().PrivateKey.Should().BeNull();
        hidden.FirstName = "Renamed";

        var saved = sync ? hidden.Save() : await hidden.SaveAsync();

        saved.IsError.Should().BeFalse(saved.Message);
        IAvatar stored = await rig.StoredAvatarAsync(before.Id);
        stored.FirstName.Should().Be("Renamed");
        ShouldHaveTheSecretsOf(before, wallet, stored);

        // Neither the caller's copy nor the reply is given what was hidden from it.
        foreach (IAvatar shown in new[] { hidden, saved.Result })
        {
            shown.ProviderWallets[Chain].Single().PrivateKey.Should().BeNull();
            shown.ProviderWallets[Chain].Single().SecretRecoveryPhrase.Should().BeNull();
            shown.VerificationToken.Should().BeNull();
            shown.ResetToken.Should().BeNull();
            shown.RefreshTokens.Should().BeNullOrEmpty();
            shown.RefreshToken.Should().BeNull();
        }
    });

    [Theory]
    [MemberData(nameof(SyncAndAsync))]
    public Task ARemovedWalletIsNotBroughtBack(bool sync) => WithStoreAsync(async rig =>
    {
        (IAvatar before, IProviderWallet wallet) = await rig.SeedAvatarWithWalletAsync();
        IProviderWallet removed = await rig.CreateWalletAsync(before.Id, isDefault: false);
        IAvatar hidden = (await rig.Avatars.LoadAvatarAsync(before.Id)).Result;
        hidden.ProviderWallets[Chain].RemoveAll(x => x.WalletId == removed.WalletId).Should().Be(1);

        var saved = sync ? rig.Avatars.SaveAvatar(hidden) : await rig.Avatars.SaveAvatarAsync(hidden);

        saved.IsError.Should().BeFalse(saved.Message);
        ShouldHaveTheSecretsOf(before, wallet, await rig.StoredAvatarAsync(before.Id));
    });

    [Theory]
    [MemberData(nameof(SyncAndAsync))]
    public Task TokensClearedOnAnAvatarLoadedWithThemStayCleared(bool sync) => WithStoreAsync(async rig =>
    {
        (IAvatar before, IProviderWallet wallet) = await rig.SeedAvatarWithWalletAsync();
        IAvatar full = (await rig.Avatars.LoadAvatarAsync(before.Id, false, false)).Result;
        full.VerificationToken = null;
        full.ResetToken = null;
        full.ResetTokenExpires = null;
        full.RefreshToken = null;
        full.RefreshTokens.Clear();

        var saved = sync ? rig.Avatars.SaveAvatar(full) : await rig.Avatars.SaveAvatarAsync(full);

        saved.IsError.Should().BeFalse(saved.Message);
        IAvatar stored = await rig.StoredAvatarAsync(before.Id);
        stored.VerificationToken.Should().BeNull();
        // A pending password reset is not ended by an ordinary save: only the reset flow, or a new email or password, ends it.
        stored.ResetToken.Should().Be(before.ResetToken);
        stored.ResetTokenExpires.Should().BeCloseTo(before.ResetTokenExpires!.Value, TimeSpan.FromSeconds(1));
        stored.RefreshToken.Should().BeNull();
        stored.RefreshTokens.Should().BeNullOrEmpty();
        stored.ProviderWallets[Chain].Single().PrivateKey.Should().Be(wallet.PrivateKey);
    });

    [Theory]
    [MemberData(nameof(SyncAndAsync))]
    public Task AResetTokenWorksOnceAndLeavesNothingPending(bool sync) => WithStoreAsync(async rig =>
    {
        (IAvatar before, IProviderWallet wallet) = await rig.SeedAvatarWithWalletAsync();
        string token = await rig.StartPasswordResetAsync(before.Id);
        Task<OASISResult<string>> Reset(string password) => sync
            ? Task.FromResult(rig.Avatars.ResetPassword(token, "", password))
            : rig.Avatars.ResetPasswordAsync(token, "", password);

        var first = await Reset("a-brand-new-password");
        var second = await Reset("another-password-again");

        first.IsError.Should().BeFalse(first.Message);
        second.IsError.Should().BeTrue("a reset token works once");
        IAvatar stored = await rig.StoredAvatarAsync(before.Id);
        stored.ResetToken.Should().BeNull();
        stored.ResetTokenExpires.Should().BeNull();
        PasswordEncryptionHelper.VerifyPassword("a-brand-new-password", stored.Password, rig.Avatars.OASISDNA.OASIS.Security.AvatarPassword).Should().BeTrue();
        // The reset ends earlier sessions; keeping hidden fields must not bring a live refresh token back.
        (stored.RefreshTokens ?? new List<RefreshToken>()).Should().OnlyContain(x => x.Revoked != null);
        (stored.ProviderWallets[Chain].Single().PrivateKey == wallet.PrivateKey).Should().BeTrue("the stored private key must be kept");
    });

    // The only saves that end a pending reset on purpose: the reset flow above, and a save with a new email or password.
    [Theory]
    [InlineData("email", true)]
    [InlineData("email", false)]
    [InlineData("password", true)]
    [InlineData("password", false)]
    public Task ANewEmailOrPasswordOnACopyWithHiddenFieldsEndsThePendingReset(string change, bool sync) => WithStoreAsync(async rig =>
    {
        (IAvatar before, _) = await rig.SeedAvatarWithWalletAsync();
        string token = await rig.StartPasswordResetAsync(before.Id);
        IAvatar hidden = (await rig.Avatars.LoadAvatarAsync(before.Id)).Result;
        if (change == "email") hidden.Email = "moved." + hidden.Email;
        else hidden.Password = "a-brand-new-password";

        var saved = sync ? rig.Avatars.SaveAvatar(hidden) : await rig.Avatars.SaveAvatarAsync(hidden);

        saved.IsError.Should().BeFalse(saved.Message);
        IAvatar stored = await rig.StoredAvatarAsync(before.Id);
        stored.ResetToken.Should().BeNull();
        stored.ResetTokenExpires.Should().BeNull();
        (await rig.Avatars.ResetPasswordAsync(token, "", "another-password-again")).IsError.Should().BeTrue();
    });

    [Fact]
    public Task ChangingThePasswordEndsThePendingReset() => WithStoreAsync(async rig =>
    {
        (IAvatar before, _) = await rig.SeedAvatarWithWalletAsync();
        await rig.StartPasswordResetAsync(before.Id);

        var changed = await rig.Avatars.ChangePasswordAsync(before.Id, before.Id.ToString("N"), "a-brand-new-password", DateTime.UtcNow);

        changed.IsError.Should().BeFalse(changed.Message);
        IAvatar stored = await rig.StoredAvatarAsync(before.Id);
        stored.ResetToken.Should().BeNull();
        stored.ResetTokenExpires.Should().BeNull();
    });

    private static void ShouldHaveTheSecretsOf(IAvatar before, IProviderWallet wallet, IAvatar stored)
    {
        IProviderWallet storedWallet = stored.ProviderWallets[Chain].Should().ContainSingle().Subject;
        storedWallet.WalletId.Should().Be(wallet.WalletId);
        storedWallet.WalletAddress.Should().Be(wallet.WalletAddress);
        // Compared as true or false, so that a failure never prints a key.
        (storedWallet.PrivateKey == wallet.PrivateKey).Should().BeTrue("the stored private key must be kept");
        (storedWallet.SecretRecoveryPhrase == wallet.SecretRecoveryPhrase).Should().BeTrue("the stored recovery phrase must be kept");
        (stored.Password == before.Password).Should().BeTrue("the stored password hash must be kept");
        stored.VerificationToken.Should().Be(before.VerificationToken);
        stored.ResetToken.Should().Be(before.ResetToken);
        stored.ResetTokenExpires.Should().BeCloseTo(before.ResetTokenExpires!.Value, TimeSpan.FromSeconds(1));
        stored.RefreshToken.Should().Be(before.RefreshToken);
        stored.RefreshTokens.Should().ContainSingle().Which.Token.Should().Be(before.RefreshTokens.Single().Token);
    }

    /// <summary>Runs <paramref name="verify"/> on an activated provider with an empty database, and removes the database afterwards.</summary>
    protected abstract Task WithDatabaseAsync(Func<IOASISStorageProvider, Task> verify);

    private Task WithStoreAsync(Func<Rig, Task> verify) => WithDatabaseAsync(async provider =>
    {
        // An avatar saves itself through AvatarManager.Instance, so that has to be the manager of this test's database.
        var instance = typeof(AvatarManager).GetField("_instance", BindingFlags.NonPublic | BindingFlags.Static)!;
        object? previous = instance.GetValue(null);

        try
        {
            var dna = new OASISDNA { OASIS = new NextGenSoftware.OASIS.API.DNA.OASIS
            {
                HyperDriveMode = HyperDriveModes.V2,
                StorageProviders = new StorageProviderSettings { LogSwitchingProviders = false },
                Email = new EmailSettings { DisableAllEmails = true },
                Security = new SecuritySettings
                {
                    HideVerificationToken = true,
                    HideRefreshTokens = true,
                    AvatarPassword = new EncryptionSettings { BCryptEncryptionEnabled = true },
                    OASISProviderPrivateKeys = new EncryptionSettings { Rijndael256EncryptionEnabled = true, Rijndael256Key = Convert.ToHexString(RandomNumberGenerator.GetBytes(16)) }
                }
            } };
            var runtime = new ProviderManager(null, dna) { IsAutoFailOverEnabled = false, IsAutoLoadBalanceEnabled = false, IsAutoReplicationEnabled = false };
            runtime.RegisterProvider(provider);
            runtime.RegisterProvider(new TRONOASIS("http://127.0.0.1:9", "nile", "0xcd8690dc"));
            runtime.SetAndActivateCurrentStorageProvider(provider).IsError.Should().BeFalse();
            var avatars = new AvatarManager(provider, dna, runtime);
            instance.SetValue(null, avatars);
            await verify(new Rig(provider, avatars, new WalletManager(provider, dna, runtime, avatars)));
        }
        finally
        {
            instance.SetValue(null, previous);
        }
    });

    private sealed record Rig(IOASISStorageProvider Provider, AvatarManager Avatars, WalletManager Wallets)
    {
        /// <summary>An avatar as the database holds it, with one wallet OASIS made and every secret that a reply hides.</summary>
        public async Task<(IAvatar Avatar, IProviderWallet Wallet)> SeedAvatarWithWalletAsync()
        {
            var id = Guid.NewGuid();
            var token = new RefreshToken { Token = "refresh-" + id.ToString("N"), Created = DateTime.UtcNow, Expires = DateTime.UtcNow.AddDays(7), CreatedByIp = "127.0.0.1" };
            var seeded = await Provider.SaveAvatarAsync(new Avatar
            {
                Id = id, Username = "owner-" + id.ToString("N"), Email = id.ToString("N") + "@example.test", IsActive = true, CreatedDate = DateTime.UtcNow,
                Version = 1, VersionId = Guid.NewGuid(), AvatarType = new EnumValue<AvatarType>(AvatarType.User), ProviderWallets = new WalletMap(),
                Password = BCrypt.Net.BCrypt.HashPassword(id.ToString("N"), 4), VerificationToken = "verify-" + id.ToString("N"),
                ResetToken = "reset-" + id.ToString("N"), ResetTokenExpires = DateTime.UtcNow.AddHours(1),
                RefreshToken = token.Token, RefreshTokens = new List<RefreshToken> { token }
            });
            seeded.IsError.Should().BeFalse(seeded.Message);
            IProviderWallet created = await CreateWalletAsync(id, isDefault: true);
            IAvatar stored = await StoredAvatarAsync(id);
            IProviderWallet wallet = stored.ProviderWallets[Chain].Single();
            wallet.WalletId.Should().Be(created.WalletId);
            wallet.PrivateKey.Should().NotBeNullOrWhiteSpace("the test needs a wallet whose key is stored");
            wallet.SecretRecoveryPhrase = "encrypted-recovery-phrase";
            (await Provider.SaveAvatarAsync(stored)).IsError.Should().BeFalse();
            stored = await StoredAvatarAsync(id);
            return (stored, stored.ProviderWallets[Chain].Single());
        }

        /// <summary>Stores a pending reset as the forgot-password flow does (the hash of the emailed token) and returns the token.</summary>
        public async Task<string> StartPasswordResetAsync(Guid avatarId)
        {
            string token = Convert.ToHexString(RandomNumberGenerator.GetBytes(32));
            IAvatar stored = await StoredAvatarAsync(avatarId);
            stored.ResetToken = PasswordResetTokenHash.Of(token);
            stored.ResetTokenExpires = DateTime.UtcNow.AddHours(1);
            (await Provider.SaveAvatarAsync(stored)).IsError.Should().BeFalse();
            return token;
        }

        public async Task<IProviderWallet> CreateWalletAsync(Guid avatarId, bool isDefault)
        {
            var created = await Wallets.CreateWalletForAvatarByIdAsync(avatarId, "new", "", Chain, isDefaultWallet: isDefault);
            created.IsError.Should().BeFalse(created.Message);

            // SQLite keeps the wallets of its local wallet store in a table of their own. A network store has them only in the avatar
            // record, which is what an avatar save writes, so the new wallet is put there with the key that was stored for it.
            if (Provider is IOASISLocalStorageProvider localStore)
            {
                var local = await localStore.LoadProviderWalletsForAvatarByIdAsync(avatarId);
                local.IsError.Should().BeFalse(local.Message);
                IAvatar record = await StoredAvatarAsync(avatarId);
                if (!record.ProviderWallets.TryGetValue(Chain, out var wallets))
                    record.ProviderWallets[Chain] = wallets = new List<IProviderWallet>();
                wallets.Add(local.Result[Chain].Single(x => x.WalletId == created.Result.WalletId));
                var recorded = await Provider.SaveAvatarAsync(record);
                recorded.IsError.Should().BeFalse(recorded.Message);
            }

            return created.Result;
        }

        public async Task<IAvatar> StoredAvatarAsync(Guid avatarId)
        {
            var stored = await Provider.LoadAvatarAsync(avatarId);
            stored.IsError.Should().BeFalse(stored.Message);
            return stored.Result;
        }
    }
}

public sealed class AvatarSaveKeepsCredentialsTests : AvatarSaveKeepsCredentials
{
    protected override async Task WithDatabaseAsync(Func<IOASISStorageProvider, Task> verify)
    {
        var folder = Directory.CreateTempSubdirectory("oasis-avatar-save-");
        try
        {
            using var provider = new SQLLiteDBOASIS($"Data Source={Path.Combine(folder.FullName, "avatars.db")};Pooling=False");
            var activated = await provider.ActivateProviderAsync();
            activated.IsError.Should().BeFalse(activated.Message);
            await verify(provider);
            await provider.DeActivateProviderAsync();
        }
        finally
        {
            folder.Delete(recursive: true);
        }
    }
}

/// <summary>The same checks on MongoDB, which stores the wallets and their encrypted keys in the avatar record. Runs in CI only.</summary>
public sealed class AvatarSaveKeepsCredentialsMongoTests : AvatarSaveKeepsCredentials
{
    private const string OwnedMongo = "mongodb://127.0.0.1:27029/?replicaSet=oasisRecoveryRs&serverSelectionTimeoutMS=3000";

    protected override async Task WithDatabaseAsync(Func<IOASISStorageProvider, Task> verify)
    {
        if (Environment.GetEnvironmentVariable("SUBSCRIPTION_TEST_MONGODB_URI") != OwnedMongo)
            throw new InvalidOperationException("The owned loopback MongoDB runner is required.");

        string database = "avatar_save_" + Guid.NewGuid().ToString("N");
        var client = new MongoClient(OwnedMongo);
        try
        {
            var provider = new MongoDBOASIS(OwnedMongo, database);
            var activated = await provider.ActivateProviderAsync();
            activated.IsError.Should().BeFalse(activated.Message);
            await verify(provider);
            await provider.DeActivateProviderAsync();
        }
        finally
        {
            await client.DropDatabaseAsync(database);
        }
    }
}
