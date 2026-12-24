using Moq;
using NextGenSoftware.OASIS.API.Core.Enums;
using NextGenSoftware.OASIS.API.Core.Helpers;
using NextGenSoftware.OASIS.API.Core.Helpers.Crypto;
using NextGenSoftware.OASIS.API.Core.Holons;
using NextGenSoftware.OASIS.API.Core.Interfaces;
using NextGenSoftware.OASIS.API.Core.Managers;
using NextGenSoftware.OASIS.API.Core.Objects;
using NextGenSoftware.OASIS.API.DNA;
using NextGenSoftware.OASIS.Common;
using NextGenSoftware.Utilities;

namespace NextGenSoftware.OASIS.API.Core.UnitTests;

// Linking a wallet address to an avatar (the route used before minting to a buyer's own wallet) and the
// rule that a wallet linked by address alone can receive but never sign.
public sealed class WalletLinkAddressTests
{
    private const string SolA = "11111111111111111111111111111111";
    private const string SolB = "So11111111111111111111111111111111111111112";

    private sealed class Rig
    {
        public Mock<IOASISStorageProvider> Provider = new();
        public KeyManager Keys = null!;
        public WalletManager Wallets = null!;
        public int WalletSaves, AvatarSaves;
        public Dictionary<Guid, IAvatar> Avatars = new();
        // Ids of the wallets that held a key in the last wallet save. Key generation clears the key on the wallet it
        // returns (the same object the avatar holds) after saving, so a test checks the saved state.
        public HashSet<Guid> KeyedWalletsAtLastSave = new();
    }

    private static Rig NewRig()
    {
        var rig = new Rig();
        rig.Provider.As<NextGenSoftware.OASIS.API.Core.Interfaces.IPrivateAccountStore>();
        var provider = rig.Provider;
        provider.SetupAllProperties();
        var local = provider.As<IOASISLocalStorageProvider>(); provider.As<NextGenSoftware.OASIS.API.Core.Interfaces.IPrivateAccountStore>(); // a private local store, as SQLite is
        provider.Object.ProviderType = new EnumValue<ProviderType>(ProviderType.SQLLiteDBOASIS);
        provider.Object.ProviderCategory = new EnumValue<ProviderCategory>(ProviderCategory.StorageLocal);
        provider.Object.ProviderName = "link-address-test";
        provider.Object.IsProviderActivated = true;
        provider.Setup(p => p.ActivateProvider()).Returns(new OASISResult<bool>(true));
        local.Setup(p => p.SaveProviderWalletsForAvatarById(It.IsAny<Guid>(), It.IsAny<Dictionary<ProviderType, List<IProviderWallet>>>()))
            .Returns((Guid id, Dictionary<ProviderType, List<IProviderWallet>> wallets) =>
            {
                rig.WalletSaves++;
                rig.KeyedWalletsAtLastSave = wallets.Values.SelectMany(l => l).Where(w => w != null && !WalletManager.IsAddressOnlyWallet(w)).Select(w => w.Id).ToHashSet();
                return new OASISResult<bool>(true);
            });
        local.Setup(p => p.LoadProviderWalletsForAvatarById(It.IsAny<Guid>()))
            .Returns((Guid id) => new OASISResult<Dictionary<ProviderType, List<IProviderWallet>>>(rig.Avatars.TryGetValue(id, out var a) ? a.ProviderWallets : new()));
        local.Setup(p => p.LoadProviderWalletsForAvatarByIdAsync(It.IsAny<Guid>()))
            .ReturnsAsync((Guid id) => new OASISResult<Dictionary<ProviderType, List<IProviderWallet>>>(rig.Avatars.TryGetValue(id, out var a) ? a.ProviderWallets : new()));
        provider.Setup(p => p.SaveAvatar(It.IsAny<IAvatar>()))
            .Returns((IAvatar a) => { rig.AvatarSaves++; rig.Avatars[a.Id] = a; return new OASISResult<IAvatar>(a); });
        provider.Setup(p => p.SaveAvatarAsync(It.IsAny<IAvatar>()))
            .ReturnsAsync((IAvatar a) => { rig.AvatarSaves++; rig.Avatars[a.Id] = a; return new OASISResult<IAvatar>(a); });
        provider.Setup(p => p.LoadAvatar(It.IsAny<Guid>(), It.IsAny<int>()))
            .Returns((Guid id, int v) => rig.Avatars.TryGetValue(id, out var a) ? new OASISResult<IAvatar>(a) : new OASISResult<IAvatar> { IsError = true, Message = "not found" });
        provider.Setup(p => p.LoadAvatarAsync(It.IsAny<Guid>(), It.IsAny<int>()))
            .ReturnsAsync((Guid id, int v) => rig.Avatars.TryGetValue(id, out var a) ? new OASISResult<IAvatar>(a) : new OASISResult<IAvatar> { IsError = true, Message = "not found" });
        provider.Setup(p => p.LoadAvatarByPublicKey(It.IsAny<string>(), It.IsAny<int>()))
            .Returns((string key, int v) => AvatarPublicKeyOwner.Resolve(rig.Avatars.Values, key));
        provider.Setup(p => p.LoadAvatarByEmail(It.IsAny<string>(), It.IsAny<int>()))
            .Returns((string email, int v) => rig.Avatars.Values.FirstOrDefault(a => a.Email == email) is IAvatar a ? new OASISResult<IAvatar>(a) : new OASISResult<IAvatar> { IsError = true, Message = "not found" });
        var dna = new OASISDNA();
        dna.OASIS.StorageProviders = new StorageProviderSettings { LogSwitchingProviders = false };
        dna.OASIS.Security ??= new SecuritySettings();
        dna.OASIS.Security.OASISProviderPrivateKeys = new EncryptionSettings { Rijndael256EncryptionEnabled = true, Rijndael256Key = new string('k', 32) };
        var providers = new ProviderManager(null, dna) { IsAutoFailOverEnabled = false, IsAutoLoadBalanceEnabled = false };
        providers.RegisterProvider(provider.Object);
        var chain = new Mock<IOASISBlockchainStorageProvider>();
        chain.SetupAllProperties();
        chain.Object.ProviderType = new EnumValue<ProviderType>(ProviderType.SolanaOASIS);
        chain.Object.ProviderCategory = new EnumValue<ProviderCategory>(ProviderCategory.Blockchain);
        chain.Object.ProviderName = "link-address-chain";
        chain.Setup(p => p.GenerateKeyPair()).Returns(() => new OASISResult<IKeyPairAndWallet>(KeyHelper.GenerateKeyValuePairAndWalletAddress()));
        providers.RegisterProvider(chain.Object);
        Assert.False(providers.SetAndActivateCurrentStorageProvider(provider.Object).IsError);
        rig.Keys = new KeyManager(null, dna, providers);
        rig.Wallets = new WalletManager(null, dna, providers);
        return rig;
    }

    private static Avatar NewAvatar(Rig rig, params ProviderWallet[] wallets)
    {
        var avatar = new Avatar { Id = Guid.NewGuid(), Username = "buyer-" + Guid.NewGuid().ToString("N"), Email = Guid.NewGuid().ToString("N") + "@example.test" };
        rig.Avatars[avatar.Id] = avatar;
        if (wallets.Length > 0)
            avatar.ProviderWallets[ProviderType.SolanaOASIS] = wallets.Cast<IProviderWallet>().ToList();
        return avatar;
    }

    [Fact]
    public void LinkingAnAddressAlreadyLinkedToTheSameAvatarSucceedsWithTheExistingWalletAndSavesNothing()
    {
        var rig = NewRig();
        var existing = new ProviderWallet { Id = Guid.NewGuid(), WalletAddress = SolA, IsDefaultWallet = true };
        var avatar = NewAvatar(rig, existing);

        var result = rig.Keys.LinkProviderWalletAddressToAvatar(Guid.Empty, avatar, ProviderType.SolanaOASIS, SolA);

        Assert.False(result.IsError, result.Message);
        Assert.Same(existing, result.Result);
        Assert.Single(avatar.ProviderWallets[ProviderType.SolanaOASIS]);
        Assert.Equal(0, rig.WalletSaves);
    }

    [Fact]
    public void LinkingTheSameAddressTwiceIsIdempotent()
    {
        var rig = NewRig();
        var avatar = NewAvatar(rig);

        var first = rig.Keys.LinkProviderWalletAddressToAvatar(Guid.Empty, avatar, ProviderType.SolanaOASIS, SolA);
        var second = rig.Keys.LinkProviderWalletAddressToAvatar(Guid.Empty, avatar, ProviderType.SolanaOASIS, SolA);

        Assert.False(first.IsError, first.Message);
        Assert.False(second.IsError, second.Message);
        Assert.Equal(first.Result.Id, second.Result.Id);
        Assert.Single(avatar.ProviderWallets[ProviderType.SolanaOASIS]);
    }

    // A wallet linked by address alone proves nothing, so it never becomes the default, even when the avatar has
    // no default for the provider (the Founders site links a payer's address to the avatar for an unverified email).
    [Fact]
    public void AnAddressOnlyWalletLinkedByTheOwnerIsNeverTheDefaultEvenWithNoDefault()
    {
        var rig = NewRig();
        var avatar = NewAvatar(rig);

        var first = rig.Keys.LinkProviderWalletAddressToAvatar(Guid.Empty, avatar, ProviderType.SolanaOASIS, SolA);
        var second = rig.Keys.LinkProviderWalletAddressToAvatar(Guid.Empty, avatar, ProviderType.SolanaOASIS, SolB);

        Assert.False(first.IsError, first.Message);
        Assert.False(second.IsError, second.Message);
        Assert.False(first.Result.IsDefaultWallet);
        Assert.False(second.Result.IsDefaultWallet);
        var wallets = avatar.ProviderWallets[ProviderType.SolanaOASIS];
        Assert.Equal(2, wallets.Count);
        Assert.DoesNotContain(wallets, w => w.IsDefaultWallet);
    }

    [Fact]
    public void ALinkedAddressNeverReplacesAnExistingDefault()
    {
        var rig = NewRig();
        var keyed = new ProviderWallet { Id = Guid.NewGuid(), WalletAddress = SolA, PrivateKey = "enc", IsDefaultWallet = true };
        var avatar = NewAvatar(rig, keyed);

        var result = rig.Keys.LinkProviderWalletAddressToAvatar(Guid.Empty, avatar, ProviderType.SolanaOASIS, SolB);

        Assert.False(result.IsError, result.Message);
        Assert.False(result.Result.IsDefaultWallet);
        Assert.Same(keyed, Assert.Single(avatar.ProviderWallets[ProviderType.SolanaOASIS], w => w.IsDefaultWallet));
    }

    // The normal way an avatar gets a keyed wallet: OASIS generates the key pair. It still becomes the default when
    // the avatar has none for the provider, also when address-only wallets are already linked.
    [Fact]
    public void AKeyedWalletGeneratedTheNormalWayBecomesTheDefault()
    {
        var rig = NewRig();
        var avatar = NewAvatar(rig);

        var generated = rig.Keys.GenerateKeyPairWithWalletAddressAndLinkProviderKeysToAvatar(avatar, ProviderType.SolanaOASIS);

        Assert.False(generated.IsError, generated.Message);
        var wallet = Assert.Single(avatar.ProviderWallets[ProviderType.SolanaOASIS]);
        Assert.True(wallet.IsDefaultWallet);
        Assert.Contains(wallet.Id, rig.KeyedWalletsAtLastSave);
    }

    [Fact]
    public void AKeyedWalletGeneratedAfterALinkedAddressBecomesTheOnlyDefault()
    {
        var rig = NewRig();
        var avatar = NewAvatar(rig);
        Assert.False(rig.Keys.LinkProviderWalletAddressToAvatar(Guid.Empty, avatar, ProviderType.SolanaOASIS, SolA).IsError);

        var generated = rig.Keys.GenerateKeyPairWithWalletAddressAndLinkProviderKeysToAvatar(avatar, ProviderType.SolanaOASIS);

        Assert.False(generated.IsError, generated.Message);
        var wallets = avatar.ProviderWallets[ProviderType.SolanaOASIS];
        Assert.Equal(2, wallets.Count);
        var def = Assert.Single(wallets, w => w.IsDefaultWallet);
        Assert.NotEqual(SolA, def.WalletAddress);
        Assert.Contains(def.Id, rig.KeyedWalletsAtLastSave);
    }

    // A secp256k1 test key in compressed WIF (base58) form, which the private-key link reads.
    private const string PrivateKeyWif = "KxGfQqFtnmVkPnoVtt28kYushSWNFjrPfgZbmdmuebiuy7WeCrH2";

    // A Solana secret key made from the public example key of the web3.js documentation. It holds nothing.
    private const string SolanaSecretKey = "2XAnC1UuoiLJxbjCq2YxSWfyGSLTGtSCqNpGpMgspYeFh35r4CCqCLNGZA7N1LoyxoXnXXyCwcqkQud8pa5QriQC";

    // ImportWalletUsingPrivateKeyByEmail must look the avatar up by email (it used the username lookup).
    [Fact]
    public void ImportingAPrivateKeyByEmailLinksAKeyedWalletToTheAvatarWithThatEmail()
    {
        var rig = NewRig();
        var avatar = NewAvatar(rig);

        var result = rig.Wallets.ImportWalletUsingPrivateKeyByEmail(avatar.Email, SolanaSecretKey, ProviderType.SolanaOASIS);

        Assert.False(result.IsError, result.Message);
        var wallet = Assert.Single(avatar.ProviderWallets[ProviderType.SolanaOASIS]);
        Assert.Contains(wallet.Id, rig.KeyedWalletsAtLastSave);
    }

    // A Wizard linking a key for another avatar never makes it that avatar's default, even when it has none.
    [Fact]
    public void AKeyLinkedByAWizardForAnotherAvatarIsNeverTheDefault()
    {
        var rig = NewRig();
        var avatar = NewAvatar(rig);

        var result = rig.Keys.LinkProviderPrivateKeyToAvatarById(Guid.Empty, avatar.Id, ProviderType.SolanaOASIS, SolanaSecretKey, linkedOnBehalfOfAnotherAvatar: true);

        Assert.False(result.IsError, result.Message);
        var wallet = Assert.Single(avatar.ProviderWallets[ProviderType.SolanaOASIS]);
        Assert.Contains(wallet.Id, rig.KeyedWalletsAtLastSave);
        Assert.False(wallet.IsDefaultWallet);
    }

    [Fact]
    public void AKeyLinkedByTheOwnerWithNoDefaultBecomesTheDefault()
    {
        var rig = NewRig();
        var avatar = NewAvatar(rig);

        var result = rig.Keys.LinkProviderPrivateKeyToAvatarById(Guid.Empty, avatar.Id, ProviderType.SolanaOASIS, SolanaSecretKey);

        Assert.False(result.IsError, result.Message);
        var wallet = Assert.Single(avatar.ProviderWallets[ProviderType.SolanaOASIS]);
        Assert.True(wallet.IsDefaultWallet);
    }

    [Fact]
    public void LinkingNeverRewritesTheAddressOfTheDefaultWallet()
    {
        var rig = NewRig();
        var def = new ProviderWallet { Id = Guid.NewGuid(), WalletAddress = SolA, IsDefaultWallet = true };
        var avatar = NewAvatar(rig, def);

        var result = rig.Keys.LinkProviderWalletAddressToAvatar(def.Id, avatar, ProviderType.SolanaOASIS, SolB);

        Assert.True(result.IsError);
        Assert.Equal(SolA, def.WalletAddress);
        Assert.Equal(0, rig.WalletSaves);
    }

    [Theory]
    [InlineData("not-a-solana-address")]
    [InlineData("0OIl")]                       // characters outside base58
    [InlineData("3yZe7d")]                     // base58 but not 32 bytes
    [InlineData("")]
    public void InvalidSolanaAddressIsRefusedWithAnError(string address)
    {
        var rig = NewRig();
        var avatar = NewAvatar(rig);

        var result = rig.Keys.LinkProviderWalletAddressToAvatar(Guid.Empty, avatar, ProviderType.SolanaOASIS, address);

        Assert.True(result.IsError);
        Assert.False(string.IsNullOrWhiteSpace(result.Message));
        Assert.False(avatar.ProviderWallets.ContainsKey(ProviderType.SolanaOASIS) && avatar.ProviderWallets[ProviderType.SolanaOASIS].Count > 0);
        Assert.Equal(0, rig.WalletSaves);
    }

    // The stored address is compared byte for byte (mint recipient check, idempotent link) and sent to the chain
    // as stored, so a Solana address with whitespace around or inside it is refused, not trimmed or decoded leniently.
    [Theory]
    [InlineData(" " + SolB)]
    [InlineData(SolB + " ")]
    [InlineData("\t" + SolB + "\n")]
    public void SolanaAddressWithWhitespaceIsRefusedWithAnError(string address)
    {
        var rig = NewRig();
        var avatar = NewAvatar(rig);

        var result = rig.Keys.LinkProviderWalletAddressToAvatar(Guid.Empty, avatar, ProviderType.SolanaOASIS, address);

        Assert.True(result.IsError);
        Assert.False(avatar.ProviderWallets.ContainsKey(ProviderType.SolanaOASIS) && avatar.ProviderWallets[ProviderType.SolanaOASIS].Count > 0);
        Assert.Equal(0, rig.WalletSaves);
    }

    [Fact]
    public void AddressLinkedToAnotherAvatarIsStillLinkable()
    {
        // Kept on purpose: a link by address proves no ownership, so first-come uniqueness across avatars would let
        // anyone squat another person's address. Uniqueness is checked within one avatar only.
        var rig = NewRig();
        var first = NewAvatar(rig);
        var second = NewAvatar(rig);

        Assert.False(rig.Keys.LinkProviderWalletAddressToAvatar(Guid.Empty, first, ProviderType.SolanaOASIS, SolA).IsError);
        Assert.False(rig.Keys.LinkProviderWalletAddressToAvatar(Guid.Empty, second, ProviderType.SolanaOASIS, SolA).IsError);
    }

    [Fact]
    public void MovingAnAddressOntoASecondWalletOfTheSameAvatarIsRefusedWithAnAccurateMessage()
    {
        var rig = NewRig();
        var holder = new ProviderWallet { Id = Guid.NewGuid(), WalletAddress = SolA, IsDefaultWallet = true };
        var other = new ProviderWallet { Id = Guid.NewGuid(), WalletAddress = SolB };
        var avatar = NewAvatar(rig, holder, other);

        var result = rig.Keys.LinkProviderWalletAddressToAvatar(other.Id, avatar, ProviderType.SolanaOASIS, SolA);

        Assert.True(result.IsError);
        Assert.Equal(SolB, other.WalletAddress);
        Assert.Equal(0, rig.WalletSaves);
        // The check is per avatar; the message must not claim a per-provider (cross-avatar) uniqueness that is not enforced.
        Assert.DoesNotContain("unique per provider", result.Message);
        Assert.Contains("other avatars may link the same address", result.Message);
    }

    [Fact]
    public void AddressOnlyWalletsAreRecognisedAndWalletsWithKeysAreNot()
    {
        Assert.True(WalletManager.IsAddressOnlyWallet(new ProviderWallet { WalletAddress = SolA }));
        Assert.False(WalletManager.IsAddressOnlyWallet(new ProviderWallet { WalletAddress = SolA, PrivateKey = "enc" }));
        Assert.False(WalletManager.IsAddressOnlyWallet(new ProviderWallet { WalletAddress = SolA, SecretRecoveryPhrase = "enc" }));
    }

    [Fact]
    public void AddressOnlySenderIsRefusedWithoutExplicitCredentialsAndAllowedWithThem()
    {
        var wallets = new Dictionary<ProviderType, List<IProviderWallet>>
        {
            [ProviderType.SolanaOASIS] = new() { new ProviderWallet { WalletAddress = SolA }, new ProviderWallet { WalletAddress = SolB, PrivateKey = "enc" } }
        };

        var refused = WalletManager.CheckSenderCanSign(wallets, ProviderType.SolanaOASIS, SolA, null, null);
        Assert.True(refused.IsError);
        Assert.Equal(WalletManager.AddressOnlyWalletErrorCode, refused.ErrorCode);
        Assert.False(WalletManager.CheckSenderCanSign(wallets, ProviderType.SolanaOASIS, SolB, null, null).IsError);
        Assert.False(WalletManager.CheckSenderCanSign(wallets, ProviderType.SolanaOASIS, SolA, "explicit-key", null).IsError);
        Assert.False(WalletManager.CheckSenderCanSign(wallets, ProviderType.SolanaOASIS, SolA, null, "explicit words").IsError);
    }

    private static WalletManager NewWalletManager(Guid avatarId, Dictionary<ProviderType, List<IProviderWallet>>? stored, string? loadError = null)
    {
        var loaded = loadError == null
            ? new OASISResult<Dictionary<ProviderType, List<IProviderWallet>>>(stored)
            : new OASISResult<Dictionary<ProviderType, List<IProviderWallet>>> { IsError = true, Message = loadError };
        var provider = new Mock<IOASISStorageProvider>();
        provider.SetupAllProperties();
        var local = provider.As<IOASISLocalStorageProvider>(); provider.As<NextGenSoftware.OASIS.API.Core.Interfaces.IPrivateAccountStore>(); // a private local store, as SQLite is
        provider.Object.ProviderType = new EnumValue<ProviderType>(ProviderType.SQLLiteDBOASIS);
        provider.Object.ProviderCategory = new EnumValue<ProviderCategory>(ProviderCategory.StorageLocal);
        provider.Object.ProviderName = "address-only-send-test";
        provider.Object.IsProviderActivated = true;
        provider.Setup(p => p.ActivateProvider()).Returns(new OASISResult<bool>(true));
        local.Setup(p => p.LoadProviderWalletsForAvatarById(avatarId)).Returns(loaded);
        local.Setup(p => p.LoadProviderWalletsForAvatarByIdAsync(avatarId)).ReturnsAsync(loaded);
        var dna = new OASISDNA();
        dna.OASIS.StorageProviders = new StorageProviderSettings { LogSwitchingProviders = false };
        var providers = new ProviderManager(null, dna) { IsAutoFailOverEnabled = false, IsAutoLoadBalanceEnabled = false };
        providers.RegisterProvider(provider.Object);
        Assert.False(providers.SetAndActivateCurrentStorageProvider(provider.Object).IsError);
        return new WalletManager(null, dna, providers);
    }

    [Fact]
    public async Task StoredAddressOnlyWalletCannotSignThroughTheSenderGuardSyncOrAsync()
    {
        var avatarId = Guid.NewGuid();
        var stored = new Dictionary<ProviderType, List<IProviderWallet>>
        {
            [ProviderType.SolanaOASIS] = new() { new ProviderWallet { WalletAddress = SolA, IsDefaultWallet = true, AvatarId = avatarId } }
        };
        var manager = NewWalletManager(avatarId, stored);

        var asyncResult = await manager.RequireSenderCanSignAsync(avatarId, ProviderType.SolanaOASIS, SolA, null, null);
        var syncResult = manager.RequireSenderCanSign(avatarId, ProviderType.SolanaOASIS, SolA, null, null);

        Assert.True(asyncResult.IsError); Assert.Equal(WalletManager.AddressOnlyWalletErrorCode, asyncResult.ErrorCode);
        Assert.True(syncResult.IsError); Assert.Equal(WalletManager.AddressOnlyWalletErrorCode, syncResult.ErrorCode);
    }

    [Fact]
    public async Task SenderGuardRefusesTheSendWhenTheAvatarsWalletsCannotBeLoaded()
    {
        var avatarId = Guid.NewGuid();
        var manager = NewWalletManager(avatarId, null, "wallet store unavailable");

        var asyncResult = await manager.RequireSenderCanSignAsync(avatarId, ProviderType.SolanaOASIS, SolA, null, null);
        var syncResult = manager.RequireSenderCanSign(avatarId, ProviderType.SolanaOASIS, SolA, null, null);

        // Without the stored wallets the guard cannot tell whether the sender is a watch-only wallet, so it must not allow the send.
        Assert.True(asyncResult.IsError);
        Assert.False(asyncResult.Result);
        Assert.True(syncResult.IsError);
        Assert.False(syncResult.Result);
    }

    [Fact]
    public async Task BoundNftAndTokenSendsRefuseAnAddressOnlyWalletWithAnOASISResultError()
    {
        var avatarId = Guid.NewGuid();
        var wallet = new ProviderWallet { Id = Guid.NewGuid(), WalletId = Guid.NewGuid(), AvatarId = avatarId, WalletAddress = SolA, IsDefaultWallet = true, ProviderType = ProviderType.SolanaOASIS };
        var stored = new Dictionary<ProviderType, List<IProviderWallet>> { [ProviderType.SolanaOASIS] = new() { wallet } };
        var manager = NewWalletManager(avatarId, stored);
        var binding = typeof(WalletManager).GetNestedType("WalletSendBinding", System.Reflection.BindingFlags.NonPublic)!;
        var bound = Activator.CreateInstance(binding, avatarId, wallet.WalletId, ProviderType.SolanaOASIS, SolA, (string?)null)!;
        var resolve = typeof(WalletManager).GetMethod("ResolveBoundSignerAsync", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance)!;

        var task = (Task<OASISResult<IProviderWallet>>)resolve.Invoke(manager, new object[] { bound, false, true })!;
        var result = await task;

        Assert.True(result.IsError);
        Assert.Equal(WalletManager.AddressOnlyWalletErrorCode, result.ErrorCode);
        Assert.Null(result.Result);
        // SendBoundNFTAsync and SendBoundTokenAsync both resolve their signer through this single method.
    }

    // The Ethereum address of PrivateKeyWif, and the public key as the Ethereum providers store it.
    private static (string PublicKey, string Address) DerivedIdentity()
    {
        ChainIdentity identity = ChainAddress.FromPrivateKey(ProviderType.EthereumOASIS, PrivateKeyWif, NBitcoin.Network.Main);
        Assert.StartsWith("0x", identity.Address);
        return (identity.PublicKey, identity.Address);
    }

    // The owner links an address watch-only first and proves control later by linking the key for it: the watch-only
    // wallet is upgraded to a proven one (the key stored encrypted), not refused as a duplicate.
    [Fact]
    public void LinkingTheKeyForAnAddressTheAvatarLinkedWatchOnlyUpgradesThatWalletToProven()
    {
        var rig = NewRig();
        var avatar = NewAvatar(rig);
        var (publicKey, address) = DerivedIdentity();
        var watchOnly = rig.Keys.LinkProviderWalletAddressToAvatar(Guid.Empty, avatar, ProviderType.EthereumOASIS, address);
        Assert.False(watchOnly.IsError, watchOnly.Message);

        var proven = rig.Keys.LinkProviderPrivateKeyToAvatarById(Guid.Empty, avatar.Id, ProviderType.EthereumOASIS, PrivateKeyWif);

        Assert.False(proven.IsError, proven.Message);
        var wallet = Assert.Single(rig.Avatars[avatar.Id].ProviderWallets[ProviderType.EthereumOASIS]);
        Assert.Equal(watchOnly.Result.Id, wallet.Id);
        Assert.Equal(address, wallet.WalletAddress);
        Assert.Equal(publicKey, wallet.PublicKey);
        Assert.Contains(wallet.Id, rig.KeyedWalletsAtLastSave);
        Assert.NotEqual(PrivateKeyWif, wallet.PrivateKey);
        Assert.True(wallet.IsDefaultWallet);
        Assert.Equal(wallet.Id, proven.Result.Id);
        Assert.Null(proven.Result.PrivateKey);
    }

    [Fact]
    public void AWizardProvingAWatchOnlyAddressForAnotherAvatarUpgradesItButNeverMakesItTheDefault()
    {
        var rig = NewRig();
        var avatar = NewAvatar(rig);
        var (_, address) = DerivedIdentity();
        Assert.False(rig.Keys.LinkProviderWalletAddressToAvatar(Guid.Empty, avatar, ProviderType.EthereumOASIS, address).IsError);

        var proven = rig.Keys.LinkProviderPrivateKeyToAvatarById(Guid.Empty, avatar.Id, ProviderType.EthereumOASIS, PrivateKeyWif, linkedOnBehalfOfAnotherAvatar: true);

        Assert.False(proven.IsError, proven.Message);
        var wallet = Assert.Single(rig.Avatars[avatar.Id].ProviderWallets[ProviderType.EthereumOASIS]);
        Assert.Contains(wallet.Id, rig.KeyedWalletsAtLastSave);
        Assert.False(wallet.IsDefaultWallet);
    }

    // Proof is per avatar: another avatar that linked the same address watch-only keeps its own, unproven link.
    [Fact]
    public void ProvingAnAddressLeavesAnotherAvatarsWatchOnlyLinkOfItSeparateAndUnproven()
    {
        var rig = NewRig();
        var owner = NewAvatar(rig);
        var other = NewAvatar(rig);
        var (_, address) = DerivedIdentity();
        Assert.False(rig.Keys.LinkProviderWalletAddressToAvatar(Guid.Empty, owner, ProviderType.EthereumOASIS, address).IsError);
        Assert.False(rig.Keys.LinkProviderWalletAddressToAvatar(Guid.Empty, other, ProviderType.EthereumOASIS, address).IsError);

        Assert.False(rig.Keys.LinkProviderPrivateKeyToAvatarById(Guid.Empty, owner.Id, ProviderType.EthereumOASIS, PrivateKeyWif).IsError);

        var othersWallet = Assert.Single(rig.Avatars[other.Id].ProviderWallets[ProviderType.EthereumOASIS]);
        Assert.True(WalletManager.IsAddressOnlyWallet(othersWallet));
        Assert.False(othersWallet.IsDefaultWallet);
    }

    [Fact]
    public void AKeyAlreadyProvenOnTheAvatarIsStillRefused()
    {
        var rig = NewRig();
        var avatar = NewAvatar(rig);
        Assert.False(rig.Keys.LinkProviderPrivateKeyToAvatarById(Guid.Empty, avatar.Id, ProviderType.EthereumOASIS, PrivateKeyWif).IsError);

        var again = rig.Keys.LinkProviderPrivateKeyToAvatarById(Guid.Empty, avatar.Id, ProviderType.EthereumOASIS, PrivateKeyWif);

        Assert.True(again.IsError);
        Assert.Single(avatar.ProviderWallets[ProviderType.EthereumOASIS]);
    }

    // A watch-only wallet linked by the same public key but another address is not upgraded: OASIS would have to
    // replace the address the avatar chose, so the link is refused and nothing is saved.
    [Fact]
    public void AWatchOnlyWalletWithTheSamePublicKeyButAnotherAddressIsNotRewritten()
    {
        var rig = NewRig();
        var avatar = NewAvatar(rig);
        var (publicKey, _) = DerivedIdentity();
        Assert.False(rig.Keys.LinkProviderPublicKeyToAvatar(Guid.Empty, avatar, ProviderType.EthereumOASIS, publicKey, "chosen-address").IsError);
        int saves = rig.WalletSaves;

        var result = rig.Keys.LinkProviderPrivateKeyToAvatarById(Guid.Empty, avatar.Id, ProviderType.EthereumOASIS, PrivateKeyWif);

        Assert.True(result.IsError);
        var wallet = Assert.Single(avatar.ProviderWallets[ProviderType.EthereumOASIS]);
        Assert.Equal("chosen-address", wallet.WalletAddress);
        Assert.True(WalletManager.IsAddressOnlyWallet(wallet));
        Assert.Equal(saves, rig.WalletSaves);
    }

    // Generating a key pair for another avatar (a Wizard acting on its behalf) links it the same way as linking a key
    // on its behalf: the wallet is never made that avatar's default.
    [Fact]
    public void AKeyPairAWizardGeneratesForAnotherAvatarIsNeverTheDefault()
    {
        var rig = NewRig();
        var avatar = NewAvatar(rig);

        var generated = rig.Keys.GenerateKeyPairWithWalletAddressAndLinkProviderKeysToAvatarById(avatar.Id, ProviderType.SolanaOASIS, linkedOnBehalfOfAnotherAvatar: true);

        Assert.False(generated.IsError, generated.Message);
        var wallet = Assert.Single(avatar.ProviderWallets[ProviderType.SolanaOASIS]);
        Assert.Contains(wallet.Id, rig.KeyedWalletsAtLastSave);
        Assert.False(wallet.IsDefaultWallet);
    }

    [Fact]
    public void AKeyAWizardImportsForAnotherAvatarIsNeverTheDefault()
    {
        var rig = NewRig();
        var avatar = NewAvatar(rig);

        var imported = rig.Wallets.ImportWalletUsingPrivateKeyById(avatar.Id, SolanaSecretKey, ProviderType.SolanaOASIS, linkedOnBehalfOfAnotherAvatar: true);

        Assert.False(imported.IsError, imported.Message);
        Assert.False(Assert.Single(avatar.ProviderWallets[ProviderType.SolanaOASIS]).IsDefaultWallet);
    }

    // A default-wallet lookup succeeds with no wallet (a warning) when the avatar has no default for the provider.
    // RequireDefaultWallet turns that into an OASISResult error, so a caller never reads a missing wallet.
    [Fact]
    public async Task RequireDefaultWalletRefusesAnAvatarWithNoDefaultWithAnOASISResultError()
    {
        var rig = NewRig();
        var avatar = NewAvatar(rig);
        Assert.False(rig.Keys.LinkProviderWalletAddressToAvatar(Guid.Empty, avatar, ProviderType.SolanaOASIS, SolA).IsError);

        var lookup = await rig.Wallets.GetAvatarDefaultWalletByIdAsync(avatar.Id, ProviderType.SolanaOASIS);
        var required = WalletManager.RequireDefaultWallet(lookup, avatar.Id.ToString(), ProviderType.SolanaOASIS);

        Assert.False(lookup.IsError);
        Assert.Null(lookup.Result);
        Assert.True(required.IsError);
        Assert.Null(required.Result);
        Assert.Contains("has no default wallet for provider SolanaOASIS", required.Message);
    }

    [Fact]
    public void RequireDefaultWalletKeepsALookupErrorAndPassesAFoundWallet()
    {
        var failed = WalletManager.RequireDefaultWallet(new OASISResult<IProviderWallet> { IsError = true, Message = "store down", ErrorCode = "STORE" }, "a", ProviderType.SolanaOASIS);
        Assert.True(failed.IsError);
        Assert.Contains("store down", failed.Message);
        Assert.Equal("STORE", failed.ErrorCode);

        Assert.True(WalletManager.RequireDefaultWallet(null, "a", ProviderType.SolanaOASIS).IsError);

        var wallet = new ProviderWallet { WalletAddress = SolA, IsDefaultWallet = true };
        var found = WalletManager.RequireDefaultWallet(new OASISResult<IProviderWallet>(wallet), "a", ProviderType.SolanaOASIS);
        Assert.False(found.IsError, found.Message);
        Assert.Same(wallet, found.Result);
    }
}
