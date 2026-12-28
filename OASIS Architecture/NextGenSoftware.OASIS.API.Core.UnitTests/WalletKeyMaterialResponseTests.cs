using Moq;
using NextGenSoftware.OASIS.API.Core.Enums;
using NextGenSoftware.OASIS.API.Core.Holons;
using NextGenSoftware.OASIS.API.Core.Interfaces;
using NextGenSoftware.OASIS.API.Core.Managers;
using NextGenSoftware.OASIS.API.Core.Objects;
using NextGenSoftware.OASIS.API.DNA;
using NextGenSoftware.OASIS.Common;
using NextGenSoftware.Utilities;
using Rijndael256;

namespace NextGenSoftware.OASIS.API.Core.UnitTests;

/// <summary>
/// Wallet reads never hand out stored key material: the private key and recovery phrase are encrypted with one server
/// key, so the ciphertext is as good as the key. Only values the caller asked for (and so were decrypted) are returned,
/// and the stored wallets are never changed.
/// </summary>
public sealed class WalletKeyMaterialResponseTests
{
    private const string AtRestKey = "kkkkkkkkkkkkkkkkkkkkkkkkkkkkkkkk";

    [Theory]
    [InlineData("id", false)]
    [InlineData("username", false)]
    [InlineData("email", false)]
    [InlineData("id", true)]
    [InlineData("username", true)]
    [InlineData("email", true)]
    public async Task DefaultWalletReadReturnsOnlyRequestedKeyMaterial(string route, bool showPrivateKey)
    {
        var (manager, avatarId, wallet) = CreateManager();
        var storedKey = wallet.PrivateKey;
        var storedPhrase = wallet.SecretRecoveryPhrase;

        var result = route == "username"
            ? await manager.GetAvatarDefaultWalletByUsernameAsync("key-owner", showPrivateKeys: showPrivateKey, providerType: ProviderType.TRONOASIS)
            : route == "email"
                ? await manager.GetAvatarDefaultWalletByEmailAsync("key-owner@example.test", ProviderType.TRONOASIS, showPrivateKeys: showPrivateKey)
                : await manager.GetAvatarDefaultWalletByIdAsync(avatarId, ProviderType.TRONOASIS, showPrivateKeys: showPrivateKey);

        Assert.False(result.IsError, result.Message);
        Assert.Equal(wallet.Id, result.Result.Id);
        Assert.Equal(showPrivateKey ? "test-only-private-key" : null, result.Result.PrivateKey);
        Assert.Null(result.Result.SecretRecoveryPhrase);
        Assert.Equal(storedKey, wallet.PrivateKey);
        Assert.Equal(storedPhrase, wallet.SecretRecoveryPhrase);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void PublicKeyLookupNamesTheOwningAvatarAndCarriesNoCiphertext(bool searchAllProviders)
    {
        var (manager, avatarId, wallet) = CreateManager();
        wallet.AvatarId = Guid.Empty; // older wallets were stored without it
        var avatar = new Avatar
        {
            Id = avatarId,
            ProviderWallets = new Dictionary<ProviderType, List<IProviderWallet>> { [ProviderType.TRONOASIS] = new() { wallet } }
        };

        var result = searchAllProviders
            ? manager.GetWalletThatPublicKeyBelongsTo(wallet.PublicKey, avatar)
            : manager.GetWalletThatPublicKeyBelongsTo(wallet.PublicKey, ProviderType.TRONOASIS, avatar);

        Assert.False(result.IsError, result.Message);
        Assert.Equal(avatarId, result.Result.AvatarId);
        Assert.Null(result.Result.PrivateKey);
        Assert.Null(result.Result.SecretRecoveryPhrase);
        Assert.NotNull(wallet.PrivateKey);
        Assert.Equal(Guid.Empty, wallet.AvatarId);
    }

    [Theory]
    [InlineData(false, false)]
    [InlineData(true, false)]
    [InlineData(true, true)]
    public void ResponseCopiesDropKeyMaterialUnlessTheOwnerAskedForIt(bool keepPrivateKeys, bool keepSecretWords)
    {
        var (manager, _, wallet) = CreateManager();
        var stored = new Dictionary<ProviderType, List<IProviderWallet>> { [ProviderType.TRONOASIS] = new() { wallet, null! } };

        var shown = manager.WithoutKeyMaterial(stored, keepPrivateKeys, keepSecretWords);
        var copy = shown[ProviderType.TRONOASIS][0];

        Assert.NotSame(wallet, copy);
        Assert.Null(shown[ProviderType.TRONOASIS][1]);
        Assert.Equal(wallet.Id, copy.Id);
        Assert.Equal(wallet.PublicKey, copy.PublicKey);
        Assert.Equal(wallet.WalletAddress, copy.WalletAddress);
        Assert.Equal(keepPrivateKeys ? wallet.PrivateKey : null, copy.PrivateKey);
        Assert.Equal(keepSecretWords ? wallet.SecretRecoveryPhrase : null, copy.SecretRecoveryPhrase);
        Assert.NotNull(wallet.PrivateKey);
        Assert.NotNull(wallet.SecretRecoveryPhrase);
        Assert.Null(manager.WithoutKeyMaterial((Dictionary<ProviderType, List<IProviderWallet>>)null!));
        Assert.Null(manager.WithoutKeyMaterial((IProviderWallet)null!));
    }

    private static (WalletManager Manager, Guid AvatarId, ProviderWallet Wallet) CreateManager()
    {
        var avatarId = Guid.NewGuid();
        var wallet = new ProviderWallet
        {
            Id = Guid.NewGuid(), AvatarId = avatarId, IsDefaultWallet = true, ProviderType = ProviderType.TRONOASIS,
            PublicKey = "test-public-key", WalletAddress = "test-address",
            PrivateKey = Rijndael.Encrypt("test-only-private-key", AtRestKey, KeySize.Aes256),
            SecretRecoveryPhrase = Rijndael.Encrypt("test only recovery phrase", AtRestKey, KeySize.Aes256)
        };
        var stored = new Dictionary<ProviderType, List<IProviderWallet>> { [ProviderType.TRONOASIS] = new() { wallet } };

        var provider = new Mock<IOASISStorageProvider>();
        provider.SetupAllProperties();
        var local = provider.As<IOASISLocalStorageProvider>(); provider.As<NextGenSoftware.OASIS.API.Core.Interfaces.IPrivateAccountStore>(); /* a private local store, as SQLite is */
        provider.Object.ProviderType = new EnumValue<ProviderType>(ProviderType.SQLLiteDBOASIS);
        provider.Object.ProviderCategory = new EnumValue<ProviderCategory>(ProviderCategory.StorageLocal);
        provider.Object.ProviderName = "wallet-key-material-test";
        provider.Object.IsProviderActivated = true;
        provider.Setup(x => x.ActivateProvider()).Returns(new OASISResult<bool>(true));
        local.Setup(x => x.LoadProviderWalletsForAvatarByIdAsync(avatarId))
            .ReturnsAsync(new OASISResult<Dictionary<ProviderType, List<IProviderWallet>>>(stored));
        provider.Setup(x => x.LoadAvatarByUsernameAsync("key-owner", 0))
            .ReturnsAsync(new OASISResult<IAvatar>(new Avatar { Id = avatarId, Username = "key-owner" }));
        provider.Setup(x => x.LoadAvatarByEmailAsync("key-owner@example.test", 0))
            .ReturnsAsync(new OASISResult<IAvatar>(new Avatar { Id = avatarId, Email = "key-owner@example.test" }));

        var dna = new OASISDNA();
        dna.OASIS.Security = new SecuritySettings
        {
            OASISProviderPrivateKeys = new EncryptionSettings { Rijndael256EncryptionEnabled = true, Rijndael256Key = AtRestKey }
        };
        dna.OASIS.HyperDriveMode = HyperDriveModes.V2;
        dna.OASIS.StorageProviders = new StorageProviderSettings { LogSwitchingProviders = false };
        var providers = new ProviderManager(null, dna) { IsAutoFailOverEnabled = false, IsAutoLoadBalanceEnabled = false };
        providers.RegisterProvider(provider.Object);
        Assert.False(providers.SetAndActivateCurrentStorageProvider(provider.Object).IsError);
        return (new WalletManager(null, dna, providers), avatarId, wallet);
    }
}
