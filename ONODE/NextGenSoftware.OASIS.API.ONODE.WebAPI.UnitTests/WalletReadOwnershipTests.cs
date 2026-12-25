using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using NextGenSoftware.OASIS.API.Core.Enums;
using NextGenSoftware.OASIS.API.ONODE.WebAPI.Controllers;
using NextGenSoftware.Utilities;

namespace NextGenSoftware.OASIS.API.ONODE.WebAPI.UnitTests;

/// <summary>
/// Reading another avatar's wallets is for the owner or a Wizard only, with or without a key request: a wallet list
/// carries the stored key ciphertext, and wallet addresses tie chain accounts to the avatar. The check runs before any
/// storage call.
/// </summary>
public class WalletReadOwnershipTests
{
    [Fact]
    public async Task WalletReadsRejectEveryForeignAvatarSelectorWithoutAKeyRequest()
    {
        var controller = CreateController(AvatarType.User);

        var results = new object[]
        {
            await controller.LoadProviderWalletsForAvatarByIdAsync(Guid.NewGuid()),
            await controller.LoadProviderWalletsForAvatarByUsernameAsync("other"),
            await controller.LoadProviderWalletsForAvatarByEmailAsync("other@example.test", ProviderType.Default),
            await controller.LoadProviderWalletsForAvatarByEmailAsync("other@example.test", false, false, ProviderType.Default),
            await controller.GetAvatarDefaultWalletByIdAsync(Guid.NewGuid(), ProviderType.TRONOASIS),
            await controller.GetAvatarDefaultWalletByUsernameAsync("other"),
            await controller.GetAvatarDefaultWalletByEmailAsync("other@example.test", ProviderType.TRONOASIS)
        };

        Assert.All(results, value =>
        {
            dynamic result = value;
            Assert.True((bool)result.IsError);
            Assert.Equal("AVATAR_OPERATION_FORBIDDEN", (string)result.ErrorCode);
            Assert.Null((object)result.Result);
        });
        Assert.Equal(StatusCodes.Status403Forbidden, controller.Response.StatusCode);
    }

    [Fact]
    public async Task WizardCannotRequestAnotherAvatarsDecryptedKeys()
    {
        var controller = CreateController(AvatarType.Wizard);

        var byId = await controller.LoadProviderWalletsForAvatarByIdAsync(Guid.NewGuid(), decryptPrivateKeys: true);
        var byUsername = await controller.LoadProviderWalletsForAvatarByUsernameAsync("other", decryptPrivateKeys: true);
        var defaultWallet = await controller.GetAvatarDefaultWalletByUsernameAsync("other", decryptPrivateKeys: true);

        Assert.Equal("AVATAR_OPERATION_FORBIDDEN", byId.ErrorCode);
        Assert.Equal("AVATAR_OPERATION_FORBIDDEN", byUsername.ErrorCode);
        Assert.Equal("AVATAR_OPERATION_FORBIDDEN", defaultWallet.ErrorCode);
        Assert.Null(byId.Result);
        Assert.Null(byUsername.Result);
        Assert.Null(defaultWallet.Result);
    }

    [Fact]
    public async Task ANameThatDiffersOnlyInLetterCaseIsNotTheOwner()
    {
        var controller = CreateController(AvatarType.User);

        var wallets = await controller.LoadProviderWalletsForAvatarByUsernameAsync("Wallet-Reader");
        var defaultWallet = await controller.GetAvatarDefaultWalletByEmailAsync("Wallet-Reader@example.test", ProviderType.TRONOASIS);

        Assert.Equal("AVATAR_OPERATION_FORBIDDEN", wallets.ErrorCode);
        Assert.Equal("AVATAR_OPERATION_FORBIDDEN", defaultWallet.ErrorCode);
    }

    private static WalletController CreateController(AvatarType type)
    {
        var controller = new WalletController
        {
            ControllerContext = new ControllerContext { HttpContext = new DefaultHttpContext() }
        };
        controller.Avatar = new NextGenSoftware.OASIS.API.Core.Holons.Avatar
        {
            Id = Guid.NewGuid(), Username = "wallet-reader", Email = "wallet-reader@example.test",
            AvatarType = new EnumValue<AvatarType>(type)
        };
        return controller;
    }
}
