using System.Reflection;
using System.Security.Claims;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Moq;
using NextGenSoftware.OASIS.API.Core.Enums;
using NextGenSoftware.OASIS.API.Core.Helpers;
using NextGenSoftware.OASIS.API.Core.Interfaces;
using NextGenSoftware.OASIS.API.Core.Managers;
using NextGenSoftware.OASIS.API.Core.Objects;
using NextGenSoftware.OASIS.API.DNA;
using NextGenSoftware.OASIS.API.ONODE.WebAPI.Controllers;
using NextGenSoftware.OASIS.API.ONODE.WebAPI.Models.Security;
using NextGenSoftware.OASIS.Common;
using NextGenSoftware.Utilities;

namespace NextGenSoftware.OASIS.API.ONODE.WebAPI.UnitTests;

using CoreAvatar = NextGenSoftware.OASIS.API.Core.Holons.Avatar;

/// <summary>The three profile update routes: a new password ends the other sessions, and a new email is reported.</summary>
[Collection("COSMIC hosted global state")]
public sealed class AvatarProfileUpdateNoticeTests
{
    private static async Task<(CoreAvatar Account, List<string> Notices)> Update(string route, UpdateRequest request, bool saveFails = false)
    {
        var id = Guid.NewGuid();
        var account = new CoreAvatar
        {
            Id = id, Username = "holder", Email = "holder@example.test", IsActive = true, Verified = DateTime.UtcNow.AddDays(-1),
            Version = 1, VersionId = Guid.NewGuid(), AvatarType = new EnumValue<AvatarType>(AvatarType.User),
            Password = BCrypt.Net.BCrypt.HashPassword("made up", 4),
            RefreshTokens = new()
            {
                new RefreshToken { Token = "mine", Created = DateTime.UtcNow, Expires = DateTime.UtcNow.AddDays(3) },
                new RefreshToken { Token = "theirs", Created = DateTime.UtcNow, Expires = DateTime.UtcNow.AddDays(3) }
            }
        };
        var provider = new Mock<IOASISStorageProvider>();
        provider.As<NextGenSoftware.OASIS.API.Core.Interfaces.IPrivateAccountStore>();
        provider.SetupAllProperties();
        provider.SetupGet(p => p.ProviderType).Returns(new EnumValue<ProviderType>(ProviderType.MongoDBOASIS));
        provider.SetupGet(p => p.ProviderCategory).Returns(new EnumValue<ProviderCategory>(ProviderCategory.Storage));
        provider.SetupGet(p => p.ProviderName).Returns("fixture");
        provider.SetupGet(p => p.IsProviderActivated).Returns(true);
        OASISResult<IAvatar> Stored() => new(account) { IsLoaded = true };
        OASISResult<IAvatar> Save(IAvatar value) => saveFails
            ? new OASISResult<IAvatar> { IsError = true, ErrorCount = 1, Message = "the store cannot be written" }
            : new OASISResult<IAvatar>(value) { IsSaved = true };
        provider.Setup(p => p.LoadAvatar(It.IsAny<Guid>(), It.IsAny<int>())).Returns(Stored);
        provider.Setup(p => p.LoadAvatarAsync(It.IsAny<Guid>(), It.IsAny<int>())).ReturnsAsync(Stored);
        provider.Setup(p => p.LoadAvatarByEmail(It.IsAny<string>(), It.IsAny<int>())).Returns((string email, int _) =>
            email == account.Email ? Stored() : new OASISResult<IAvatar>());
        provider.Setup(p => p.LoadAvatarByEmailAsync(It.IsAny<string>(), It.IsAny<int>())).ReturnsAsync((string email, int _) =>
            email == account.Email ? Stored() : new OASISResult<IAvatar>());
        provider.Setup(p => p.LoadAvatarByUsername(It.IsAny<string>(), It.IsAny<int>())).Returns(Stored);
        provider.Setup(p => p.LoadAvatarByUsernameAsync(It.IsAny<string>(), It.IsAny<int>())).ReturnsAsync(Stored);
        provider.Setup(p => p.SaveAvatar(It.IsAny<IAvatar>())).Returns((IAvatar value) => Save(value));
        provider.Setup(p => p.SaveAvatarAsync(It.IsAny<IAvatar>())).ReturnsAsync((IAvatar value) => Save(value));
        var noDetail = new OASISResult<IAvatarDetail> { IsError = true, ErrorCount = 1, Message = "not found" };
        provider.Setup(p => p.LoadAvatarDetailAsync(It.IsAny<Guid>(), It.IsAny<int>())).ReturnsAsync(noDetail);

        var dna = new OASISDNA();
        dna.OASIS.HyperDriveMode = HyperDriveModes.Legacy;
        dna.OASIS.StorageProviders = new StorageProviderSettings { ProviderMethodCallTimeOutSeconds = 30 };
        dna.OASIS.Security = new SecuritySettings();
        var routing = new ProviderManager(null, dna)
            { IsAutoFailOverEnabled = false, IsAutoReplicationEnabled = false, IsAutoLoadBalanceEnabled = false };
        Assert.True(routing.RegisterProvider(provider.Object));
        Assert.False(routing.SetAndActivateCurrentStorageProvider(provider.Object).IsError);
        var manager = (AvatarManager)Activator.CreateInstance(typeof(AvatarManager),
            BindingFlags.Instance | BindingFlags.NonPublic, null, new object[] { provider.Object, dna, routing }, null)!;
        var notices = new List<string>();
        manager.SendAccountNotice = (to, _, _) => { notices.Add(to); return Task.CompletedTask; };

        var field = typeof(Program).GetField("_avatarManager", BindingFlags.Static | BindingFlags.NonPublic)!;
        var previous = field.GetValue(null);
        field.SetValue(null, manager);
        try
        {
            var context = new DefaultHttpContext();
            context.Items["Avatar"] = account;
            context.User = new ClaimsPrincipal(new ClaimsIdentity(new[]
            {
                new Claim(AvatarSessionIdentity.SessionClaim, AvatarSessionIdentity.Create(id, "mine")),
                new Claim(AvatarSessionIdentity.ProviderClaim, ProviderType.MongoDBOASIS.ToString())
            }, "test"));
            var controller = new AvatarProfileController(null!, null!, null!) { ControllerContext = new ControllerContext { HttpContext = context } };
            var response = route switch
            {
                "id" => await controller.Update(request, id),
                "email" => await controller.UpdateByEmail(request, "holder@example.test"),
                _ => await controller.UpdateByUsername(request, "holder")
            };
            Assert.Equal(saveFails, response.Result.IsError);
        }
        finally { field.SetValue(null, previous); }
        return (account, notices);
    }

    private static bool Works(CoreAvatar account, string token) => account.RefreshTokens.Single(t => t.Token == token).IsActive;

    [Theory]
    [InlineData("id")]
    [InlineData("email")]
    [InlineData("username")]
    public async Task ANewPasswordKeepsTheCallersSessionAndEndsTheOthers(string route)
    {
        var (account, notices) = await Update(route, new UpdateRequest { Password = "another made up one" });
        Assert.True(Works(account, "mine"));
        Assert.False(Works(account, "theirs"));
        Assert.Empty(notices);
    }

    [Theory]
    [InlineData("id")]
    [InlineData("email")]
    [InlineData("username")]
    public async Task ANewEmailIsReportedToTheOldAddressAndEndsNoSession(string route)
    {
        var (account, notices) = await Update(route, new UpdateRequest { Email = "new@example.test" });
        Assert.Equal("new@example.test", account.Email);
        Assert.Equal(new[] { "holder@example.test" }, notices);
        Assert.True(Works(account, "theirs"));
    }

    [Fact]
    public async Task NoNoticeIsSentWhenTheSaveFails()
    {
        var (_, notices) = await Update("id", new UpdateRequest { Email = "new@example.test" }, saveFails: true);
        Assert.Empty(notices);
    }
}
