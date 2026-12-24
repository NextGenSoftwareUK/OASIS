using System.Reflection;
using System.Text.Json;
using Google.Protobuf;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Moq;
using NextGenSoftware.OASIS.API.Core.Enums;
using NextGenSoftware.OASIS.API.Core.Interfaces;
using NextGenSoftware.OASIS.API.Core.Managers;
using NextGenSoftware.OASIS.API.Core.Objects;
using NextGenSoftware.OASIS.API.DNA;
using NextGenSoftware.OASIS.API.ONODE.WebAPI.Controllers;
using NextGenSoftware.OASIS.API.ONODE.WebAPI.Grpc;
using NextGenSoftware.OASIS.API.ONODE.WebAPI.Models.Security;
using NextGenSoftware.OASIS.Common;
using NextGenSoftware.Utilities;

namespace NextGenSoftware.OASIS.API.ONODE.WebAPI.UnitTests;

using CoreAvatar = NextGenSoftware.OASIS.API.Core.Holons.Avatar;

/// <summary>
/// Every avatar the WEB4 API returns, other than the register reply, is a copy without the password hash, refresh
/// tokens, verification token and key material (AvatarManager.HideAuthDetails), while the stored avatar keeps all of
/// them: an update loads the avatar with its credentials, changes it and saves it, and the save reply is hidden.
/// </summary>
[Collection("COSMIC hosted global state")]
public sealed class AvatarAuthDetailsReplyTests
{
    private const string PasswordSecret = "stored-password-hash";
    private static readonly string[] Secrets =
    {
        PasswordSecret, "stored-verification-token", "stored-refresh-token", "stored-refresh-string",
        "stored-reset-token", "wallet-private-key-ciphertext", "wallet-recovery-phrase-ciphertext"
    };

    private sealed class Fixture
    {
        public CoreAvatar Stored = null!;
        public IAvatar? Committed;
    }

    private static CoreAvatar NewStoredAvatar()
    {
        var id = Guid.NewGuid();
        return new CoreAvatar
        {
            Id = id, Username = "holder", Email = "holder@example.org", FirstName = "Hol", LastName = "Der", IsActive = true,
            Verified = DateTime.UtcNow.AddDays(-1), Version = 1, VersionId = Guid.NewGuid(),
            AvatarType = new EnumValue<AvatarType>(AvatarType.User),
            Password = BCrypt.Net.BCrypt.HashPassword("fixture-password-1", workFactor: 4),
            VerificationToken = "stored-verification-token", ResetToken = "stored-reset-token",
            RefreshToken = "stored-refresh-string",
            RefreshTokens = new() { new RefreshToken { Token = "stored-refresh-token", Created = DateTime.Today, Expires = DateTime.UtcNow.AddDays(3) } },
            ProviderWallets = new()
            {
                [ProviderType.EthereumOASIS] = new() { new ProviderWallet {
                    Id = Guid.NewGuid(), AvatarId = id, WalletAddress = "0xpublic", PrivateKey = "wallet-private-key-ciphertext",
                    SecretRecoveryPhrase = "wallet-recovery-phrase-ciphertext", ProviderType = ProviderType.EthereumOASIS } }
            }
        };
    }

    private static async Task<T> WithStoredAvatar<T>(Fixture fixture, bool dnaHidesToken, Func<Task<T>> call)
    {
        fixture.Stored = NewStoredAvatar();
        var provider = new Mock<IOASISStorageProvider>();
        provider.As<NextGenSoftware.OASIS.API.Core.Interfaces.IPrivateAccountStore>();
        provider.SetupAllProperties();
        provider.SetupGet(p => p.ProviderType).Returns(new EnumValue<ProviderType>(ProviderType.MongoDBOASIS));
        provider.SetupGet(p => p.ProviderCategory).Returns(new EnumValue<ProviderCategory>(ProviderCategory.Storage));
        provider.SetupGet(p => p.ProviderName).Returns("fixture");
        provider.SetupGet(p => p.IsProviderActivated).Returns(true);
        OASISResult<IAvatar> Stored() => new(fixture.Stored) { IsLoaded = true };
        provider.Setup(p => p.LoadAvatar(It.IsAny<Guid>(), It.IsAny<int>())).Returns(Stored);
        provider.Setup(p => p.LoadAvatarAsync(It.IsAny<Guid>(), It.IsAny<int>())).ReturnsAsync(Stored);
        provider.Setup(p => p.LoadAvatarByEmail(It.IsAny<string>(), It.IsAny<int>())).Returns(Stored);
        provider.Setup(p => p.LoadAvatarByEmailAsync(It.IsAny<string>(), It.IsAny<int>())).ReturnsAsync(Stored);
        provider.Setup(p => p.LoadAvatarByUsername(It.IsAny<string>(), It.IsAny<int>())).Returns(Stored);
        provider.Setup(p => p.LoadAvatarByUsernameAsync(It.IsAny<string>(), It.IsAny<int>())).ReturnsAsync(Stored);
        provider.Setup(p => p.SaveAvatar(It.IsAny<IAvatar>())).Returns((IAvatar value) =>
        { fixture.Committed = value; return new OASISResult<IAvatar>(value) { IsSaved = true }; });
        provider.Setup(p => p.SaveAvatarAsync(It.IsAny<IAvatar>())).ReturnsAsync((IAvatar value) =>
        { fixture.Committed = value; return new OASISResult<IAvatar>(value) { IsSaved = true }; });

        var dna = new OASISDNA();
        dna.OASIS.HyperDriveMode = HyperDriveModes.Legacy;
        dna.OASIS.StorageProviders = new StorageProviderSettings { ProviderMethodCallTimeOutSeconds = 30 };
        dna.OASIS.Security = new SecuritySettings { HideVerificationToken = dnaHidesToken, HideRefreshTokens = true };
        var routing = new ProviderManager(null, dna)
            { IsAutoFailOverEnabled = false, IsAutoReplicationEnabled = false, IsAutoLoadBalanceEnabled = false };
        Assert.True(routing.RegisterProvider(provider.Object));
        Assert.False(routing.SetAndActivateCurrentStorageProvider(provider.Object).IsError);

        var field = typeof(Program).GetField("_avatarManager", BindingFlags.Static | BindingFlags.NonPublic)!;
        var previous = field.GetValue(null);
        field.SetValue(null, Activator.CreateInstance(typeof(AvatarManager),
            BindingFlags.Instance | BindingFlags.NonPublic, null, new object[] { provider.Object, dna, routing }, null));
        try { return await call(); }
        finally { field.SetValue(null, previous); }
    }

    private static JsonSerializerOptions ApiJson()
    {
        var options = new JsonSerializerOptions(JsonSerializerDefaults.Web);
        Startup.ConfigureApiJson(options);
        return options;
    }

    private static AvatarProfileController ControllerFor(IAvatar caller)
    {
        var context = new DefaultHttpContext();
        context.Items["Avatar"] = caller;
        return new AvatarProfileController(null!, null!, null!) { ControllerContext = new ControllerContext { HttpContext = context } };
    }

    private static void AssertNoSecrets(string text, string where)
    {
        foreach (var secret in Secrets)
            Assert.False(text.Contains(secret, StringComparison.Ordinal), $"{where} leaked '{secret}': {text}");
    }

    private static void AssertStoredIntact(CoreAvatar stored)
    {
        Assert.NotNull(stored.Password);
        Assert.Equal("stored-verification-token", stored.VerificationToken);
        Assert.Equal("stored-reset-token", stored.ResetToken);
        Assert.Single(stored.RefreshTokens);
        Assert.Equal("wallet-private-key-ciphertext", stored.ProviderWallets[ProviderType.EthereumOASIS][0].PrivateKey);
    }

    [Theory]
    [InlineData("id", true)]
    [InlineData("email", true)]
    [InlineData("username", true)]
    [InlineData("id", false)]
    public async Task GetByRoutesNeverReturnCredentials(string route, bool dnaHidesToken)
    {
        var fixture = new Fixture();
        string json = await WithStoredAvatar(fixture, dnaHidesToken, async () =>
        {
            var controller = ControllerFor(NewStoredAvatar().WithId(fixture.Stored.Id));
            var response = route switch
            {
                "id" => await controller.GetById(fixture.Stored.Id),
                "email" => await controller.GetByEmail(fixture.Stored.Email),
                _ => await controller.GetByUsername(fixture.Stored.Username)
            };
            Assert.False(response.Result.IsError, response.Result.Message);
            return JsonSerializer.Serialize(response, response.GetType(), ApiJson());
        });
        Assert.Contains("holder@example.org", json);
        // With the DNA hiding the token (the default) nothing is returned; the stored avatar is never changed.
        if (dnaHidesToken) AssertNoSecrets(json, "get-by-" + route);
        else { Assert.DoesNotContain(PasswordSecret, json); Assert.DoesNotContain("stored-refresh-token", json); Assert.DoesNotContain("wallet-private-key-ciphertext", json); }
        AssertStoredIntact(fixture.Stored);
    }

    /// <summary>
    /// An update loads the avatar with its credentials, so saving it back keeps the stored password hash, refresh tokens
    /// (the avatar's signed-in sessions) and verification token; the reply to the caller carries none of them.
    /// </summary>
    [Fact]
    public async Task UpdateSavesTheStoredCredentialsAndRepliesWithoutThem()
    {
        var fixture = new Fixture();
        string json = await WithStoredAvatar(fixture, dnaHidesToken: true, async () =>
        {
            var controller = ControllerFor(NewStoredAvatar().WithId(fixture.Stored.Id));
            var response = await controller.Update(new UpdateRequest { FirstName = "Renamed" }, fixture.Stored.Id);
            Assert.False(response.Result.IsError, response.Result.Message);
            return JsonSerializer.Serialize(response, response.GetType(), ApiJson());
        });

        Assert.Contains("Renamed", json);
        AssertNoSecrets(json, "update-by-id reply");
        Assert.NotNull(fixture.Committed);
        Assert.Equal("Renamed", fixture.Committed!.FirstName);
        Assert.NotNull(fixture.Committed.Password);
        Assert.Equal("stored-verification-token", fixture.Committed.VerificationToken);
        Assert.Single(fixture.Committed.RefreshTokens);
        Assert.Equal("stored-refresh-token", fixture.Committed.RefreshTokens[0].Token);
    }

    [Fact]
    public async Task GetLoggedInAvatarReturnsAHiddenCopyOfTheSessionAvatar()
    {
        var fixture = new Fixture();
        string json = await WithStoredAvatar(fixture, dnaHidesToken: true, async () =>
        {
            // The in-process session avatar (AvatarManager.LoggedInAvatar) still holds its credentials.
            var response = await ControllerFor(fixture.Stored).GetLoggedInAvatar();
            Assert.False(response.Result.IsError, response.Result.Message);
            return JsonSerializer.Serialize(response, response.GetType(), ApiJson());
        });
        Assert.Contains("holder@example.org", json);
        AssertNoSecrets(json, "get-logged-in-avatar");
        AssertStoredIntact(fixture.Stored);
    }

    [Fact]
    public async Task TheAvatarServiceReturnsAHiddenLoggedInAvatar()
    {
        var fixture = new Fixture();
        var result = await WithStoredAvatar(fixture, dnaHidesToken: true, async () =>
        {
            var context = new DefaultHttpContext();
            context.Items["Avatar"] = fixture.Stored;
            var service = new NextGenSoftware.OASIS.API.ONODE.WebAPI.Services.AvatarService(null!, new HttpContextAccessor { HttpContext = context });
            return await service.GetLoggedInAvatar();
        });
        Assert.False(result.IsError, result.Message);
        Assert.Null(result.Result.Password);
        Assert.Null(result.Result.VerificationToken);
        Assert.Null(result.Result.RefreshTokens);
        Assert.Null(result.Result.RefreshToken);
        Assert.Null(result.Result.ProviderWallets[ProviderType.EthereumOASIS][0].PrivateKey);
        AssertStoredIntact(fixture.Stored);
    }

    [Theory]
    [InlineData("/oasis.web4.AvatarService/GetById")]
    [InlineData("/oasis.web4.AvatarService/GetByEmail")]
    [InlineData("/oasis.web4.AvatarService/GetByUsername")]
    public async Task GrpcGetByRoutesNeverCarryTheVerificationToken(string method)
    {
        var fixture = new Fixture();
        byte[] body = await WithStoredAvatar(fixture, dnaHidesToken: true, async () =>
        {
            IMessage request = method.EndsWith("GetById")
                ? new GetAvatarByIdRequest { Id = fixture.Stored.Id.ToString() }
                : method.EndsWith("GetByEmail") ? new GetAvatarByEmailRequest { Email = fixture.Stored.Email }
                : new GetAvatarByUsernameRequest { Username = fixture.Stored.Username };
            var (status, bytes) = await AccountSurfacePolicyTests.CallGrpc(method, request, AvatarType.Wizard);
            Assert.Equal("0", status);
            return bytes;
        });
        var reply = AvatarResponse.Parser.ParseFrom(body);
        Assert.False(reply.IsError, reply.Message);
        Assert.Equal(fixture.Stored.Id.ToString(), reply.Avatar.Id);
        Assert.Equal(string.Empty, reply.Avatar.VerificationToken);
        AssertNoSecrets(System.Text.Encoding.UTF8.GetString(body), method);
    }
}

internal static class AvatarFixtureExtensions
{
    /// <summary>A caller avatar (already the signed-in avatar, so no credentials of its own are needed) with the given id.</summary>
    internal static CoreAvatar WithId(this CoreAvatar avatar, Guid id)
    {
        avatar.Id = id;
        avatar.Password = null;
        avatar.VerificationToken = null;
        avatar.RefreshTokens = null;
        avatar.RefreshToken = null;
        avatar.ProviderWallets = null!;
        return avatar;
    }
}
