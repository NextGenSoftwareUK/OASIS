using System.Reflection;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Moq;
using NextGenSoftware.OASIS.API.Core.Enums;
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

    private static KeysController NewController(IAvatar caller)
    {
        var provider = new Mock<IOASISStorageProvider>();
        provider.SetupAllProperties();
        provider.As<IOASISLocalStorageProvider>();
        provider.Object.ProviderType = new EnumValue<ProviderType>(ProviderType.SQLLiteDBOASIS);
        provider.Object.ProviderCategory = new EnumValue<ProviderCategory>(ProviderCategory.StorageLocal);
        provider.Object.ProviderName = "keys-controller-test";
        provider.Object.IsProviderActivated = true;
        provider.Setup(p => p.ActivateProvider()).Returns(new OASISResult<bool>(true));
        var dna = new OASISDNA();
        dna.OASIS.StorageProviders = new StorageProviderSettings { LogSwitchingProviders = false };
        var providers = new ProviderManager(null, dna) { IsAutoFailOverEnabled = false, IsAutoLoadBalanceEnabled = false };
        providers.RegisterProvider(provider.Object);
        providers.SetAndActivateCurrentStorageProvider(provider.Object);
        var keyManager = (KeyManager)Activator.CreateInstance(typeof(KeyManager), BindingFlags.NonPublic | BindingFlags.Instance, null,
            new object?[] { null, dna, providers, null, null }, null)!;
        var controller = new KeysController { ControllerContext = new ControllerContext { HttpContext = new DefaultHttpContext() } };
        controller.HttpContext.Items["Avatar"] = caller;
        typeof(KeysController).GetField("_keyManager", BindingFlags.NonPublic | BindingFlags.Instance)!.SetValue(controller, keyManager);
        return controller;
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
}
