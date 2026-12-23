using FluentAssertions;
using NextGenSoftware.OASIS.API.Core.Enums;
using NextGenSoftware.OASIS.API.Core.Holons;
using NextGenSoftware.OASIS.API.Core.Interfaces;
using NextGenSoftware.OASIS.API.Core.Managers;
using NextGenSoftware.OASIS.API.Core.Objects;
using NextGenSoftware.OASIS.API.DNA;
using NextGenSoftware.OASIS.API.Providers.LocalFileOASIS;
using NextGenSoftware.OASIS.API.Providers.SQLLiteDBOASIS;
using NextGenSoftware.OASIS.API.Providers.TRONOASIS;
using NextGenSoftware.OASIS.Common;
using NextGenSoftware.Utilities;
using RandomNumberGenerator = System.Security.Cryptography.RandomNumberGenerator;
using WalletMap = System.Collections.Generic.Dictionary<NextGenSoftware.OASIS.API.Core.Enums.ProviderType, System.Collections.Generic.List<NextGenSoftware.OASIS.API.Core.Interfaces.IProviderWallet>>;
using Xunit;

namespace NextGenSoftware.OASIS.API.Core.HyperDrive.IntegrationTests;

/// <summary>
/// The rules of WalletKeyStorageTests over real local stores: a SQLite database and LocalFile's own files, both new for each
/// test, with a throwaway encryption key. Keys are made by the TRON provider, which generates them locally; it is registered but
/// never activated, so nothing contacts a chain.
/// </summary>
public sealed class WalletKeyStorageIntegrationTests
{
    private const ProviderType Chain = ProviderType.TRONOASIS;
    private const string SQLite = "sqlite", LocalFile = "localfile";

    public static TheoryData<string, string, bool> StoresModesAndCalls
    {
        get
        {
            var data = new TheoryData<string, string, bool>();
            foreach (string store in new[] { SQLite, LocalFile })
                foreach (string mode in new[] { HyperDriveModes.Legacy, HyperDriveModes.V2 })
                    foreach (bool sync in new[] { true, false })
                        data.Add(store, mode, sync);
            return data;
        }
    }

    [Theory]
    [MemberData(nameof(StoresModesAndCalls))]
    public Task ACreatedWalletIsTheDefaultAndItsKeyIsInTheStore(string store, string mode, bool sync) => WithStoreAsync(store, mode, async rig =>
    {
        Guid avatar = await rig.SeedAvatarAsync();

        var created = sync
            ? rig.Wallets.CreateWalletForAvatarById(avatar, "new", "", Chain, isDefaultWallet: true)
            : await rig.Wallets.CreateWalletForAvatarByIdAsync(avatar, "new", "", Chain, isDefaultWallet: true);

        created.IsError.Should().BeFalse(created.Message);
        created.Result.PrivateKey.Should().BeNull("the private key was not asked for");
        IProviderWallet stored = (await rig.StoredWalletsAsync(avatar))[Chain].Should().ContainSingle().Subject;
        stored.WalletId.Should().Be(created.Result.WalletId);
        stored.PrivateKey.Should().NotBeNullOrWhiteSpace();
        stored.IsDefaultWallet.Should().BeTrue();
    });

    [Theory]
    [MemberData(nameof(StoresModesAndCalls))]
    public Task ANewAvatarsDefaultWalletsHaveTheirKeysInTheStore(string store, string mode, bool sync) => WithStoreAsync(store, mode, async rig =>
    {
        var registered = sync
            ? rig.Avatars.Register("Mx", "Some", "One", "someone@example.test", "correct horse battery", "someone", AvatarType.User, OASISType.OASISAPIREST)
            : await rig.Avatars.RegisterAsync("Mx", "Some", "One", "someone@example.test", "correct horse battery", "someone", AvatarType.User, OASISType.OASISAPIREST);

        registered.IsError.Should().BeFalse(registered.Message);
        registered.InnerMessages.Should().NotContain(message => message.Contains(WalletManager.WalletKeyNotStoredErrorCode));
        IProviderWallet wallet = (await rig.StoredWalletsAsync(registered.Result.Id))[Chain].Should().ContainSingle().Subject;
        wallet.PrivateKey.Should().NotBeNullOrWhiteSpace();
        wallet.IsDefaultWallet.Should().BeTrue();
    });

    [Theory]
    [MemberData(nameof(StoresModesAndCalls))]
    public Task SavingTheAvatarOrItsWalletsWithoutTheKeysKeepsTheStoredOnes(string store, string mode, bool sync) => WithStoreAsync(store, mode, async rig =>
    {
        Guid avatar = await rig.SeedAvatarAsync();
        var created = await rig.Wallets.CreateWalletForAvatarByIdAsync(avatar, "new", "", Chain, isDefaultWallet: true);
        created.IsError.Should().BeFalse(created.Message);
        string key = (await rig.StoredWalletsAsync(avatar))[Chain].Single().PrivateKey;

        // What an avatar looks like after a reply hid its secrets.
        IAvatar hidden = (await rig.Avatars.LoadAvatarAsync(avatar, false, false)).Result;
        foreach (IProviderWallet wallet in hidden.ProviderWallets.Values.SelectMany(x => x))
            wallet.PrivateKey = null;
        hidden.FirstName = "Renamed";
        var saved = sync ? rig.Avatars.SaveAvatar(hidden) : await rig.Avatars.SaveAvatarAsync(hidden);
        saved.IsError.Should().BeFalse(saved.Message);

        var withoutKeys = new WalletMap { [Chain] = new() { new ProviderWallet
        {
            WalletId = created.Result.WalletId, AvatarId = avatar, ProviderType = Chain, Name = "renamed", WalletAddress = created.Result.WalletAddress, IsDefaultWallet = true
        } } };
        var savedWallets = sync
            ? rig.Wallets.SaveProviderWalletsForAvatarById(avatar, withoutKeys, ProviderType.Default)
            : await rig.Wallets.SaveProviderWalletsForAvatarByIdAsync(avatar, withoutKeys, ProviderType.Default);
        savedWallets.IsError.Should().BeFalse(savedWallets.Message);

        (await rig.Provider.LoadAvatarAsync(avatar)).Result.FirstName.Should().Be("Renamed");
        IProviderWallet stored = (await rig.StoredWalletsAsync(avatar))[Chain].Should().ContainSingle().Subject;
        stored.Name.Should().Be("renamed");
        (stored.PrivateKey == key).Should().BeTrue("the stored key must survive a save that does not carry it");
    });

    // SQLite keeps sessions in a table of their own. The V2 mode is covered by AvatarSaveKeepsCredentialsTests.
    [Theory]
    [InlineData(true)] [InlineData(false)]
    public Task InTheLegacyModeASaveOfAHiddenCopyKeepsTheStoredSessionsAndVerificationToken(bool sync) => WithStoreAsync(SQLite, HyperDriveModes.Legacy, async rig =>
    {
        Guid id = await rig.SeedAvatarAsync();
        IAvatar full = (await rig.Provider.LoadAvatarAsync(id)).Result;
        full.VerificationToken = "verify-" + id.ToString("N");
        full.RefreshToken = "refresh-" + id.ToString("N");
        full.RefreshTokens = new List<RefreshToken> { new() { Token = full.RefreshToken, Created = DateTime.UtcNow, Expires = DateTime.UtcNow.AddDays(7), CreatedByIp = "127.0.0.1" } };
        var seeded = await rig.Provider.SaveAvatarAsync(full);
        seeded.IsError.Should().BeFalse(seeded.Message);

        IAvatar hidden = rig.Avatars.HideAuthDetails((await rig.Provider.LoadAvatarAsync(id)).Result, true, true, true, true);
        hidden.FirstName = "Renamed";
        var saved = sync ? rig.Avatars.SaveAvatar(hidden) : await rig.Avatars.SaveAvatarAsync(hidden);

        saved.IsError.Should().BeFalse(saved.Message);
        IAvatar stored = (await rig.Provider.LoadAvatarAsync(id)).Result;
        stored.FirstName.Should().Be("Renamed");
        stored.VerificationToken.Should().Be("verify-" + id.ToString("N"));
        stored.RefreshToken.Should().Be("refresh-" + id.ToString("N"));
        stored.RefreshTokens.Should().ContainSingle().Which.Token.Should().Be("refresh-" + id.ToString("N"));
    });

    private static async Task WithStoreAsync(string store, string mode, Func<Rig, Task> verify)
    {
        var folder = Directory.CreateTempSubdirectory("oasis-wallet-key-storage-");
        IOASISStorageProvider? provider = null;

        try
        {
            provider = store == SQLite
                ? new SQLLiteDBOASIS($"Data Source={Path.Combine(folder.FullName, "wallets.db")};Pooling=False")
                : new LocalFileOASIS(filePath: folder.FullName + Path.DirectorySeparatorChar, storageDirectory: folder.FullName);
            var activated = await provider.ActivateProviderAsync();
            activated.IsError.Should().BeFalse(activated.Message);
            var dna = new OASISDNA { OASIS = new NextGenSoftware.OASIS.API.DNA.OASIS
            {
                HyperDriveMode = mode,
                StorageProviders = new StorageProviderSettings { LogSwitchingProviders = false },
                Email = new EmailSettings { DisableAllEmails = true },
                Security = new SecuritySettings
                {
                    OASISProviderPrivateKeys = new EncryptionSettings { Rijndael256EncryptionEnabled = true, Rijndael256Key = Convert.ToHexString(RandomNumberGenerator.GetBytes(16)) }
                }
            } };
            var runtime = new ProviderManager(null, dna) { IsAutoFailOverEnabled = false, IsAutoLoadBalanceEnabled = false, IsAutoReplicationEnabled = false };
            runtime.RegisterProvider(provider);
            runtime.RegisterProvider(new TRONOASIS("http://127.0.0.1:9", "nile", "0xcd8690dc"));
            runtime.SetAndActivateCurrentStorageProvider(provider).IsError.Should().BeFalse();
            var avatars = new AvatarManager(provider, dna, runtime);
            await verify(new Rig(provider, avatars, new WalletManager(provider, dna, runtime, avatars)));
            await provider.DeActivateProviderAsync();
        }
        finally
        {
            (provider as IDisposable)?.Dispose();
            folder.Delete(recursive: true);
        }
    }

    private sealed record Rig(IOASISStorageProvider Provider, AvatarManager Avatars, WalletManager Wallets)
    {
        public async Task<Guid> SeedAvatarAsync()
        {
            var id = Guid.NewGuid();
            var saved = await Provider.SaveAvatarAsync(new Avatar
            {
                Id = id, Username = "owner-" + id.ToString("N"), Email = id.ToString("N") + "@example.test", IsActive = true, CreatedDate = DateTime.UtcNow,
                Version = 1, VersionId = Guid.NewGuid(), AvatarType = new EnumValue<AvatarType>(AvatarType.User), ProviderWallets = new WalletMap()
            });
            saved.IsError.Should().BeFalse(saved.Message);
            return id;
        }

        public async Task<WalletMap> StoredWalletsAsync(Guid avatarId)
        {
            var stored = await ((IOASISLocalStorageProvider)Provider).LoadProviderWalletsForAvatarByIdAsync(avatarId);
            stored.IsError.Should().BeFalse(stored.Message);
            return stored.Result;
        }
    }
}
