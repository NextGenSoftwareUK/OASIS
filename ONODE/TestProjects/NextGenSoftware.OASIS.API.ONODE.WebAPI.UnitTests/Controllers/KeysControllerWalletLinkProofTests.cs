using System.Reflection;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Moq;
using NextGenSoftware.OASIS.API.Core;
using NextGenSoftware.OASIS.API.Core.Enums;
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

/// <summary>
/// What the two signature routes add to KeyManager: who the caller is, which chain was meant and which site asked. The proof itself is
/// tested over a real store in WalletLinkProofTests (Core.HyperDrive.IntegrationTests).
/// </summary>
public sealed class KeysControllerWalletLinkProofTests
{
    private const string Address = "0x00000000000000000000000000000000000000aa";

    private static KeysController NewController(Guid caller, string? originHeader = null)
    {
        var provider = new Mock<IOASISStorageProvider>();
        provider.SetupAllProperties();
        provider.Object.ProviderType = new EnumValue<ProviderType>(ProviderType.SQLLiteDBOASIS);
        provider.Object.ProviderCategory = new EnumValue<ProviderCategory>(ProviderCategory.StorageLocal);
        provider.Object.ProviderName = "wallet-link-proof-test";
        provider.Object.IsProviderActivated = true;
        provider.Setup(p => p.ActivateProvider()).Returns(new OASISResult<bool>(true));
        var dna = new OASISDNA();
        dna.OASIS.StorageProviders = new StorageProviderSettings { LogSwitchingProviders = false };
        dna.OASIS.Security ??= new SecuritySettings();
        dna.OASIS.Security.RecordIdKey = "record ids of this test only";
        var providers = new ProviderManager(null, dna) { IsAutoFailOverEnabled = false, IsAutoLoadBalanceEnabled = false };
        providers.RegisterProvider(provider.Object);
        providers.SetAndActivateCurrentStorageProvider(provider.Object);
        var keyManager = (KeyManager)Activator.CreateInstance(typeof(KeyManager), BindingFlags.NonPublic | BindingFlags.Instance, null,
            new object?[] { null, dna, providers, null, null }, null)!;
        var controller = new KeysController { ControllerContext = new ControllerContext { HttpContext = new DefaultHttpContext() } };
        controller.HttpContext.Items["Avatar"] = new CoreAvatar { Id = caller, Username = "caller", AvatarType = new EnumValue<AvatarType>(AvatarType.User) };
        if (originHeader != null)
            controller.HttpContext.Request.Headers.Origin = originHeader;
        typeof(KeysController).GetField("_keyManager", BindingFlags.NonPublic | BindingFlags.Instance)!.SetValue(controller, keyManager);
        return controller;
    }

    private static async Task<OASISResult<T>> AsAsync<T>(Guid caller, Func<Task<OASISResult<T>>> call)
    {
        Guid? previous = OASISRequestContext.CurrentAvatarId;
        OASISRequestContext.CurrentAvatarId = caller;
        try { return await call(); }
        finally { OASISRequestContext.CurrentAvatarId = previous; }
    }

    [Theory]
    [InlineData("NotAChain")]
    [InlineData("9999")]
    [InlineData("")]
    [InlineData(null)]
    public async Task AnUnknownChainIsRefused(string? chain)
    {
        Guid caller = Guid.NewGuid();
        var result = await AsAsync(caller, () => NewController(caller).CreateWalletLinkChallenge(new WalletLinkChallengeRequest { ProviderType = chain, WalletAddress = Address }));

        Assert.True(result.IsError);
        Assert.Contains("ProviderType", result.Message);
    }

    [Theory]
    [InlineData("https://example.test", null, true)]
    [InlineData("https://oasisomniverse.one", null, false)]
    [InlineData("https://oasisomniverse.one", "https://example.test", true)]
    [InlineData(null, null, false)]
    public async Task TheSiteComesFromTheBodyOrElseFromTheOriginHeader(string? header, string? body, bool refused)
    {
        Guid caller = Guid.NewGuid();
        var result = await AsAsync(caller, () => NewController(caller, header).CreateWalletLinkChallenge(new WalletLinkChallengeRequest { ProviderType = "EthereumOASIS", WalletAddress = Address, Origin = body }));

        Assert.Equal(refused, result.ErrorCode == KeyManager.WalletLinkOriginNotAllowedErrorCode);
    }

    [Fact]
    public async Task ARequestWithoutASignedInAvatarIsRefused()
    {
        KeysController controller = NewController(Guid.Empty);
        controller.HttpContext.Items.Remove("Avatar");

        var challenge = await controller.CreateWalletLinkChallenge(new WalletLinkChallengeRequest { ProviderType = "EthereumOASIS", WalletAddress = Address });
        var linked = await controller.LinkWalletWithSignature(new LinkWalletWithSignatureRequest { Nonce = "00", Signature = "0x00" });

        Assert.True(challenge.IsError);
        Assert.True(linked.IsError);
        Assert.Null(challenge.Result);
        Assert.Null(linked.Result);
    }

    [Theory]
    [InlineData(nameof(KeysController.CreateWalletLinkChallenge), "wallet-link-challenge")]
    [InlineData(nameof(KeysController.LinkWalletWithSignature), "link-wallet-with-signature")]
    public void BothRoutesNeedASignedInAvatar(string method, string route)
    {
        MethodInfo action = typeof(KeysController).GetMethod(method)!;

        Assert.Equal(route, action.GetCustomAttribute<HttpPostAttribute>()!.Template);
        Assert.Contains(action.GetCustomAttributes(), attribute => attribute.GetType().Name == "AuthorizeAttribute");
    }
}
