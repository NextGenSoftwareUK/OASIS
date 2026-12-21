using Moq;
using NextGenSoftware.OASIS.API.Core.Enums;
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
        public int WalletSaves, AvatarSaves;
        public Dictionary<Guid, IAvatar> Avatars = new();
    }

    private static Rig NewRig()
    {
        var rig = new Rig();
        var provider = rig.Provider;
        provider.SetupAllProperties();
        var local = provider.As<IOASISLocalStorageProvider>();
        provider.Object.ProviderType = new EnumValue<ProviderType>(ProviderType.SQLLiteDBOASIS);
        provider.Object.ProviderCategory = new EnumValue<ProviderCategory>(ProviderCategory.StorageLocal);
        provider.Object.ProviderName = "link-address-test";
        provider.Object.IsProviderActivated = true;
        provider.Setup(p => p.ActivateProvider()).Returns(new OASISResult<bool>(true));
        local.Setup(p => p.SaveProviderWalletsForAvatarById(It.IsAny<Guid>(), It.IsAny<Dictionary<ProviderType, List<IProviderWallet>>>()))
            .Returns(() => { rig.WalletSaves++; return new OASISResult<bool>(true); });
        provider.Setup(p => p.SaveAvatar(It.IsAny<IAvatar>()))
            .Returns((IAvatar a) => { rig.AvatarSaves++; rig.Avatars[a.Id] = a; return new OASISResult<IAvatar>(a); });
        provider.Setup(p => p.SaveAvatarAsync(It.IsAny<IAvatar>()))
            .ReturnsAsync((IAvatar a) => { rig.AvatarSaves++; rig.Avatars[a.Id] = a; return new OASISResult<IAvatar>(a); });
        provider.Setup(p => p.LoadAvatar(It.IsAny<Guid>(), It.IsAny<int>()))
            .Returns((Guid id, int v) => rig.Avatars.TryGetValue(id, out var a) ? new OASISResult<IAvatar>(a) : new OASISResult<IAvatar> { IsError = true, Message = "not found" });
        provider.Setup(p => p.LoadAvatarAsync(It.IsAny<Guid>(), It.IsAny<int>()))
            .ReturnsAsync((Guid id, int v) => rig.Avatars.TryGetValue(id, out var a) ? new OASISResult<IAvatar>(a) : new OASISResult<IAvatar> { IsError = true, Message = "not found" });
        var dna = new OASISDNA();
        dna.OASIS.StorageProviders = new StorageProviderSettings { LogSwitchingProviders = false };
        var providers = new ProviderManager(null, dna) { IsAutoFailOverEnabled = false, IsAutoLoadBalanceEnabled = false };
        providers.RegisterProvider(provider.Object);
        Assert.False(providers.SetAndActivateCurrentStorageProvider(provider.Object).IsError);
        rig.Keys = new KeyManager(null, dna, providers);
        return rig;
    }

    private static Avatar NewAvatar(Rig rig, params ProviderWallet[] wallets)
    {
        var avatar = new Avatar { Id = Guid.NewGuid(), Username = "buyer" };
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

    [Fact]
    public void AddressOnlyLinksNeverBecomeTheDefaultWallet()
    {
        var rig = NewRig();
        var avatar = NewAvatar(rig);

        Assert.False(rig.Keys.LinkProviderWalletAddressToAvatar(Guid.Empty, avatar, ProviderType.SolanaOASIS, SolA).IsError);
        Assert.False(rig.Keys.LinkProviderWalletAddressToAvatar(Guid.Empty, avatar, ProviderType.SolanaOASIS, SolB).IsError);

        var wallets = avatar.ProviderWallets[ProviderType.SolanaOASIS];
        Assert.Equal(2, wallets.Count);
        // An address-only wallet cannot sign, so it never becomes the default, first link or not. Only a wallet
        // holding a key that the avatar linked or generated itself becomes the default.
        Assert.DoesNotContain(wallets, w => w.IsDefaultWallet);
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
        var local = provider.As<IOASISLocalStorageProvider>();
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
}
