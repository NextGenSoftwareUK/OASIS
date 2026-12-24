using System.Reflection;
using System.Text.Json;
using System.Text.Json.Nodes;
using Google.Protobuf;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Routing;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging.Abstractions;
using Moq;
using NextGenSoftware.OASIS.API.Core.Enums;
using NextGenSoftware.OASIS.API.Core.Interfaces;
using NextGenSoftware.OASIS.API.Core.Managers;
using NextGenSoftware.OASIS.API.DNA;
using NextGenSoftware.OASIS.API.ONODE.WebAPI.Controllers;
using NextGenSoftware.OASIS.API.ONODE.WebAPI.Grpc;
using NextGenSoftware.OASIS.API.ONODE.WebAPI.Helpers;
using NextGenSoftware.OASIS.API.ONODE.WebAPI.Models.Avatar;
using NextGenSoftware.OASIS.API.ONODE.WebAPI.Models.Security;
using NextGenSoftware.OASIS.Common;
using NextGenSoftware.Utilities;

namespace NextGenSoftware.OASIS.API.ONODE.WebAPI.UnitTests;

using CoreAvatar = NextGenSoftware.OASIS.API.Core.Holons.Avatar;

/// <summary>
/// A registration answers with the new avatar's verification token only when the caller may verify the avatar without the
/// emailed link: a Wizard, or a permitted programmatic signup (operator switch on, a development server and a ".invalid"
/// email). It is written once, at <c>result.result.verificationToken</c> in REST and the avatar's own <c>verification_token</c> in gRPC, and
/// never in any other avatar response (AvatarManager hides it from every avatar it returns unless the caller asks). Registrations run through the shipping controller, gRPC service and AvatarManager
/// against an in-memory storage fixture, and the REST JSON is written with the API's own options.
/// </summary>
[Collection("COSMIC hosted global state")]
public sealed class RegisterVerificationTokenTests
{
    private const string DevMarker = "OASIS_ENVIRONMENT";
    private const string OperatorSwitch = "OASIS_ALLOW_PROGRAMMATIC_VERIFICATION";

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task WizardRegistrationReturnsTheToken(bool emailsDisabled)
    {
        var (json, stored) = await RegisterOverRest(AvatarType.Wizard, "wizard-made@example.invalid", suppress: false,
            operatorSwitch: false, environment: null, emailsDisabled);

        AssertTokenReturned(json, stored);
    }

    [Fact]
    public async Task PermittedProgrammaticSignupReturnsTheToken()
    {
        var (json, stored) = await RegisterOverRest(null, "founder-buyer@founders.invalid", suppress: true,
            operatorSwitch: true, environment: "development", emailsDisabled: false);

        AssertTokenReturned(json, stored);
    }

    /// <summary>
    /// Core keeps the token on its result whenever no email went out (emails disabled here, or a send that failed), but an
    /// ordinary caller verifies by the emailed link, so the response carries no token either way.
    /// </summary>
    [Theory]
    [InlineData(null, true)]
    [InlineData(null, false)]
    [InlineData(AvatarType.User, true)]
    [InlineData(AvatarType.User, false)]
    public async Task OrdinaryRegistrationReturnsNoToken(AvatarType? caller, bool emailsDisabled)
    {
        var (json, stored) = await RegisterOverRest(caller, "someone@example.org", suppress: false,
            operatorSwitch: true, environment: "development", emailsDisabled);

        AssertNoToken(json, stored);
    }

    /// <summary>Asking to skip the email is not enough: every one of the three conditions must hold.</summary>
    [Theory]
    [InlineData(null, false, "development", "buyer@founders.invalid")]   // operator switch off
    [InlineData(AvatarType.User, false, "development", "buyer@founders.invalid")]
    [InlineData(null, true, "production", "buyer@founders.invalid")]   // a live server
    [InlineData(null, true, null, "buyer@founders.invalid")]           // no environment signal
    [InlineData(null, true, "development", "buyer@gmail.com")]         // a real mailbox
    [InlineData(null, true, "development", "buyer@founders.invalid.com")]
    public async Task SuppressionWithoutPermissionReturnsNoToken(AvatarType? caller, bool operatorSwitch, string? environment, string email)
    {
        var (json, stored) = await RegisterOverRest(caller, email, suppress: true, operatorSwitch, environment, emailsDisabled: true);

        AssertNoToken(json, stored);
    }

    [Theory]
    [InlineData(AvatarType.Wizard, false, null, true)]
    [InlineData(null, true, "development", true)]
    [InlineData(null, false, null, false)]
    [InlineData(null, true, "production", false)]
    [InlineData(AvatarType.User, false, null, false)]
    public async Task GrpcRegisterReturnsTheTokenOnlyWhenPermitted(AvatarType? caller, bool suppress, string? environment, bool expectToken)
    {
        IAvatar? stored = null;
        var response = await WithRegistrationFixture(emailsDisabled: true, operatorSwitch: true, environment, avatar => stored = avatar,
            async () =>
            {
                var (status, body) = await AccountSurfacePolicyTests.CallGrpc("/oasis.web4.AvatarService/Register", new RegisterAvatarRequest
                {
                    Title = "Mx", FirstName = "Grpc", LastName = "Buyer", Email = "grpc-buyer@founders.invalid",
                    Password = "fixture-password-1", Username = "grpc-buyer", SuppressVerificationEmail = suppress
                }, caller);
                Assert.Equal("0", status);
                return body;
            });

        Assert.NotNull(stored);
        Assert.False(string.IsNullOrEmpty(stored!.VerificationToken));

        var registered = AvatarResponse.Parser.ParseFrom(response);
        Assert.False(registered.IsError, registered.Message);
        Assert.Equal(stored.Id.ToString(), registered.Avatar.Id);
        // The token travels in the avatar's own verification_token field, and only for a caller who may have it.
        Assert.Equal(expectToken ? stored.VerificationToken : string.Empty, registered.Avatar.VerificationToken);
        if (!expectToken)
            Assert.DoesNotContain(stored.VerificationToken, System.Text.Encoding.UTF8.GetString(response));
    }

    /// <summary>The register routes answer with the avatar itself again: there is no separate registration payload type.</summary>
    [Fact]
    public void TheRegisterRoutesReturnTheAvatarItself()
    {
        var assembly = typeof(AvatarAuthController).Assembly;
        Assert.DoesNotContain(assembly.GetTypes(), type => type.Name == "RegisteredAvatar");

        var registerReturns = typeof(AvatarAuthController).GetMethods(BindingFlags.Instance | BindingFlags.Public | BindingFlags.DeclaredOnly)
            .Where(method => method.Name == "Register")
            .Select(method => method.ReturnType)
            .ToArray();

        Assert.Equal(2, registerReturns.Length);
        Assert.All(registerReturns, type => Assert.Equal(typeof(Task<OASISHttpResponseMessage<IAvatar>>), type));
    }

    /// <summary>In gRPC the token's only field is the avatar message's own verification_token (reset tokens have none).</summary>
    [Fact]
    public void OnlyTheAvatarMessageHasATokenField()
    {
        var fields = typeof(AvatarResponse).Assembly.GetTypes()
            .Where(type => typeof(IMessage).IsAssignableFrom(type) && type.GetProperty("Descriptor", BindingFlags.Public | BindingFlags.Static) != null)
            .Select(type => (Google.Protobuf.Reflection.MessageDescriptor)type.GetProperty("Descriptor", BindingFlags.Public | BindingFlags.Static)!.GetValue(null)!)
            .SelectMany(message => message.Fields.InDeclarationOrder().Select(field => (message.FullName, field.Name)))
            .Where(field => field.Name.EndsWith("verification_token", StringComparison.OrdinalIgnoreCase) || field.Name.EndsWith("reset_token", StringComparison.OrdinalIgnoreCase))
            .ToArray();

        Assert.Equal(new[] { ("oasis.web4.AvatarMessage", "verification_token") }, fields);
    }

    /// <summary>
    /// The JSON contract keeps the password hash and reset token out of every avatar response. The verification token is
    /// written only on the copy a caller kept it on by name (<c>HideAuthDetails(avatar, hideVerificationToken: false)</c>):
    /// the register route is the one caller that asks for it, so it travels in that copy's own property. Any other avatar,
    /// the stored one included, writes no verification token.
    /// </summary>
    [Fact]
    public async Task TheJsonContractStripsThePasswordAndResetTokenAndWritesTheVerificationTokenOnlyWhereACallerKeptIt()
    {
        var stored = new CoreAvatar
        {
            Id = Guid.NewGuid(), Username = "holder", Email = "holder@example.org",
            VerificationToken = "stored-verification-token", ResetToken = "stored-reset-token", Password = "stored-password-hash",
            AvatarType = new EnumValue<AvatarType>(AvatarType.User)
        };
        var kept = (CoreAvatar)await WithRegistrationFixture(true, false, null, _ => { }, () =>
        {
            var manager = (AvatarManager)typeof(Program).GetField("_avatarManager", BindingFlags.Static | BindingFlags.NonPublic)!.GetValue(null)!;
            return Task.FromResult(manager.HideAuthDetails(stored, hidePassword: false, hideVerificationToken: false));
        });
        // The contract itself strips these, whatever the copy carries.
        kept.Password = "stored-password-hash";
        kept.ResetToken = "stored-reset-token";
        var options = ApiJson();

        string single = JsonSerializer.Serialize(HttpResponseHelper.FormatResponse(new OASISResult<IAvatar>(kept)), options);
        string list = JsonSerializer.Serialize(HttpResponseHelper.FormatResponse(new OASISResult<IEnumerable<IAvatar>>(new[] { kept })), options);
        string concrete = JsonSerializer.Serialize(new OASISResult<CoreAvatar>(kept), options);

        foreach (var json in new[] { single, list, concrete })
        {
            Assert.Contains("holder@example.org", json);
            Assert.DoesNotContain("stored-reset-token", json);
            Assert.DoesNotContain("stored-password-hash", json);
            Assert.Contains("stored-verification-token", json);
        }

        string storedJson = JsonSerializer.Serialize(HttpResponseHelper.FormatResponse(new OASISResult<IAvatar>(stored)), options);
        Assert.Contains("holder@example.org", storedJson);
        Assert.DoesNotContain("stored-verification-token", storedJson);
        Assert.DoesNotContain("verificationToken", storedJson, StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>
    /// The registration reply is Core's own hidden copy: the token is shown on it only for a caller who may have it, and a
    /// caller who may not, when Core kept the token because no email went out, is told the email was not sent.
    /// </summary>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task RegistrationReplyShowsTheTokenOnlyToACallerWhoMayHaveIt(bool callerMayReceiveToken)
    {
        IAvatar? stored = null;
        var (reply, original) = await WithRegistrationFixture(true, false, null, avatar => stored = avatar, () =>
        {
            var manager = (AvatarManager)typeof(Program).GetField("_avatarManager", BindingFlags.Static | BindingFlags.NonPublic)!.GetValue(null)!;
            var avatar = new CoreAvatar { Id = Guid.NewGuid(), Username = "new", Password = "stored-password-hash", VerificationToken = "core-kept-token", AvatarType = new EnumValue<AvatarType>(AvatarType.User) };
            var registration = new OASISResult<IAvatar>(avatar) { IsSaved = true, Message = "Core: the verification token is in the result." };
            return Task.FromResult((Services.ProgrammaticVerificationPolicy.RegistrationReply(manager, registration, callerMayReceiveToken), avatar));
        });

        Assert.Null(reply.Result.Password);
        Assert.Equal("core-kept-token", original.VerificationToken);   // the avatar Core holds is never changed
        string json = JsonSerializer.Serialize(HttpResponseHelper.FormatResponse(reply), ApiJson());
        if (callerMayReceiveToken)
        {
            Assert.Equal("core-kept-token", reply.Result.VerificationToken);
            Assert.Equal("Core: the verification token is in the result.", reply.Message);
        }
        else
        {
            Assert.Null(reply.Result.VerificationToken);
            Assert.Equal(Services.ProgrammaticVerificationPolicy.EmailNotSentMessage, reply.Message);
            Assert.DoesNotContain("core-kept-token", json);
            Assert.DoesNotContain("verificationToken", json, StringComparison.OrdinalIgnoreCase);
        }
        Assert.DoesNotContain("stored-password-hash", json);
        Assert.Equal(original.Id.ToString(), JsonNode.Parse(json)!["result"]!["result"]!["id"]!.GetValue<string>());
    }

    // ── helpers ───────────────────────────────────────────────────────────────────────────────────────────────────

    private static async Task<(JsonNode Json, IAvatar Stored)> RegisterOverRest(AvatarType? caller, string email, bool suppress,
        bool operatorSwitch, string? environment, bool emailsDisabled)
    {
        IAvatar? stored = null;
        var json = await WithRegistrationFixture(emailsDisabled, operatorSwitch: false, environment, avatar => stored = avatar, async () =>
        {
            var configuration = new ConfigurationBuilder()
                .AddInMemoryCollection(new Dictionary<string, string?> { ["OASIS:AllowProgrammaticVerification"] = operatorSwitch ? "true" : "false" })
                .Build();
            var context = new DefaultHttpContext();
            if (caller != null)
                context.Items["Avatar"] = new CoreAvatar { Id = Guid.NewGuid(), Username = "caller", AvatarType = new EnumValue<AvatarType>(caller.Value) };
            var controller = new AvatarAuthController(NullLogger<AvatarAuthController>.Instance, configuration, null!)
            {
                ControllerContext = new ControllerContext { HttpContext = context }
            };

            var response = await controller.Register(new RegisterRequest
            {
                Title = "Mx", FirstName = "Founder", LastName = "User", Email = email, Username = "fixture-" + Guid.NewGuid().ToString("N")[..8],
                Password = "fixture-password-1", ConfirmPassword = "fixture-password-1", AcceptTerms = true, SuppressVerificationEmail = suppress
            });

            // Written exactly as MVC writes it: the whole response message, with the API's JSON options.
            return JsonNode.Parse(JsonSerializer.Serialize(response, response.GetType(), ApiJson()))!;
        });

        Assert.NotNull(stored);
        Assert.False(string.IsNullOrEmpty(stored!.VerificationToken));
        Assert.False(json["result"]!["isError"]!.GetValue<bool>(), json["result"]!["message"]?.ToString());
        return (json, stored);
    }

    private static void AssertTokenReturned(JsonNode json, IAvatar stored)
    {
        var avatar = json["result"]!["result"]!;
        // Where the Founders site and the WEB4 SDK read it: res.raw.result.result.verificationToken.
        Assert.Equal(stored.VerificationToken, avatar["verificationToken"]?.GetValue<string>());
        Assert.Equal(stored.Id.ToString(), avatar["id"]!.GetValue<string>());
        string text = json.ToJsonString();
        Assert.Equal(1, Occurrences(text, stored.VerificationToken));
    }

    private static void AssertNoToken(JsonNode json, IAvatar stored)
    {
        var avatar = json["result"]!["result"]!.AsObject();
        Assert.Equal(stored.Id.ToString(), avatar["id"]!.GetValue<string>());
        Assert.DoesNotContain(avatar, property => property.Key.Equals("verificationToken", StringComparison.OrdinalIgnoreCase));
        Assert.DoesNotContain(stored.VerificationToken, json.ToJsonString());
        // The message must not send the caller looking for a token it was not given.
        Assert.DoesNotContain("returned here", json["result"]!["message"]!.GetValue<string>());
    }

    private static int Occurrences(string text, string value)
    {
        int count = 0;
        for (int at = text.IndexOf(value, StringComparison.Ordinal); at >= 0; at = text.IndexOf(value, at + value.Length, StringComparison.Ordinal))
            count++;
        return count;
    }

    private static bool Mentions(Type type, Type target)
        => type == target || (type.IsGenericType && type.GetGenericArguments().Any(argument => Mentions(argument, target)));

    private static JsonSerializerOptions ApiJson()
    {
        var options = new JsonSerializerOptions(JsonSerializerDefaults.Web);
        Startup.ConfigureApiJson(options);
        return options;
    }

    /// <summary>
    /// Installs an AvatarManager over an in-memory storage fixture (no avatar exists yet; saves are kept), sets the server's
    /// environment signals for the call, and restores everything afterwards.
    /// </summary>
    internal static async Task<T> WithRegistrationFixture<T>(bool emailsDisabled, bool operatorSwitch, string? environment,
        Action<IAvatar> onSaved, Func<Task<T>> call)
    {
        var provider = new Mock<IOASISStorageProvider>();
        provider.As<NextGenSoftware.OASIS.API.Core.Interfaces.IPrivateAccountStore>();
        provider.SetupAllProperties();
        provider.SetupGet(p => p.ProviderType).Returns(new EnumValue<ProviderType>(ProviderType.MongoDBOASIS));
        provider.SetupGet(p => p.ProviderCategory).Returns(new EnumValue<ProviderCategory>(ProviderCategory.Storage));
        provider.SetupGet(p => p.ProviderName).Returns("fixture");
        provider.SetupGet(p => p.IsProviderActivated).Returns(true);
        OASISResult<IAvatar> Missing() => new() { ErrorCode = OASISResultErrorCodes.RecordNotFound };
        provider.Setup(p => p.LoadAvatarByEmail(It.IsAny<string>(), It.IsAny<int>())).Returns(Missing);
        provider.Setup(p => p.LoadAvatarByUsername(It.IsAny<string>(), It.IsAny<int>())).Returns(Missing);
        provider.Setup(p => p.LoadAvatarByEmailAsync(It.IsAny<string>(), It.IsAny<int>())).ReturnsAsync(Missing);
        provider.Setup(p => p.LoadAvatarByUsernameAsync(It.IsAny<string>(), It.IsAny<int>())).ReturnsAsync(Missing);
        provider.Setup(p => p.SaveAvatar(It.IsAny<IAvatar>())).Returns((IAvatar value) =>
        { onSaved(value); return new OASISResult<IAvatar>(value) { IsSaved = true }; });
        provider.Setup(p => p.SaveAvatarAsync(It.IsAny<IAvatar>())).ReturnsAsync((IAvatar value) =>
        { onSaved(value); return new OASISResult<IAvatar>(value) { IsSaved = true }; });
        provider.Setup(p => p.SaveAvatarDetail(It.IsAny<IAvatarDetail>())).Returns((IAvatarDetail value) =>
            new OASISResult<IAvatarDetail>(value) { IsSaved = true });
        provider.Setup(p => p.SaveAvatarDetailAsync(It.IsAny<IAvatarDetail>())).ReturnsAsync((IAvatarDetail value) =>
            new OASISResult<IAvatarDetail>(value) { IsSaved = true });

        var dna = new OASISDNA();
        dna.OASIS.HyperDriveMode = HyperDriveModes.Legacy;
        dna.OASIS.StorageProviders = new StorageProviderSettings { ProviderMethodCallTimeOutSeconds = 30 };
        dna.OASIS.Security ??= new SecuritySettings();
        dna.OASIS.Email ??= new EmailSettings();
        // Disabled: no email is attempted. Enabled: the send is attempted and cannot be delivered from a test, so it fails.
        dna.OASIS.Email.DisableAllEmails = emailsDisabled;
        dna.OASIS.Email.SendVerificationEmail = !emailsDisabled;
        var routing = new ProviderManager(null, dna)
            { IsAutoFailOverEnabled = false, IsAutoReplicationEnabled = false, IsAutoLoadBalanceEnabled = false };
        Assert.True(routing.RegisterProvider(provider.Object));
        Assert.False(routing.SetAndActivateCurrentStorageProvider(provider.Object).IsError);

        var field = typeof(Program).GetField("_avatarManager", BindingFlags.Static | BindingFlags.NonPublic)!;
        var previousManager = field.GetValue(null);
        var previousEnvironment = Environment.GetEnvironmentVariable(DevMarker);
        var previousSwitch = Environment.GetEnvironmentVariable(OperatorSwitch);
        var previousAspNet = Environment.GetEnvironmentVariable("ASPNETCORE_ENVIRONMENT");
        var previousRailway = Environment.GetEnvironmentVariable("RAILWAY_ENVIRONMENT_NAME");
        field.SetValue(null, Activator.CreateInstance(typeof(AvatarManager),
            BindingFlags.Instance | BindingFlags.NonPublic, null, new object[] { provider.Object, dna, routing }, null));
        Environment.SetEnvironmentVariable(DevMarker, environment);
        Environment.SetEnvironmentVariable(OperatorSwitch, operatorSwitch ? "true" : null);
        Environment.SetEnvironmentVariable("ASPNETCORE_ENVIRONMENT", null);
        Environment.SetEnvironmentVariable("RAILWAY_ENVIRONMENT_NAME", null);
        try
        {
            return await call();
        }
        finally
        {
            field.SetValue(null, previousManager);
            Environment.SetEnvironmentVariable(DevMarker, previousEnvironment);
            Environment.SetEnvironmentVariable(OperatorSwitch, previousSwitch);
            Environment.SetEnvironmentVariable("ASPNETCORE_ENVIRONMENT", previousAspNet);
            Environment.SetEnvironmentVariable("RAILWAY_ENVIRONMENT_NAME", previousRailway);
        }
    }
}
