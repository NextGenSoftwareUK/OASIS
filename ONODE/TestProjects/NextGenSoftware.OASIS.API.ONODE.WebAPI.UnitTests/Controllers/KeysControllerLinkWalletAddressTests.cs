using System.Reflection;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Moq;
using NextGenSoftware.OASIS.API.Core.Enums;
using NextGenSoftware.OASIS.API.Core.Helpers;
using NextGenSoftware.OASIS.API.Core.Holons;
using NextGenSoftware.OASIS.API.Core.Interfaces;
using NextGenSoftware.OASIS.API.Core.Managers;
using NextGenSoftware.OASIS.API.DNA;
using NextGenSoftware.OASIS.API.ONODE.WebAPI.Controllers;
using NextGenSoftware.OASIS.API.ONODE.WebAPI.Models.Keys;
using NextGenSoftware.OASIS.Common;
using NextGenSoftware.Utilities;
using Xunit;
using CoreAvatar = NextGenSoftware.OASIS.API.Core.Holons.Avatar;

namespace NextGenSoftware.OASIS.API.ONODE.WebAPI.UnitTests.Controllers;

// Only the owner of an avatar, or a Wizard, may link a wallet address to it (all three routes).
public sealed class KeysControllerLinkWalletAddressTests
{
    private const string Unauthorized = "Unauthorized. You can only manage keys for your own avatar.";

    private static KeysController NewController(IAvatar caller, params IAvatar[] stored)
    {
        var provider = new Mock<IOASISStorageProvider>();
        provider.SetupAllProperties();
        var local = provider.As<IOASISLocalStorageProvider>();
        var avatars = stored.ToDictionary(a => a.Id);
        provider.Setup(p => p.LoadAvatar(It.IsAny<Guid>(), It.IsAny<int>()))
            .Returns((Guid id, int v) => avatars.TryGetValue(id, out var a) ? new OASISResult<IAvatar>(a) : new OASISResult<IAvatar> { IsError = true, Message = "not found" });
        provider.Setup(p => p.LoadAvatarAsync(It.IsAny<Guid>(), It.IsAny<int>()))
            .ReturnsAsync((Guid id, int v) => avatars.TryGetValue(id, out var a) ? new OASISResult<IAvatar>(a) : new OASISResult<IAvatar> { IsError = true, Message = "not found" });
        provider.Setup(p => p.LoadAvatarByUsername(It.IsAny<string>(), It.IsAny<int>()))
            .Returns((string username, int v) => avatars.Values.FirstOrDefault(a => a.Username == username) is IAvatar a ? new OASISResult<IAvatar>(a) : new OASISResult<IAvatar> { IsError = true, Message = "not found" });
        provider.Setup(p => p.LoadAvatarByEmail(It.IsAny<string>(), It.IsAny<int>()))
            .Returns((string email, int v) => avatars.Values.FirstOrDefault(a => a.Email == email) is IAvatar a ? new OASISResult<IAvatar>(a) : new OASISResult<IAvatar> { IsError = true, Message = "not found" });
        provider.Setup(p => p.LoadAvatarByPublicKey(It.IsAny<string>(), It.IsAny<int>()))
            .Returns((string key, int v) => AvatarPublicKeyOwner.Resolve(avatars.Values, key));
        provider.Setup(p => p.SaveAvatar(It.IsAny<IAvatar>())).Returns((IAvatar a) => { avatars[a.Id] = a; return new OASISResult<IAvatar>(a) { IsSaved = true }; });
        provider.Setup(p => p.SaveAvatarAsync(It.IsAny<IAvatar>())).ReturnsAsync((IAvatar a) => { avatars[a.Id] = a; return new OASISResult<IAvatar>(a) { IsSaved = true }; });
        local.Setup(p => p.SaveProviderWalletsForAvatarById(It.IsAny<Guid>(), It.IsAny<Dictionary<ProviderType, List<IProviderWallet>>>()))
            .Returns((Guid id, Dictionary<ProviderType, List<IProviderWallet>> wallets) =>
            {
                if (avatars.TryGetValue(id, out var a)) a.ProviderWallets = wallets;
                return new OASISResult<bool>(true);
            });
        local.Setup(p => p.LoadProviderWalletsForAvatarById(It.IsAny<Guid>()))
            .Returns((Guid id) => new OASISResult<Dictionary<ProviderType, List<IProviderWallet>>>(avatars.TryGetValue(id, out var a) ? a.ProviderWallets : new()));
        local.Setup(p => p.LoadProviderWalletsForAvatarByIdAsync(It.IsAny<Guid>()))
            .ReturnsAsync((Guid id) => new OASISResult<Dictionary<ProviderType, List<IProviderWallet>>>(avatars.TryGetValue(id, out var a) ? a.ProviderWallets : new()));
        provider.Object.ProviderType = new EnumValue<ProviderType>(ProviderType.SQLLiteDBOASIS);
        provider.Object.ProviderCategory = new EnumValue<ProviderCategory>(ProviderCategory.StorageLocal);
        provider.Object.ProviderName = "keys-controller-test";
        provider.Object.IsProviderActivated = true;
        provider.Setup(p => p.ActivateProvider()).Returns(new OASISResult<bool>(true));
        var dna = new OASISDNA();
        dna.OASIS.StorageProviders = new StorageProviderSettings { LogSwitchingProviders = false };
        dna.OASIS.Security ??= new SecuritySettings();
        dna.OASIS.Security.OASISProviderPrivateKeys = new EncryptionSettings { Rijndael256EncryptionEnabled = true, Rijndael256Key = new string('k', 32) };
        var providers = new ProviderManager(null, dna) { IsAutoFailOverEnabled = false, IsAutoLoadBalanceEnabled = false };
        providers.RegisterProvider(provider.Object);
        providers.RegisterProvider(Solana());
        providers.SetAndActivateCurrentStorageProvider(provider.Object);
        var keyManager = (KeyManager)Activator.CreateInstance(typeof(KeyManager), BindingFlags.NonPublic | BindingFlags.Instance, null,
            new object?[] { null, dna, providers, null, null }, null)!;
        var controller = new KeysController { ControllerContext = new ControllerContext { HttpContext = new DefaultHttpContext() } };
        controller.HttpContext.Items["Avatar"] = caller;
        typeof(KeysController).GetField("_keyManager", BindingFlags.NonPublic | BindingFlags.Instance)!.SetValue(controller, keyManager);
        return controller;
    }

    // A chain makes its own keys, so the chain has to be registered before a wallet can be generated for it.
    private static IOASISStorageProvider Solana()
    {
        var chain = new Mock<IOASISBlockchainStorageProvider>();
        chain.SetupAllProperties();
        chain.Setup(p => p.GenerateKeyPair()).Returns(() => new OASISResult<IKeyPairAndWallet>(KeyHelper.GenerateKeyValuePairAndWalletAddress()));
        chain.Object.ProviderType = new EnumValue<ProviderType>(ProviderType.SolanaOASIS);
        chain.Object.ProviderCategory = new EnumValue<ProviderCategory>(ProviderCategory.Blockchain);
        chain.Object.ProviderName = "keys-controller-test-chain";
        return chain.Object;
    }

    private static CoreAvatar Caller(AvatarType type) => new CoreAvatar { Id = Guid.NewGuid(), Username = "caller", Email = "caller@example.test", AvatarType = new EnumValue<AvatarType>(type) };

    private static OASISResult<IProviderWallet> Link(KeysController controller, string route, IAvatar target)
    {
        var p = new LinkProviderKeyToAvatarParams { ProviderType = "SolanaOASIS", WalletAddress = "11111111111111111111111111111111", AvatarID = target.Id.ToString(), AvatarUsername = target.Username, AvatarEmail = target.Email };
        return route switch
        {
            "id" => controller.LinkProviderWalletAddressToAvatarById(p),
            "username" => controller.LinkProviderWalletAddressToAvatarByUsername(p),
            _ => controller.LinkProviderWalletAddressToAvatarByEmail(p),
        };
    }

    [Theory]
    [InlineData("id")] [InlineData("username")] [InlineData("email")]
    public void AnotherNonWizardAvatarIsRefused(string route)
    {
        var caller = Caller(AvatarType.User);
        var other = new CoreAvatar { Id = Guid.NewGuid(), Username = "someone-else", Email = "else@example.test" };
        var result = Link(NewController(caller), route, other);
        Assert.True(result.IsError);
        Assert.Equal(Unauthorized, result.Message);
    }

    [Theory]
    [InlineData("id")] [InlineData("username")] [InlineData("email")]
    public void TheOwnerIsNotRefusedByTheAuthorizationCheck(string route)
    {
        var caller = Caller(AvatarType.User);
        var result = Link(NewController(caller), route, caller);
        Assert.NotEqual(Unauthorized, result.Message);
    }

    [Theory]
    [InlineData("id")] [InlineData("username")] [InlineData("email")]
    public void AWizardIsNotRefusedByTheAuthorizationCheckForAnotherAvatar(string route)
    {
        var wizard = Caller(AvatarType.Wizard);
        var other = new CoreAvatar { Id = Guid.NewGuid(), Username = "buyer", Email = "buyer@example.test" };
        var result = Link(NewController(wizard), route, other);
        Assert.NotEqual(Unauthorized, result.Message);
    }

    // The Founders site links a paid order's wallet as the platform Wizard, for an avatar whose email is not verified.
    // That wallet is linked (any linked wallet may receive a mint) but never becomes the avatar's default, even when the
    // avatar has no Solana default, so nothing sent to the avatar without an explicit address goes to it.
    [Fact]
    public void AWizardLinkForAnotherAvatarWithNoSolanaDefaultIsLinkedButNotTheDefault()
    {
        var wizard = Caller(AvatarType.Wizard);
        var buyer = new CoreAvatar { Id = Guid.NewGuid(), Username = "buyer", Email = "buyer@example.test" };

        var result = Link(NewController(wizard, buyer), "id", buyer);

        Assert.False(result.IsError, result.Message);
        Assert.False(result.Result.IsDefaultWallet);
        var wallets = buyer.ProviderWallets[ProviderType.SolanaOASIS];
        Assert.Contains(wallets, w => w.WalletAddress == "11111111111111111111111111111111");
        Assert.DoesNotContain(wallets, w => w.IsDefaultWallet);
    }

    private static OASISResult<IProviderWallet> Generate(KeysController controller, string route, IAvatar target, bool showPublicKey = false, bool showPrivateKey = false, bool showSecretRecoveryWords = false)
    {
        var p = new LinkProviderKeyToAvatarParams { ProviderType = "SolanaOASIS", AvatarID = target.Id.ToString(), AvatarUsername = target.Username, AvatarEmail = target.Email,
            ShowPublicKey = showPublicKey, ShowPrivateKey = showPrivateKey, ShowSecretRecoveryWords = showSecretRecoveryWords };
        return route switch
        {
            "id" => controller.GenerateKeyPairAndLinkProviderKeysToAvatarByAvatarId(p),
            "username" => controller.GenerateKeyPairAndLinkProviderKeysToAvatarByAvatarUsername(p),
            "email" => controller.GenerateKeyPairAndLinkProviderKeysToAvatarByAvatarEmail(p),
            "with-wallet-address-by-id" => controller.GenerateKeyPairWithWalletAddressAndLinkProviderKeysToAvatarById(p),
            "with-wallet-address-by-username" => controller.GenerateKeyPairWithWalletAddressAndLinkProviderKeysToAvatarByUsername(p),
            _ => controller.GenerateKeyPairWithWalletAddressAndLinkProviderKeysToAvatarByEmail(p),
        };
    }

    // A key pair a Wizard generates for another avatar is linked like a key the Wizard links for it: it is never made
    // that avatar's default, even when the avatar has no default for the provider (all six generate routes).
    [Theory]
    [InlineData("id")] [InlineData("username")] [InlineData("email")]
    [InlineData("with-wallet-address-by-id")] [InlineData("with-wallet-address-by-username")] [InlineData("with-wallet-address-by-email")]
    public void AKeyPairAWizardGeneratesForAnotherAvatarIsLinkedButNeverItsDefault(string route)
    {
        var wizard = Caller(AvatarType.Wizard);
        var buyer = new CoreAvatar { Id = Guid.NewGuid(), Username = "buyer", Email = "buyer@example.test" };

        var result = Generate(NewController(wizard, buyer), route, buyer);

        Assert.False(result.IsError, result.Message);
        Assert.False(result.Result.IsDefaultWallet);
        Assert.False(Assert.Single(buyer.ProviderWallets[ProviderType.SolanaOASIS]).IsDefaultWallet);
    }

    [Theory]
    [InlineData("id")] [InlineData("username")] [InlineData("email")]
    [InlineData("with-wallet-address-by-id")] [InlineData("with-wallet-address-by-username")] [InlineData("with-wallet-address-by-email")]
    public void AKeyPairTheOwnerGeneratesWithNoDefaultBecomesTheDefault(string route)
    {
        var owner = Caller(AvatarType.User);

        var result = Generate(NewController(owner, owner), route, owner);

        Assert.False(result.IsError, result.Message);
        Assert.True(Assert.Single(owner.ProviderWallets[ProviderType.SolanaOASIS]).IsDefaultWallet);
    }

    public static TheoryData<string> GenerateRoutes => new()
    {
        "id", "username", "email", "with-wallet-address-by-id", "with-wallet-address-by-username", "with-wallet-address-by-email"
    };

    // Each flag adds exactly the value it names; the address is always there. The chains give no recovery words, so that flag adds none:
    // words that cannot bring the wallet back must not be shown as if they could.
    [Theory]
    [MemberData(nameof(GenerateRoutes))]
    public void EachFlagAddsOnlyTheValueItNames(string route)
    {
        foreach (var (publicKey, privateKey, words) in new[] { (false, false, false), (true, false, false), (false, true, false), (false, false, true), (true, true, true) })
        {
            var owner = Caller(AvatarType.User);

            var result = Generate(NewController(owner, owner), route, owner, publicKey, privateKey, words);

            Assert.False(result.IsError, result.Message);
            Assert.False(string.IsNullOrEmpty(result.Result.WalletAddress));
            Assert.Equal(publicKey, !string.IsNullOrEmpty(result.Result.PublicKey));
            Assert.Equal(privateKey, !string.IsNullOrEmpty(result.Result.PrivateKey));
            Assert.True(string.IsNullOrEmpty(result.Result.SecretRecoveryPhrase));
        }
    }

    // A Wizard may generate a key pair for another avatar, but only that avatar may ever be shown its private key or words.
    [Theory]
    [MemberData(nameof(GenerateRoutes))]
    public void AWizardIsNeverShownTheKeyItGeneratesForAnotherAvatar(string route)
    {
        var wizard = Caller(AvatarType.Wizard);
        var buyer = new CoreAvatar { Id = Guid.NewGuid(), Username = "buyer", Email = "buyer@example.test" };

        var result = Generate(NewController(wizard, buyer), route, buyer, showPublicKey: true, showPrivateKey: true, showSecretRecoveryWords: true);

        Assert.False(result.IsError, result.Message);
        Assert.False(string.IsNullOrEmpty(result.Result.PublicKey));
        Assert.True(string.IsNullOrEmpty(result.Result.PrivateKey), "the private key belongs to the other avatar");
        Assert.True(string.IsNullOrEmpty(result.Result.SecretRecoveryPhrase), "the recovery words belong to the other avatar");
    }

    [Theory]
    [InlineData("id", true)] [InlineData("id", false)]
    [InlineData("username", true)] [InlineData("username", false)]
    public void LinkingAPrivateKeyShowsItBackOnlyToTheOwner(string route, bool callerIsOwner)
    {
        var owner = new CoreAvatar { Id = Guid.NewGuid(), Username = "buyer", Email = "buyer@example.test", AvatarType = new EnumValue<AvatarType>(AvatarType.User) };
        var controller = NewController(callerIsOwner ? owner : Caller(AvatarType.Wizard), owner);
        var p = new LinkProviderKeyToAvatarParams
        {
            ProviderType = "EthereumOASIS", AvatarID = owner.Id.ToString(), AvatarUsername = owner.Username, ShowPrivateKey = true, ShowSecretRecoveryWords = true,
            ProviderKey = KeyHelper.GenerateKeyValuePairAndWalletAddress().PrivateKey
        };

        var result = route == "id" ? controller.LinkProviderPrivateKeyToAvatarByAvatarId(p) : controller.LinkProviderPrivateKeyToAvatarByUsername(p);

        Assert.False(result.IsError, result.Message);
        Assert.Equal(callerIsOwner, !string.IsNullOrEmpty(result.Result.PrivateKey));
        Assert.True(string.IsNullOrEmpty(result.Result.SecretRecoveryPhrase), "a linked key comes with no recovery words");
    }

    [Fact]
    public void TheOwnerLinkingAnAddressOnlyWalletIsNotTheDefaultEither()
    {
        var owner = Caller(AvatarType.User);

        var result = Link(NewController(owner, owner), "id", owner);

        Assert.False(result.IsError, result.Message);
        Assert.False(result.Result.IsDefaultWallet);
        Assert.DoesNotContain(owner.ProviderWallets[ProviderType.SolanaOASIS], w => w.IsDefaultWallet);
    }
}
