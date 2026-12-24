using Moq;
using NextGenSoftware.OASIS.API.Core.Enums;
using NextGenSoftware.OASIS.API.Core.Helpers;
using NextGenSoftware.OASIS.API.Core.Helpers.Crypto;
using NextGenSoftware.OASIS.API.Core.Holons;
using NextGenSoftware.OASIS.API.Core.Interfaces;
using NextGenSoftware.OASIS.API.Core.Managers;
using NextGenSoftware.OASIS.API.Core.Objects;
using NextGenSoftware.OASIS.API.Core.Utilities;
using NextGenSoftware.OASIS.API.DNA;
using NextGenSoftware.OASIS.Common;
using NextGenSoftware.Utilities;
using WalletMap = System.Collections.Generic.Dictionary<NextGenSoftware.OASIS.API.Core.Enums.ProviderType, System.Collections.Generic.List<NextGenSoftware.OASIS.API.Core.Interfaces.IProviderWallet>>;

namespace NextGenSoftware.OASIS.API.Core.UnitTests;

/// <summary>
/// A wallet OASIS makes a key for is kept, and made a default, only when that key can be read back from a store; and no later
/// save may lose a key that was stored. The store here keeps its own copies, as a real one does, so a test sees what was saved
/// and not what the caller still holds. The same rules run over real SQLite and LocalFile stores in
/// WalletKeyStorageIntegrationTests.
/// </summary>
public sealed class WalletKeyStorageTests
{
    private const string NotStored = "WALLET_KEY_NOT_STORED";
    private const string SaveUnavailable = "AVATAR_SAVE_UNAVAILABLE";
    private const ProviderType Chain = ProviderType.EthereumOASIS;

    /// <summary>A storage provider that saves and loads copies.</summary>
    private sealed class Store
    {
        public readonly Mock<IOASISStorageProvider> Provider = new();
        public readonly Dictionary<Guid, IAvatar> Avatars = new();
        /// <summary>The wallet store of a local provider that keeps wallets apart from the avatar, as LocalFile does.</summary>
        public readonly Dictionary<Guid, WalletMap> WalletFiles = new();
        /// <summary>Each save of an avatar or wallet file, in order, as (wallet id, has a key, is a default).</summary>
        public readonly List<List<(Guid Id, bool HasKey, bool IsDefault)>> Saves = new();
        public bool LosesKeys;
        public bool AvatarsUnreadable;
        public Func<int, bool> RefusesSave = _ => false;
        private int _attempts;

        /// <param name="isPublic">A store that does not declare itself private, so it is never given an account's secrets.</param>
        public Store(ProviderType type, ProviderCategory category, bool walletFiles = false, bool isPublic = false)
        {
            if (!isPublic)
                Provider.As<IPrivateAccountStore>();

            Provider.SetupAllProperties();
            if (walletFiles)
            {
                var local = Provider.As<IOASISLocalStorageProvider>();
                local.Setup(p => p.SaveProviderWalletsForAvatarById(It.IsAny<Guid>(), It.IsAny<WalletMap>())).Returns((Guid id, WalletMap wallets) => SaveFile(id, wallets));
                local.Setup(p => p.SaveProviderWalletsForAvatarByIdAsync(It.IsAny<Guid>(), It.IsAny<WalletMap>())).ReturnsAsync((Guid id, WalletMap wallets) => SaveFile(id, wallets));
                local.Setup(p => p.LoadProviderWalletsForAvatarById(It.IsAny<Guid>())).Returns((Guid id) => LoadFile(id));
                local.Setup(p => p.LoadProviderWalletsForAvatarByIdAsync(It.IsAny<Guid>())).ReturnsAsync((Guid id) => LoadFile(id));
            }

            Provider.Object.ProviderType = new EnumValue<ProviderType>(type);
            Provider.Object.ProviderCategory = new EnumValue<ProviderCategory>(category);
            Provider.Object.ProviderName = "wallet-key-storage-" + type;
            Provider.Object.IsProviderActivated = true;
            Provider.Setup(p => p.ActivateProvider()).Returns(new OASISResult<bool>(true));
            Provider.Setup(p => p.ActivateProviderAsync()).ReturnsAsync(new OASISResult<bool>(true));
            Provider.Setup(p => p.SaveAvatar(It.IsAny<IAvatar>())).Returns((IAvatar avatar) => Save(avatar));
            Provider.Setup(p => p.SaveAvatarAsync(It.IsAny<IAvatar>())).ReturnsAsync((IAvatar avatar) => Save(avatar));
            Provider.Setup(p => p.LoadAvatar(It.IsAny<Guid>(), It.IsAny<int>())).Returns((Guid id, int _) => Load(id));
            Provider.Setup(p => p.LoadAvatarAsync(It.IsAny<Guid>(), It.IsAny<int>())).ReturnsAsync((Guid id, int _) => Load(id));
            Provider.Setup(p => p.LoadAvatarByUsername(It.IsAny<string>(), It.IsAny<int>())).Returns((string name, int _) => Find(a => a.Username == name));
            Provider.Setup(p => p.LoadAvatarByUsernameAsync(It.IsAny<string>(), It.IsAny<int>())).ReturnsAsync((string name, int _) => Find(a => a.Username == name));
            Provider.Setup(p => p.LoadAvatarByEmail(It.IsAny<string>(), It.IsAny<int>())).Returns((string email, int _) => Find(a => a.Email == email));
            Provider.Setup(p => p.LoadAvatarByEmailAsync(It.IsAny<string>(), It.IsAny<int>())).ReturnsAsync((string email, int _) => Find(a => a.Email == email));
            Provider.Setup(p => p.LoadAvatarByPublicKey(It.IsAny<string>(), It.IsAny<int>())).Returns((string key, int _) => AvatarPublicKeyOwner.Resolve(Avatars.Values, key));
            Provider.Setup(p => p.SaveAvatarDetail(It.IsAny<IAvatarDetail>())).Returns((IAvatarDetail detail) => new OASISResult<IAvatarDetail>(detail) { IsSaved = true });
            Provider.Setup(p => p.SaveAvatarDetailAsync(It.IsAny<IAvatarDetail>())).ReturnsAsync((IAvatarDetail detail) => new OASISResult<IAvatarDetail>(detail) { IsSaved = true });
        }

        public IProviderWallet Wallet(Guid avatarId, Guid walletId) => Avatars[avatarId].ProviderWallets.Values.SelectMany(x => x).Single(x => x.WalletId == walletId);

        public List<IProviderWallet> Wallets(Guid avatarId) => Avatars[avatarId].ProviderWallets.Values.SelectMany(x => x).ToList();

        public static WalletMap Copy(WalletMap wallets, bool withoutKeys = false) => wallets.ToDictionary(chain => chain.Key, chain => chain.Value.Select(wallet =>
        {
            IProviderWallet copy = AvatarAuthResponse.DetachWallet(wallet);
            if (withoutKeys)
                copy.PrivateKey = null;
            return copy;
        }).ToList());

        public static IAvatar Copy(IAvatar avatar, bool withoutKeys = false)
        {
            IAvatar copy = AvatarAuthResponse.Detach(avatar);
            copy.ProviderWallets = Copy(avatar.ProviderWallets, withoutKeys);
            return copy;
        }

        private bool Accepts(WalletMap wallets)
        {
            if (RefusesSave(++_attempts))
                return false;
            Saves.Add(wallets.Values.SelectMany(x => x).Select(x => (x.WalletId, !string.IsNullOrEmpty(x.PrivateKey), x.IsDefaultWallet)).ToList());
            return true;
        }

        private OASISResult<IAvatar> Save(IAvatar avatar)
        {
            if (!Accepts(avatar.ProviderWallets))
                return new OASISResult<IAvatar> { IsError = true, ErrorCount = 1, Message = "the store refused the save" };
            Avatars[avatar.Id] = Copy(avatar, LosesKeys);
            return new OASISResult<IAvatar>(avatar) { IsSaved = true };
        }

        private OASISResult<bool> SaveFile(Guid id, WalletMap wallets)
        {
            if (!Accepts(wallets))
                return new OASISResult<bool> { IsError = true, ErrorCount = 1, Message = "the store refused the save" };
            WalletFiles[id] = Copy(wallets, LosesKeys);
            return new OASISResult<bool>(true);
        }

        private OASISResult<WalletMap> LoadFile(Guid id) => new(WalletFiles.TryGetValue(id, out var wallets) ? Copy(wallets) : new WalletMap());

        private OASISResult<IAvatar> Load(Guid id) => AvatarsUnreadable
            ? new OASISResult<IAvatar> { IsError = true, ErrorCount = 1, Message = "the store cannot be read" }
            : Find(a => a.Id == id);

        private OASISResult<IAvatar> Find(Func<IAvatar, bool> match) => Avatars.Values.FirstOrDefault(match) is IAvatar found
            ? new OASISResult<IAvatar>(Copy(found)) { IsLoaded = true }
            : new OASISResult<IAvatar> { IsError = true, ErrorCount = 1, ErrorCode = OASISResultErrorCodes.RecordNotFound, Message = "not found" };
    }

    private sealed class Rig
    {
        public readonly Store Store;
        public readonly ProviderManager Providers;
        public readonly AvatarManager Avatars;
        public readonly WalletManager Wallets;
        public readonly KeyManager Keys;

        public Rig(string mode, Store store, params Store[] replicas)
        {
            Store = store;
            var dna = new OASISDNA
            {
                OASIS = new NextGenSoftware.OASIS.API.DNA.OASIS
                {
                    HyperDriveMode = mode,
                    StorageProviders = new StorageProviderSettings { LogSwitchingProviders = false },
                    Email = new EmailSettings { DisableAllEmails = true },
                    Security = new SecuritySettings { OASISProviderPrivateKeys = new EncryptionSettings { Rijndael256EncryptionEnabled = true, Rijndael256Key = new string('k', 32) } }
                }
            };
            Providers = new ProviderManager(null, dna) { IsAutoFailOverEnabled = false, IsAutoLoadBalanceEnabled = false, IsAutoReplicationEnabled = replicas.Length > 0 };
            Providers.RegisterProvider(store.Provider.Object);

            foreach (Store replica in replicas)
                Providers.RegisterProvider(replica.Provider.Object);

            var chain = new Mock<IOASISBlockchainStorageProvider>();
            chain.SetupAllProperties();
            chain.Object.ProviderType = new EnumValue<ProviderType>(Chain);
            chain.Object.ProviderCategory = new EnumValue<ProviderCategory>(ProviderCategory.Blockchain);
            chain.Object.ProviderName = "wallet-key-storage-chain";
            chain.Setup(p => p.GenerateKeyPair()).Returns(() => new OASISResult<IKeyPairAndWallet>(KeyHelper.GenerateKeyValuePairAndWalletAddress()));
            Providers.RegisterProvider(chain.Object);

            Assert.False(Providers.SetAndActivateCurrentStorageProvider(store.Provider.Object).IsError);

            if (replicas.Length > 0)
                Providers.SetAutoReplicationForProviders(true, replicas.Select(x => x.Provider.Object.ProviderType.Value));

            Avatars = new AvatarManager(store.Provider.Object, dna, Providers);
            Wallets = new WalletManager(store.Provider.Object, dna, Providers, Avatars);
            Keys = new KeyManager(store.Provider.Object, dna, Providers, Avatars, Wallets);
        }

        public Avatar Seed(params ProviderWallet[] wallets)
        {
            var id = Guid.NewGuid();
            var avatar = new Avatar
            {
                Id = id, Username = "owner-" + id.ToString("N"), Email = id.ToString("N") + "@example.test", IsActive = true, Version = 1, VersionId = Guid.NewGuid(),
                VerificationToken = "verification-token-" + id.ToString("N"), AvatarType = new EnumValue<AvatarType>(AvatarType.User), ProviderWallets = new WalletMap()
            };

            if (wallets.Length > 0)
                avatar.ProviderWallets[Chain] = wallets.Cast<IProviderWallet>().ToList();

            Store.Avatars[id] = Store.Copy(avatar);
            return avatar;
        }

        public Task<OASISResult<IProviderWallet>> CreateWallet(Avatar avatar, string selector, bool isDefault, bool generateKeyPair = true) => selector switch
        {
            "id" => Task.FromResult(Wallets.CreateWalletForAvatarById(avatar.Id, "new", "", Chain, generateKeyPair, isDefault)),
            "id-async" => Wallets.CreateWalletForAvatarByIdAsync(avatar.Id, "new", "", Chain, generateKeyPair, isDefault),
            "username" => Task.FromResult(Wallets.CreateWalletForAvatarByUsername(avatar.Username, "new", "", Chain, generateKeyPair, isDefault)),
            "username-async" => Wallets.CreateWalletForAvatarByUsernameAsync(avatar.Username, "new", "", Chain, generateKeyPair, isDefault),
            "email" => Task.FromResult(Wallets.CreateWalletForAvatarByEmail(avatar.Email, "new", "", Chain, generateKeyPair, isDefault)),
            _ => Wallets.CreateWalletForAvatarByEmailAsync(avatar.Email, "new", "", Chain, generateKeyPair, isDefault)
        };

        public async Task<OASISResult<IAvatar>> SignUp(bool sync) => sync
            ? Avatars.Register("Mx", "Some", "One", "someone@example.com", "correct horse battery", "someone", AvatarType.User, OASISType.OASISAPIREST)
            : await Avatars.RegisterAsync("Mx", "Some", "One", "someone@example.com", "correct horse battery", "someone", AvatarType.User, OASISType.OASISAPIREST);

        public async Task<OASISResult<IAvatar>> SaveAvatar(IAvatar avatar, bool sync) => sync
            ? Avatars.SaveAvatar(avatar, waitForAutoReplicationResult: true)
            : await Avatars.SaveAvatarAsync(avatar, waitForAutoReplicationResult: true);
    }

    // The three kinds of store: one that is given keys on every save (V2), one that never is (Legacy, a network store), and one
    // that is but drops them.
    private static Rig KeepsKeys() => new(HyperDriveModes.V2, new Store(ProviderType.MongoDBOASIS, ProviderCategory.StorageAndNetwork));
    private static Rig NeverGivenKeys() => new(HyperDriveModes.Legacy, new Store(ProviderType.MongoDBOASIS, ProviderCategory.StorageAndNetwork, isPublic: true));
    private static Rig LosesKeys() => new(HyperDriveModes.V2, new Store(ProviderType.MongoDBOASIS, ProviderCategory.StorageAndNetwork) { LosesKeys = true });
    private static Rig WithWalletFiles() => new(HyperDriveModes.Legacy, new Store(ProviderType.LocalFileOASIS, ProviderCategory.StorageLocal, walletFiles: true));

    private static ProviderWallet Keyed(bool isDefault = false) => new()
    {
        WalletId = Guid.NewGuid(), ProviderType = Chain, WalletAddress = "0x" + Guid.NewGuid().ToString("N"), PublicKey = "public-" + Guid.NewGuid().ToString("N"),
        PrivateKey = "encrypted-" + Guid.NewGuid().ToString("N"), IsDefaultWallet = isDefault
    };

    public static TheoryData<string> Selectors => new() { "id", "id-async", "username", "username-async", "email", "email-async" };
    public static TheoryData<bool> SyncAndAsync => new() { true, false };

    [Theory]
    [MemberData(nameof(Selectors))]
    public async Task NoWalletIsCreatedWhenNoStoreIsGivenKeys(string selector)
    {
        Rig rig = NeverGivenKeys();
        Avatar avatar = rig.Seed();

        var created = await rig.CreateWallet(avatar, selector, isDefault: true);

        Assert.True(created.IsError);
        Assert.Null(created.Result);
        Assert.Equal(NotStored, created.ErrorCode);
        Assert.Empty(rig.Store.Wallets(avatar.Id));
        Assert.Empty(rig.Store.Saves);
    }

    [Theory]
    [MemberData(nameof(Selectors))]
    public async Task AWalletWhoseKeyIsNotThereWhenReadBackIsRemovedAgainAndWasNeverTheDefault(string selector)
    {
        Rig rig = LosesKeys();
        ProviderWallet current = Keyed(isDefault: true);
        Avatar avatar = rig.Seed(current);

        var created = await rig.CreateWallet(avatar, selector, isDefault: true);

        Assert.True(created.IsError);
        Assert.Null(created.Result);
        Assert.Equal(NotStored, created.ErrorCode);
        IProviderWallet left = Assert.Single(rig.Store.Wallets(avatar.Id));
        Assert.Equal(current.WalletId, left.WalletId);
        Assert.True(left.IsDefaultWallet, "the avatar's own default must stay as it was");
        Assert.All(rig.Store.Saves, save => Assert.DoesNotContain(save, wallet => wallet.IsDefault && wallet.Id != current.WalletId));
    }

    [Theory]
    [MemberData(nameof(Selectors))]
    public async Task AWalletWhoseKeyIsStoredIsCreatedAndOnlyThenMadeTheDefault(string selector)
    {
        Rig rig = KeepsKeys();
        ProviderWallet previous = Keyed(isDefault: true);
        Avatar avatar = rig.Seed(previous);

        var created = await rig.CreateWallet(avatar, selector, isDefault: true);

        Assert.False(created.IsError, created.Message);
        Assert.Equal("Wallet Created Successfully", created.Message);
        Assert.True(created.Result.IsDefaultWallet);
        Assert.Null(created.Result.PrivateKey);
        IProviderWallet stored = rig.Store.Wallet(avatar.Id, created.Result.WalletId);
        Assert.False(string.IsNullOrEmpty(stored.PrivateKey));
        Assert.True(stored.IsDefaultWallet);
        Assert.False(rig.Store.Wallet(avatar.Id, previous.WalletId).IsDefaultWallet);
        Assert.Equal(previous.PrivateKey, rig.Store.Wallet(avatar.Id, previous.WalletId).PrivateKey);
        Assert.Equal(2, rig.Store.Saves.Count);
        Assert.Contains((stored.WalletId, true, false), rig.Store.Saves[0]);
        Assert.Contains((stored.WalletId, true, true), rig.Store.Saves[1]);
    }

    // An exported file is the avatar's own backup, so losing a key on the way in would lose the wallet.
    [Theory]
    [MemberData(nameof(Selectors))]
    public async Task ImportedWalletsAreKeptOnlyWhenTheirKeysAreStored(string selector)
    {
        string file = Path.Combine(Path.GetTempPath(), "wallet-import-" + Guid.NewGuid().ToString("N") + ".json");

        try
        {
            foreach ((Rig rig, bool kept) in new[] { (KeepsKeys(), true), (NeverGivenKeys(), false), (LosesKeys(), false) })
            {
                ProviderWallet current = Keyed(isDefault: true), imported = Exported(keyInClearText: false);
                imported.IsDefaultWallet = true;
                Avatar avatar = rig.Seed(current);
                File.WriteAllText(file, Newtonsoft.Json.JsonConvert.SerializeObject(new Dictionary<ProviderType, List<ProviderWallet>> { [Chain] = new() { imported } }));

                var result = selector switch
                {
                    "id" => rig.Wallets.ImportAllWalletsUsingJSONFileById(avatar.Id, file),
                    "id-async" => await rig.Wallets.ImportAllWalletsUsingJSONFileByIdAsync(avatar.Id, file),
                    "username" => rig.Wallets.ImportAllWalletsUsingJSONFileByUsername(avatar.Username, file),
                    "username-async" => await rig.Wallets.ImportAllWalletsUsingJSONFileByUsernameAsync(avatar.Username, file),
                    "email" => rig.Wallets.ImportAllWalletsUsingJSONFileByEmail(avatar.Email, file),
                    _ => await rig.Wallets.ImportAllWalletsUsingJSONFileByEmailAsync(avatar.Email, file)
                };

                Assert.Equal(!kept, result.IsError);
                Assert.All(rig.Store.Saves, save => Assert.DoesNotContain(save, wallet => wallet.IsDefault && !wallet.HasKey));

                if (kept)
                {
                    Assert.Equal(imported.PrivateKey, rig.Store.Wallet(avatar.Id, imported.WalletId).PrivateKey);
                    Assert.Equal(imported.WalletId, Assert.Single(rig.Store.Wallets(avatar.Id), wallet => wallet.IsDefaultWallet).WalletId);
                    Assert.Equal(current.PrivateKey, rig.Store.Wallet(avatar.Id, current.WalletId).PrivateKey);
                }
                else
                {
                    Assert.Equal(NotStored, result.ErrorCode);
                    IProviderWallet left = Assert.Single(rig.Store.Wallets(avatar.Id));
                    Assert.Equal(current.WalletId, left.WalletId);
                    Assert.True(left.IsDefaultWallet, "the avatar's own default must stay as it was");
                }
            }
        }
        finally
        {
            File.Delete(file);
        }
    }

    /// <summary>A wallet as an export file holds it: a real key with its own public key and address, encrypted or shown.</summary>
    private static ProviderWallet Exported(bool keyInClearText)
    {
        string key = Convert.ToHexString(System.Security.Cryptography.RandomNumberGenerator.GetBytes(32)).ToLowerInvariant();
        ChainIdentity identity = ChainAddress.FromPrivateKey(Chain, key, null);
        return new ProviderWallet
        {
            WalletId = Guid.NewGuid(), ProviderType = Chain, WalletAddress = identity.Address, PublicKey = identity.PublicKey,
            PrivateKey = keyInClearText ? key : Encrypt(key)
        };
    }

    private static string Encrypt(string secret) => Rijndael256.Rijndael.Encrypt(secret, new string('k', 32), Rijndael256.KeySize.Aes256);
    private static string Decrypt(string secret) => Rijndael256.Rijndael.Decrypt(secret, new string('k', 32), Rijndael256.KeySize.Aes256);

    private static async Task<(bool IsError, string ErrorCode, string Message)> Import(Rig rig, Avatar avatar, ProviderWallet wallet, string selector, ProviderType? listedUnder = null)
    {
        string file = Path.Combine(Path.GetTempPath(), "wallet-import-" + Guid.NewGuid().ToString("N") + ".json");

        try
        {
            if (selector == "all")
            {
                File.WriteAllText(file, Newtonsoft.Json.JsonConvert.SerializeObject(new Dictionary<ProviderType, List<ProviderWallet>> { [listedUnder ?? wallet.ProviderType] = new() { wallet } }));
                var all = await rig.Wallets.ImportAllWalletsUsingJSONFileByIdAsync(avatar.Id, file);
                return (all.IsError, all.ErrorCode, all.Message);
            }

            File.WriteAllText(file, Newtonsoft.Json.JsonConvert.SerializeObject(wallet));
            var one = selector switch
            {
                "id" => rig.Wallets.ImportWalletUsingJSONFileById(avatar.Id, file),
                "id-async" => await rig.Wallets.ImportWalletUsingJSONFileByIdAsync(avatar.Id, file),
                "username" => rig.Wallets.ImportWalletUsingJSONFileByUsername(avatar.Username, file),
                "username-async" => await rig.Wallets.ImportWalletUsingJSONFileByUsernameAsync(avatar.Username, file),
                "email" => rig.Wallets.ImportWalletUsingJSONFileByEmail(avatar.Email, file),
                _ => await rig.Wallets.ImportWalletUsingJSONFileByEmailAsync(avatar.Email, file)
            };
            return (one.IsError, one.ErrorCode, one.Message);
        }
        finally
        {
            File.Delete(file);
        }
    }

    [Theory]
    [MemberData(nameof(Selectors))]
    [InlineData("all")]
    public async Task ASecretThatAnExportShowsIsStoredEncrypted(string selector)
    {
        // A valid recovery phrase: anything else is refused on import.
        const string phrase = "abandon abandon abandon abandon abandon abandon abandon abandon abandon abandon abandon about";
        Rig rig = KeepsKeys();
        Avatar avatar = rig.Seed();
        ProviderWallet shown = Exported(keyInClearText: true);
        shown.SecretRecoveryPhrase = phrase;

        var result = await Import(rig, avatar, shown, selector);

        Assert.False(result.IsError, result.Message);
        IProviderWallet stored = rig.Store.Wallet(avatar.Id, shown.WalletId);
        Assert.NotEqual(shown.PrivateKey, stored.PrivateKey);
        Assert.Equal(shown.PrivateKey, Decrypt(stored.PrivateKey));
        Assert.NotEqual(phrase, stored.SecretRecoveryPhrase);
        Assert.Equal(phrase, Decrypt(stored.SecretRecoveryPhrase));
    }

    [Theory]
    [InlineData("another address", "WALLET_KEY_MISMATCH")]
    [InlineData("another public key", "WALLET_KEY_MISMATCH")]
    [InlineData("another key", "WALLET_KEY_MISMATCH")]
    [InlineData("no public key", "WALLET_KEY_MISMATCH")]
    [InlineData("unreadable key", "WALLET_KEY_FORMAT_UNSUPPORTED")]
    [InlineData("chain without a rule", "WALLET_KEY_FORMAT_UNSUPPORTED")]
    public async Task AWalletWhoseKeyDoesNotBelongToItIsNotImported(string fault, string code)
    {
        foreach (string selector in new[] { "id", "id-async", "all" })
        {
            Rig rig = KeepsKeys();
            Avatar avatar = rig.Seed();
            ProviderWallet wallet = Exported(keyInClearText: false), other = Exported(keyInClearText: false);

            switch (fault)
            {
                case "another address": wallet.WalletAddress = other.WalletAddress; break;
                case "another public key": wallet.PublicKey = other.PublicKey; break;
                case "another key": wallet.PrivateKey = other.PrivateKey; break;
                case "no public key": wallet.PublicKey = null; break;
                case "unreadable key": wallet.PrivateKey = "not-a-key"; break;
                default: wallet.ProviderType = ProviderType.CardanoOASIS; break;
            }

            var result = await Import(rig, avatar, wallet, selector);

            Assert.True(result.IsError);
            Assert.Equal(code, result.ErrorCode);
            Assert.Contains(wallet.WalletId.ToString(), result.Message);
            Assert.DoesNotContain(wallet.PrivateKey, result.Message);
            Assert.Empty(rig.Store.Saves);
            Assert.Empty(rig.Store.Wallets(avatar.Id));
        }
    }

    [Fact]
    public async Task AWalletListedUnderAnotherChainIsNotImported()
    {
        Rig rig = KeepsKeys();
        Avatar avatar = rig.Seed();

        var result = await Import(rig, avatar, Exported(keyInClearText: false), "all", listedUnder: ProviderType.PolygonOASIS);

        Assert.True(result.IsError);
        Assert.Equal("WALLET_KEY_MISMATCH", result.ErrorCode);
        Assert.Empty(rig.Store.Saves);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task AKeyThatIsAlreadyLinkedIsNotImportedAgain(bool toAnotherAvatar)
    {
        Rig rig = KeepsKeys();
        ProviderWallet linked = Exported(keyInClearText: false);
        Avatar holder = rig.Seed(linked), avatar = toAnotherAvatar ? rig.Seed() : holder;
        ProviderWallet copy = Exported(keyInClearText: false);
        (copy.PublicKey, copy.WalletAddress, copy.PrivateKey) = (linked.PublicKey, linked.WalletAddress, linked.PrivateKey);

        var result = await Import(rig, avatar, copy, "id-async");

        Assert.True(result.IsError);
        Assert.Equal("WALLET_KEY_ALREADY_LINKED", result.ErrorCode);
        Assert.Empty(rig.Store.Saves);
    }

    [Theory]
    [InlineData("id")] [InlineData("id-async")]
    public async Task AWalletThatCannotBeMadeTheDefaultIsKeptWithAWarning(string selector)
    {
        Rig rig = KeepsKeys();
        ProviderWallet previous = Keyed(isDefault: true);
        Avatar avatar = rig.Seed(previous);
        rig.Store.RefusesSave = attempt => attempt >= 2;

        var created = await rig.CreateWallet(avatar, selector, isDefault: true);

        Assert.False(created.IsError, created.Message);
        Assert.True(created.IsWarning);
        Assert.False(created.Result.IsDefaultWallet);
        Assert.False(string.IsNullOrEmpty(rig.Store.Wallet(avatar.Id, created.Result.WalletId).PrivateKey));
        Assert.True(rig.Store.Wallet(avatar.Id, previous.WalletId).IsDefaultWallet);
    }

    [Theory]
    [InlineData("id")] [InlineData("id-async")]
    public async Task AWatchOnlyWalletNeedsNoStoredKey(string selector)
    {
        Rig rig = KeepsKeys();
        Avatar avatar = rig.Seed();

        var created = await rig.CreateWallet(avatar, selector, isDefault: false, generateKeyPair: false);

        Assert.False(created.IsError, created.Message);
        Assert.Single(rig.Store.Wallets(avatar.Id));
    }

    // The wallet holds no key, but it is saved as part of the account, and an account is only saved to a private store.
    [Theory]
    [InlineData("id")] [InlineData("id-async")]
    public async Task AWatchOnlyWalletIsNotSavedWhenNoStoreIsPrivate(string selector)
    {
        Rig rig = NeverGivenKeys();
        Avatar avatar = rig.Seed();

        var created = await rig.CreateWallet(avatar, selector, isDefault: false, generateKeyPair: false);

        Assert.True(created.IsError);
        Assert.Empty(rig.Store.Wallets(avatar.Id));
        Assert.Empty(rig.Store.Saves);
    }

    [Theory]
    [InlineData("id")] [InlineData("id-async")]
    public async Task ALocalProvidersOwnWalletStoreIsWhereTheKeyIsLookedFor(string selector)
    {
        Rig rig = WithWalletFiles();
        Avatar avatar = rig.Seed();

        var created = await rig.CreateWallet(avatar, selector, isDefault: true);

        Assert.False(created.IsError, created.Message);
        IProviderWallet stored = Assert.Single(rig.Store.WalletFiles[avatar.Id][Chain]);
        Assert.False(string.IsNullOrEmpty(stored.PrivateKey));
        Assert.True(stored.IsDefaultWallet);
    }

    [Fact]
    public void AGeneratedKeyIsNotLinkedWhenNoStoreIsGivenKeys()
    {
        Rig rig = NeverGivenKeys();
        Avatar avatar = rig.Seed();

        var generated = rig.Keys.GenerateKeyPairWithWalletAddressAndLinkProviderKeysToAvatarById(avatar.Id, Chain, showPrivateKey: true);

        Assert.True(generated.IsError);
        Assert.Null(generated.Result);
        Assert.Equal(NotStored, generated.ErrorCode);
        Assert.Empty(rig.Store.Wallets(avatar.Id));
    }

    [Fact]
    public void AGeneratedKeyThatIsNotThereWhenReadBackIsUnlinkedAgain()
    {
        Rig rig = LosesKeys();
        Avatar avatar = rig.Seed();

        var generated = rig.Keys.GenerateKeyPairWithWalletAddressAndLinkProviderKeysToAvatarById(avatar.Id, Chain, showPrivateKey: true);

        Assert.True(generated.IsError);
        Assert.Null(generated.Result);
        Assert.Equal(NotStored, generated.ErrorCode);
        Assert.Empty(rig.Store.Wallets(avatar.Id));
        Assert.All(rig.Store.Saves, save => Assert.DoesNotContain(save, wallet => wallet.IsDefault));
    }

    [Fact]
    public void AWatchOnlyWalletGoesBackToWhatItWasWhenItsKeyWasNotStored()
    {
        Rig rig = LosesKeys();
        var pair = KeyHelper.GenerateKeyValuePairAndWalletAddress();
        string address = NextGenSoftware.OASIS.API.Core.Helpers.Crypto.ChainAddress.FromPrivateKey(Chain, pair.PrivateKey, NBitcoin.Network.Main).Address;
        var watched = new ProviderWallet { WalletId = Guid.NewGuid(), ProviderType = Chain, WalletAddress = address };
        Avatar avatar = rig.Seed(watched);

        var linked = rig.Keys.LinkProviderPrivateKeyToAvatarById(Guid.Empty, avatar.Id, Chain, pair.PrivateKey);

        Assert.True(linked.IsError);
        Assert.Equal(NotStored, linked.ErrorCode);
        IProviderWallet stored = Assert.Single(rig.Store.Wallets(avatar.Id));
        Assert.Equal(watched.WalletId, stored.WalletId);
        Assert.Equal(address, stored.WalletAddress);
        Assert.True(string.IsNullOrEmpty(stored.PublicKey));
        Assert.True(string.IsNullOrEmpty(stored.SecretRecoveryPhrase));
        Assert.False(stored.IsDefaultWallet);
    }

    [Fact]
    public void AGeneratedKeyThatIsStoredBecomesTheDefaultOnlyAfterItWasReadBack()
    {
        Rig rig = KeepsKeys();
        Avatar avatar = rig.Seed();

        var generated = rig.Keys.GenerateKeyPairWithWalletAddressAndLinkProviderKeysToAvatarById(avatar.Id, Chain);

        Assert.False(generated.IsError, generated.Message);
        IProviderWallet stored = Assert.Single(rig.Store.Wallets(avatar.Id));
        Assert.False(string.IsNullOrEmpty(stored.PrivateKey));
        Assert.True(stored.IsDefaultWallet);
        Assert.Contains((stored.WalletId, true, false), rig.Store.Saves.First());
        Assert.Contains((stored.WalletId, true, true), rig.Store.Saves.Last());
    }

    [Theory]
    [MemberData(nameof(SyncAndAsync))]
    public async Task SignUpIsRefusedWhenNoStoreIsPrivate(bool sync)
    {
        Rig rig = NeverGivenKeys();

        var registered = await rig.SignUp(sync);

        // An account is never saved without its password and keys, so there is nowhere to put this one.
        Assert.True(registered.IsError);
        Assert.Null(registered.Result);
        Assert.Empty(rig.Store.Saves);
    }

    [Theory]
    [MemberData(nameof(SyncAndAsync))]
    public async Task SignUpSucceedsWithoutTheWalletsWhoseKeysAreNotThereWhenReadBack(bool sync)
    {
        Rig rig = LosesKeys();

        var registered = await rig.SignUp(sync);

        Assert.False(registered.IsError, registered.Message);
        Assert.NotNull(registered.Result);
        Assert.Empty(rig.Store.Wallets(registered.Result.Id));
        Assert.Single(registered.InnerMessages, message => message.Contains(NotStored) && message.Contains(Chain.ToString()));
        Assert.False(string.IsNullOrEmpty(rig.Store.Avatars[registered.Result.Id].VerificationToken), "the second save must not lose the sign-up's own details");
        Assert.False(string.IsNullOrEmpty(rig.Store.Avatars[registered.Result.Id].Password));
    }

    [Theory]
    [MemberData(nameof(SyncAndAsync))]
    public async Task SignUpKeepsTheWalletsWhoseKeysAreStored(bool sync)
    {
        Rig rig = KeepsKeys();

        var registered = await rig.SignUp(sync);

        Assert.False(registered.IsError, registered.Message);
        IProviderWallet wallet = Assert.Single(rig.Store.Wallets(registered.Result.Id));
        Assert.False(string.IsNullOrEmpty(wallet.PrivateKey));
        Assert.True(wallet.IsDefaultWallet);
        Assert.DoesNotContain(registered.InnerMessages, message => message.Contains(NotStored));
        Assert.Single(rig.Store.Saves);
    }

    [Theory]
    [MemberData(nameof(SyncAndAsync))]
    public async Task SignUpFillsALocalProvidersOwnWalletStore(bool sync)
    {
        Rig rig = WithWalletFiles();

        var registered = await rig.SignUp(sync);

        Assert.False(registered.IsError, registered.Message);
        IProviderWallet wallet = Assert.Single(rig.Store.WalletFiles[registered.Result.Id][Chain]);
        Assert.False(string.IsNullOrEmpty(wallet.PrivateKey));
        Assert.DoesNotContain(registered.InnerMessages, message => message.Contains(NotStored));
    }

    [Theory]
    [MemberData(nameof(SyncAndAsync))]
    public async Task SignUpFailsWhenAWalletWithoutItsKeyCannotBeRemoved(bool sync)
    {
        Rig rig = LosesKeys();
        rig.Store.RefusesSave = attempt => attempt >= 2;

        var registered = await rig.SignUp(sync);

        Assert.True(registered.IsError);
        Assert.Null(registered.Result);
        Assert.Equal(NotStored, registered.ErrorCode);
    }

    [Theory]
    [MemberData(nameof(SyncAndAsync))]
    public async Task SavingAnAvatarThatCameWithoutItsKeysKeepsTheStoredOnes(bool sync)
    {
        foreach (Rig rig in new[] { KeepsKeys(), new Rig(HyperDriveModes.Legacy, new Store(ProviderType.SQLLiteDBOASIS, ProviderCategory.StorageLocalAndNetwork)) })
        {
            ProviderWallet kept = Keyed(isDefault: true), removed = Keyed();
            Avatar avatar = rig.Seed(kept, removed);
            IAvatar withoutKeys = Store.Copy(avatar, withoutKeys: true);
            withoutKeys.FirstName = "Renamed";
            withoutKeys.ProviderWallets[Chain].RemoveAll(wallet => wallet.WalletId == removed.WalletId);

            var saved = await rig.SaveAvatar(withoutKeys, sync);

            Assert.False(saved.IsError, saved.Message);
            Assert.Equal("Renamed", rig.Store.Avatars[avatar.Id].FirstName);
            IProviderWallet stored = Assert.Single(rig.Store.Wallets(avatar.Id));
            Assert.Equal(kept.WalletId, stored.WalletId);
            Assert.Equal(kept.PrivateKey, stored.PrivateKey);
            Assert.Null(Assert.Single(withoutKeys.ProviderWallets[Chain]).PrivateKey);
        }
    }

    [Theory]
    [MemberData(nameof(SyncAndAsync))]
    public async Task ReplicatingFromAStoreWithoutKeysKeepsTheReplicasOwn(bool sync)
    {
        var replica = new Store(ProviderType.SQLLiteDBOASIS, ProviderCategory.StorageLocalAndNetwork);
        var rig = new Rig(HyperDriveModes.Legacy, new Store(ProviderType.MongoDBOASIS, ProviderCategory.StorageAndNetwork), replica);
        ProviderWallet wallet = Keyed(isDefault: true);
        Avatar avatar = rig.Seed(wallet);
        replica.Avatars[avatar.Id] = Store.Copy(avatar);
        rig.Store.Avatars[avatar.Id] = Store.Copy(avatar, withoutKeys: true);

        var loaded = await rig.Avatars.LoadAvatarAsync(avatar.Id, false, false);
        Assert.False(loaded.IsError, loaded.Message);
        loaded.Result.FirstName = "Renamed";
        var saved = await rig.SaveAvatar(loaded.Result, sync);

        Assert.False(saved.IsError, saved.Message);
        Assert.Equal("Renamed", replica.Avatars[avatar.Id].FirstName);
        Assert.Equal(wallet.PrivateKey, replica.Wallet(avatar.Id, wallet.WalletId).PrivateKey);
        Assert.True(string.IsNullOrEmpty(rig.Store.Wallet(avatar.Id, wallet.WalletId).PrivateKey), "a network store must still not be given the key");
    }

    [Theory]
    [MemberData(nameof(SyncAndAsync))]
    public async Task ASaveThatCouldLoseAKeyIsRefusedWhenTheStoreCannotBeRead(bool sync)
    {
        foreach (Rig rig in new[] { KeepsKeys(), new Rig(HyperDriveModes.Legacy, new Store(ProviderType.SQLLiteDBOASIS, ProviderCategory.StorageLocalAndNetwork)) })
        {
            ProviderWallet wallet = Keyed();
            Avatar avatar = rig.Seed(wallet);
            rig.Store.AvatarsUnreadable = true;

            var saved = await rig.SaveAvatar(Store.Copy(avatar, withoutKeys: true), sync);

            Assert.True(saved.IsError);
            Assert.Equal(SaveUnavailable, saved.ErrorCode);
            Assert.Empty(rig.Store.Saves);
            Assert.Equal(wallet.PrivateKey, rig.Store.Wallet(avatar.Id, wallet.WalletId).PrivateKey);
        }
    }

    [Theory]
    [MemberData(nameof(SyncAndAsync))]
    public async Task SavingWalletsWithoutTheirKeysToALocalWalletStoreKeepsTheStoredOnes(bool sync)
    {
        Rig rig = WithWalletFiles();
        ProviderWallet wallet = Keyed();
        Avatar avatar = rig.Seed();
        rig.Store.WalletFiles[avatar.Id] = Store.Copy(new WalletMap { [Chain] = new List<IProviderWallet> { wallet } });
        WalletMap withoutKeys = Store.Copy(rig.Store.WalletFiles[avatar.Id], withoutKeys: true);
        withoutKeys[Chain][0].Name = "Renamed";

        var saved = sync
            ? rig.Wallets.SaveProviderWalletsForAvatarById(avatar.Id, withoutKeys, ProviderType.Default)
            : await rig.Wallets.SaveProviderWalletsForAvatarByIdAsync(avatar.Id, withoutKeys, ProviderType.Default);

        Assert.False(saved.IsError, saved.Message);
        IProviderWallet stored = Assert.Single(rig.Store.WalletFiles[avatar.Id][Chain]);
        Assert.Equal("Renamed", stored.Name);
        Assert.Equal(wallet.PrivateKey, stored.PrivateKey);
    }

    [Theory]
    [MemberData(nameof(SyncAndAsync))]
    public async Task SavingAvatarDataKeepsTheWalletKeysAndTheVerificationToken(bool sync)
    {
        Rig rig = KeepsKeys();
        ProviderWallet wallet = Keyed(isDefault: true);
        Avatar avatar = rig.Seed(wallet);

        var saved = sync ? rig.Avatars.SaveData("colour", "green", avatar.Id) : await rig.Avatars.SaveDataAsync("colour", "green", avatar.Id);

        Assert.False(saved.IsError, saved.Message);
        Assert.Equal("green", rig.Store.Avatars[avatar.Id].MetaData["colour"]?.ToString());
        Assert.Equal(wallet.PrivateKey, rig.Store.Wallet(avatar.Id, wallet.WalletId).PrivateKey);
        Assert.Equal(avatar.VerificationToken, rig.Store.Avatars[avatar.Id].VerificationToken);
    }

    [Theory]
    [MemberData(nameof(SyncAndAsync))]
    public async Task InTheLegacyModeASaveKeepsThePendingResetInEveryStoreAndLeavesTheCallersCopyWithoutIt(bool sync)
    {
        (Rig rig, Store replica, Avatar avatar) = LegacyWithSession(ProviderCategory.StorageAndNetwork);
        DateTime expires = DateTime.UtcNow.AddHours(1);
        foreach (Store store in new[] { rig.Store, replica })
        {
            store.Avatars[avatar.Id].ResetToken = "pending-reset";
            store.Avatars[avatar.Id].ResetTokenExpires = expires;
        }
        IAvatar hidden = rig.Avatars.HideAuthDetails(Store.Copy(rig.Store.Avatars[avatar.Id]), true, true, true, true);
        hidden.FirstName = "Renamed";

        var saved = await rig.SaveAvatar(hidden, sync);

        Assert.False(saved.IsError, saved.Message);
        Assert.Null(hidden.ResetToken);
        Assert.Null(hidden.ResetTokenExpires);
        foreach (Store store in new[] { rig.Store, replica })
        {
            Assert.Equal("Renamed", store.Avatars[avatar.Id].FirstName);
            Assert.Equal("pending-reset", store.Avatars[avatar.Id].ResetToken);
            Assert.Equal(expires, store.Avatars[avatar.Id].ResetTokenExpires);
        }
    }

    // In the Legacy mode every store is given the avatar itself, so what was hidden from the caller has to be put back first.
    [Theory]
    [MemberData(nameof(SyncAndAsync))]
    public async Task InTheLegacyModeASaveOfAHiddenCopyKeepsTheStoredSessionsAndVerificationTokenInEveryStore(bool sync)
    {
        foreach (ProviderCategory category in new[] { ProviderCategory.StorageAndNetwork, ProviderCategory.StorageLocalAndNetwork })
        {
            (Rig rig, Store replica, Avatar avatar) = LegacyWithSession(category);
            IAvatar hidden = rig.Avatars.HideAuthDetails(Store.Copy(avatar), true, true, true, true);
            hidden.FirstName = "Renamed";

            var saved = await rig.SaveAvatar(hidden, sync);

            Assert.False(saved.IsError, saved.Message);
            foreach (IAvatar stored in new[] { rig.Store.Avatars[avatar.Id], replica.Avatars[avatar.Id] })
            {
                Assert.Equal("Renamed", stored.FirstName);
                Assert.Equal(avatar.Password, stored.Password);
                Assert.Equal(avatar.VerificationToken, stored.VerificationToken);
                Assert.Equal(avatar.RefreshToken, stored.RefreshToken);
                Assert.Equal(avatar.RefreshToken, Assert.Single(stored.RefreshTokens).Token);
            }
            Assert.Equal(avatar.ProviderWallets[Chain][0].PrivateKey, Assert.Single(replica.Wallets(avatar.Id)).PrivateKey);
            Assert.Null(hidden.VerificationToken);
            Assert.Null(hidden.RefreshToken);
        }
    }

    [Theory]
    [MemberData(nameof(SyncAndAsync))]
    public async Task InTheLegacyModeATokenThatWasShownAndThenClearedStaysCleared(bool sync)
    {
        (Rig rig, Store replica, Avatar avatar) = LegacyWithSession(ProviderCategory.StorageAndNetwork);
        IAvatar shown = rig.Avatars.HideAuthDetails(Store.Copy(avatar), true, true, false, false);
        shown.VerificationToken = null;
        shown.RefreshToken = null;
        shown.RefreshTokens = new List<RefreshToken>();

        var saved = await rig.SaveAvatar(shown, sync);

        Assert.False(saved.IsError, saved.Message);
        foreach (IAvatar stored in new[] { rig.Store.Avatars[avatar.Id], replica.Avatars[avatar.Id] })
        {
            Assert.Null(stored.VerificationToken);
            Assert.Null(stored.RefreshToken);
            Assert.Empty(stored.RefreshTokens);
        }
    }

    [Theory]
    [MemberData(nameof(SyncAndAsync))]
    public async Task InTheLegacyModeASaveThatCouldBlankASessionIsRefusedWhenTheStoreCannotBeRead(bool sync)
    {
        (Rig rig, Store replica, Avatar avatar) = LegacyWithSession(ProviderCategory.StorageAndNetwork);
        IAvatar hidden = rig.Avatars.HideAuthDetails(Store.Copy(avatar), hidePassword: false, hideRefreshTokens: true);
        rig.Store.AvatarsUnreadable = true;

        var saved = await rig.SaveAvatar(hidden, sync);

        Assert.True(saved.IsError);
        Assert.Equal(SaveUnavailable, saved.ErrorCode);
        Assert.Empty(rig.Store.Saves);
        Assert.Empty(replica.Saves);
        Assert.Equal(avatar.RefreshToken, rig.Store.Avatars[avatar.Id].RefreshToken);
    }

    private static (Rig Rig, Store Replica, Avatar Avatar) LegacyWithSession(ProviderCategory category)
    {
        var replica = new Store(ProviderType.SQLLiteDBOASIS, ProviderCategory.StorageLocalAndNetwork);
        var rig = new Rig(HyperDriveModes.Legacy, new Store(ProviderType.MongoDBOASIS, category), replica);
        Avatar avatar = rig.Seed(Keyed(isDefault: true));
        avatar.Password = PasswordHash;
        avatar.RefreshToken = "refresh-" + avatar.Id.ToString("N");
        avatar.RefreshTokens = new List<RefreshToken> { new() { Token = avatar.RefreshToken, Created = DateTime.UtcNow, Expires = DateTime.UtcNow.AddDays(7) } };
        rig.Store.Avatars[avatar.Id] = Store.Copy(avatar);
        replica.Avatars[avatar.Id] = Store.Copy(avatar);
        return (rig, replica, avatar);
    }

    private static readonly string PasswordHash = BCrypt.Net.BCrypt.HashPassword("correct horse battery", 4);

    [Fact]
    public void KeepReturnsTheSameWalletsWhenNoKeyWouldBeLost()
    {
        ProviderWallet keyed = Keyed(), watched = new() { WalletId = Guid.NewGuid(), WalletAddress = "watched" };
        var wallets = new WalletMap { [Chain] = new List<IProviderWallet> { keyed, watched } };

        Assert.Same(wallets, StoredWalletKeys.Keep(wallets, Store.Copy(wallets)));
        Assert.Same(wallets, StoredWalletKeys.Keep(wallets, null));
        Assert.Null(StoredWalletKeys.Keep((WalletMap)null!, wallets));
    }

    [Fact]
    public void KeepNeverReplacesAKeyThatWasSupplied()
    {
        ProviderWallet stored = Keyed();
        IProviderWallet supplied = AvatarAuthResponse.DetachWallet(stored);
        supplied.PrivateKey = "a-new-encrypted-key";
        var wallets = new WalletMap { [Chain] = new List<IProviderWallet> { supplied } };

        Assert.Same(wallets, StoredWalletKeys.Keep(wallets, new WalletMap { [Chain] = new List<IProviderWallet> { stored } }));
    }

    [Fact]
    public void AKeyCountsAsStoredOnlyWhenItIsExactlyTheSameKeyForTheSameWallet()
    {
        ProviderWallet wallet = Keyed();
        var stored = Store.Copy(new WalletMap { [Chain] = new List<IProviderWallet> { wallet } });

        Assert.True(StoredWalletKeys.Holds(stored, wallet));
        Assert.False(StoredWalletKeys.Holds(null, wallet));
        stored[Chain][0].PrivateKey = wallet.PrivateKey.ToUpperInvariant();
        Assert.False(StoredWalletKeys.Holds(stored, wallet));
        stored[Chain][0].PrivateKey = wallet.PrivateKey;
        stored[Chain][0].WalletId = Guid.NewGuid();
        Assert.False(StoredWalletKeys.Holds(stored, wallet));
    }

    [Theory]
    [MemberData(nameof(SyncAndAsync))]
    public async Task AStoreThatDoesNotHaveTheAvatarHoldsNoKeysAndAnyOtherFailureIsAnError(bool sync)
    {
        var store = new Store(ProviderType.MongoDBOASIS, ProviderCategory.StorageAndNetwork);

        var missing = await StoredWalletKeys.ReadAsync(store.Provider.Object, Guid.NewGuid(), fromWalletStore: true, 5, sync);
        store.AvatarsUnreadable = true;
        var unreadable = await StoredWalletKeys.ReadAsync(store.Provider.Object, Guid.NewGuid(), fromWalletStore: true, 5, sync);

        Assert.False(missing.IsError, missing.Message);
        Assert.Empty(missing.Result);
        Assert.True(unreadable.IsError);
    }
}
