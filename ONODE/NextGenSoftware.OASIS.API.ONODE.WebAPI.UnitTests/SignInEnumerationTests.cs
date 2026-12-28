using System.Reflection;
using System.Text.Json;
using Google.Protobuf;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using NextGenSoftware.OASIS.API.Core.Enums;
using NextGenSoftware.OASIS.API.Core.Helpers;
using NextGenSoftware.OASIS.API.Core.Interfaces;
using NextGenSoftware.OASIS.API.Core.Managers;
using NextGenSoftware.OASIS.API.DNA;
using NextGenSoftware.OASIS.API.ONODE.WebAPI.Controllers;
using NextGenSoftware.OASIS.API.ONODE.WebAPI.GraphQL;
using NextGenSoftware.OASIS.API.ONODE.WebAPI.Grpc;
using NextGenSoftware.OASIS.API.ONODE.WebAPI.Models.Security;
using NextGenSoftware.OASIS.Common;
using NextGenSoftware.Utilities;

namespace NextGenSoftware.OASIS.API.ONODE.WebAPI.UnitTests;

// Inside the namespace, so they win over the WebAPI types of the same names in the parent namespace.
using CoreAvatar = NextGenSoftware.OASIS.API.Core.Holons.Avatar;

/// <summary>
/// An unknown username and a wrong password get the same reply from REST, gRPC and GraphQL, so sign-in cannot be used to
/// find out which accounts exist.
/// </summary>
[Collection("COSMIC hosted global state")]
public sealed class SignInEnumerationTests
{
    private const string Known = "known-account";
    private const string Unknown = "no-such-account";
    private const string WrongPassword = "not-the-password-1";

    [Fact]
    public async Task RestReplyDoesNotRevealWhetherTheAccountExists() => await WithOneAccount(async () =>
    {
        var unknown = await Rest(Unknown);
        var wrong = await Rest(Known);

        Assert.Equal(wrong, unknown);
        Assert.Contains("Email or password is incorrect", unknown);
        Assert.Contains("\"isError\":true", unknown);
    });

    [Fact]
    public async Task GrpcReplyDoesNotRevealWhetherTheAccountExists() => await WithOneAccount(async () =>
    {
        var unknown = await Grpc(Unknown);
        var wrong = await Grpc(Known);

        Assert.Equal(wrong.Status, unknown.Status);
        Assert.Equal(wrong.Body, unknown.Body);
        Assert.Contains("Email or password is incorrect", System.Text.Encoding.UTF8.GetString(unknown.Body));
    });

    [Fact]
    public async Task GraphQlReplyDoesNotRevealWhetherTheAccountExists() => await WithOneAccount(async () =>
    {
        var accessor = new HttpContextAccessor { HttpContext = new DefaultHttpContext() };

        Assert.Null(await new Mutation().Authenticate(Unknown, WrongPassword, accessor));
        Assert.Null(await new Mutation().Authenticate(Known, WrongPassword, accessor));
    });

    private static async Task<string> Rest(string username)
    {
        var controller = new AvatarAuthController(NullLogger<AvatarAuthController>.Instance, new ConfigurationBuilder().Build(), null!)
        {
            ControllerContext = new ControllerContext { HttpContext = new DefaultHttpContext() }
        };
        var response = await controller.Authenticate(new AuthenticateRequest { Username = username, Password = WrongPassword });
        var options = new JsonSerializerOptions(JsonSerializerDefaults.Web);
        Startup.ConfigureApiJson(options);
        return JsonSerializer.Serialize(response, response.GetType(), options);
    }

    private static Task<(string Status, byte[] Body)> Grpc(string username)
        => AccountSurfacePolicyTests.CallGrpc("/oasis.web4.AvatarService/Authenticate",
            new AuthenticateAvatarRequest { Username = username, Password = WrongPassword }, caller: null);

    private static async Task WithOneAccount(Func<Task> call)
    {
        var dna = new OASISDNA { OASIS = { HyperDriveMode = NextGenSoftware.OASIS.API.DNA.HyperDriveModes.Legacy } };
        dna.OASIS.HyperDriveMode = HyperDriveModes.Legacy;
        dna.OASIS.StorageProviders = new StorageProviderSettings { ProviderMethodCallTimeOutSeconds = 30 };
        dna.OASIS.Security ??= new SecuritySettings();
        dna.OASIS.Email ??= new EmailSettings();
        dna.OASIS.Email.DisableAllEmails = true;

        var account = new CoreAvatar
        {
            Id = Guid.NewGuid(), Username = Known, Email = "known@example.test", IsActive = true, Verified = DateTime.UtcNow,
            Password = PasswordEncryptionHelper.HashPassword("the-real-password-1", dna.OASIS.Security.AvatarPassword)
        };
        OASISResult<IAvatar> Load(string name) => name == Known
            ? new OASISResult<IAvatar>(account) { IsLoaded = true }
            : new OASISResult<IAvatar> { ErrorCode = OASISResultErrorCodes.RecordNotFound };

        var provider = new Mock<IOASISStorageProvider>();
        provider.SetupAllProperties();
        provider.SetupGet(p => p.ProviderType).Returns(new EnumValue<ProviderType>(ProviderType.MongoDBOASIS));
        provider.SetupGet(p => p.ProviderCategory).Returns(new EnumValue<ProviderCategory>(ProviderCategory.Storage));
        provider.SetupGet(p => p.ProviderName).Returns("fixture");
        provider.SetupGet(p => p.IsProviderActivated).Returns(true);
        provider.Setup(p => p.LoadAvatarByUsername(It.IsAny<string>(), It.IsAny<int>())).Returns((string name, int _) => Load(name));
        provider.Setup(p => p.LoadAvatarByUsernameAsync(It.IsAny<string>(), It.IsAny<int>())).ReturnsAsync((string name, int _) => Load(name));

        var routing = new ProviderManager(null, dna)
            { IsAutoFailOverEnabled = false, IsAutoReplicationEnabled = false, IsAutoLoadBalanceEnabled = false };
        Assert.True(routing.RegisterProvider(provider.Object));
        Assert.False(routing.SetAndActivateCurrentStorageProvider(provider.Object).IsError);

        var field = typeof(Program).GetField("_avatarManager", BindingFlags.Static | BindingFlags.NonPublic)!;
        var previous = field.GetValue(null);
        field.SetValue(null, Activator.CreateInstance(typeof(AvatarManager),
            BindingFlags.Instance | BindingFlags.NonPublic, null, new object[] { provider.Object, dna, routing }, null));
        try { await call(); }
        finally { field.SetValue(null, previous); }
    }
}
