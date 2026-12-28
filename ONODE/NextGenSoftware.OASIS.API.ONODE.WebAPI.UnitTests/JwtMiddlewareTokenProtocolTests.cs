using System.Globalization;
using System.Reflection;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Logging;
using Moq;
using NextGenSoftware.OASIS.API.Core.Enums;
using NextGenSoftware.OASIS.API.Core.Holons;
using NextGenSoftware.OASIS.API.Core.Interfaces;
using NextGenSoftware.OASIS.API.Core.Managers;
using NextGenSoftware.OASIS.API.DNA;
using NextGenSoftware.OASIS.API.ONODE.WebAPI.Middleware;
using NextGenSoftware.OASIS.Common;
using NextGenSoftware.Utilities;
using CoreAvatar = NextGenSoftware.OASIS.API.Core.Holons.Avatar;
using Boot = NextGenSoftware.OASIS.OASISBootLoader.OASISBootLoader;

namespace NextGenSoftware.OASIS.API.ONODE.WebAPI.UnitTests;

/// <summary>A bearer is accepted exactly when it is valid under the configured HyperDrive mode's token protocol.</summary>
[Collection("GraphQL boot configuration")]
public class JwtMiddlewareTokenProtocolTests
{
    private const string Secret = "unit-test-signing-key-0123456789-abcdefghijklmnop";

    private sealed class CapturingLogger : ILogger<JwtMiddleware>
    {
        public List<(LogLevel Level, string Message)> Entries { get; } = new();
        public IDisposable? BeginScope<TState>(TState state) where TState : notnull => null;
        public bool IsEnabled(LogLevel logLevel) => true;
        public void Log<TState>(LogLevel logLevel, EventId eventId, TState state, Exception? exception, Func<TState, Exception?, string> formatter)
            => Entries.Add((logLevel, formatter(state, exception) + (exception == null ? "" : " " + exception)));
    }

    private sealed class Rig : IDisposable
    {
        private static readonly FieldInfo ManagerField = typeof(Program).GetField("_avatarManager", BindingFlags.Static | BindingFlags.NonPublic)!;
        private static readonly FieldInfo Instance = typeof(ProviderManager).GetField("_instance", BindingFlags.Static | BindingFlags.NonPublic)!;
        private readonly object? _previousManager = ManagerField.GetValue(null);
        private readonly object? _previousProviders = Instance.GetValue(null);
        private readonly OASISDNA _previousDna = Boot.OASISDNA;
        public AvatarManager Manager { get; }
        public CoreAvatar Avatar { get; }
        public bool LoadFails { get; set; }

        public Rig(string mode, Action<CoreAvatar>? shape = null)
        {
            Avatar = new CoreAvatar { Id = Guid.NewGuid(), Username = "fixture", Email = "fixture@example.invalid",
                Password = "stored-hash", IsActive = true, VerificationToken = "verify-me" };
            shape?.Invoke(Avatar);
            var provider = new Mock<IOASISStorageProvider>();
            provider.SetupAllProperties();
            provider.SetupGet(p => p.ProviderType).Returns(new EnumValue<ProviderType>(ProviderType.MongoDBOASIS));
            provider.SetupGet(p => p.ProviderCategory).Returns(new EnumValue<ProviderCategory>(ProviderCategory.Storage));
            provider.SetupGet(p => p.ProviderName).Returns("fixture");
            provider.SetupGet(p => p.IsProviderActivated).Returns(true);
            provider.Setup(p => p.LoadAvatarAsync(It.IsAny<Guid>(), It.IsAny<int>())).ReturnsAsync(() =>
                LoadFails ? new OASISResult<IAvatar> { IsError = true, Message = "store down" }
                          : new OASISResult<IAvatar>(Avatar));
            var dna = new OASISDNA { OASIS = { HyperDriveMode = NextGenSoftware.OASIS.API.DNA.HyperDriveModes.Legacy } };
            dna.OASIS.HyperDriveMode = mode;
            dna.OASIS.StorageProviders = new StorageProviderSettings { ProviderMethodCallTimeOutSeconds = 30 };
            dna.OASIS.Security ??= new SecuritySettings();
            dna.OASIS.Security.SecretKey = Secret;
            dna.OASIS.Security.JwtTokenExpirationMinutes = 15;
            var routing = new ProviderManager(null, dna)
                { IsAutoFailOverEnabled = false, IsAutoReplicationEnabled = false, IsAutoLoadBalanceEnabled = false };
            Assert.True(routing.RegisterProvider(provider.Object));
            Assert.False(routing.SetAndActivateCurrentStorageProvider(provider.Object).IsError);
            Manager = (AvatarManager)Activator.CreateInstance(typeof(AvatarManager),
                BindingFlags.Instance | BindingFlags.NonPublic, null, new object[] { provider.Object, dna, routing }, null)!;
            Instance.SetValue(null, routing);
            ManagerField.SetValue(null, Manager);
            Boot.OASISDNA = dna;
        }

        /// <summary>The token Core issues: unbound, exactly as the Legacy token protocol issues it.</summary>
        public string UnboundToken() => (string)typeof(AvatarManager)
            .GetMethod("GenerateJWTToken", BindingFlags.Instance | BindingFlags.NonPublic)!
            .Invoke(Manager, new object?[] { Avatar, null, ProviderType.Default, null, null })!;

        public void Dispose()
        {
            ManagerField.SetValue(null, _previousManager);
            Instance.SetValue(null, _previousProviders);
            Boot.OASISDNA = _previousDna;
        }
    }

    private static async Task<(DefaultHttpContext Context, CapturingLogger Log, bool NextCalled)> Run(string token)
    {
        var context = new DefaultHttpContext();
        context.Request.Path = "/api/avatar/probe";
        context.Request.Headers.Authorization = "Bearer " + token;
        context.Response.Body = new MemoryStream();
        var log = new CapturingLogger();
        var called = false;
        var middleware = Create(_ => { called = true; return Task.CompletedTask; }, log);
        await middleware.Invoke(context);
        return (context, log, called);
    }

    // Builds with the logger when the middleware takes one.
    private static JwtMiddleware Create(RequestDelegate next, ILogger<JwtMiddleware> log)
    {
        var ctor = typeof(JwtMiddleware).GetConstructors().Single();
        var args = ctor.GetParameters().Length == 2 ? new object[] { next, log } : new object[] { next };
        return (JwtMiddleware)ctor.Invoke(args);
    }

    [Fact]
    public async Task LegacyModeAcceptsTheUnboundTokenForAnActiveAvatar()
    {
        using var rig = new Rig(HyperDriveModes.Legacy);
        var (context, log, called) = await Run(rig.UnboundToken());
        Assert.True(called);
        // A refusal is silent in the response: say what the middleware logged.
        Assert.True(context.Items["Avatar"] != null, "No avatar was attached. " + context.Items[JwtMiddleware.AuthenticationErrorItemKey]
            + " | " + string.Join(" | ", log.Entries.Select(entry => entry.Message)));
        var attached = Assert.IsAssignableFrom<IAvatar>(context.Items["Avatar"]);
        Assert.Equal(rig.Avatar.Id, attached.Id);
        Assert.False(context.Items.ContainsKey(JwtMiddleware.AuthenticationErrorItemKey));
        Assert.Null(attached.JwtToken);
        Assert.NotEqual("stored-hash", attached.Password);
        Assert.NotEqual("verify-me", attached.VerificationToken);
    }

    [Theory]
    [InlineData("inactive")]
    [InlineData("deleted")]
    public async Task LegacyModeRefusesInactiveAndDeletedAvatarsAndLogsWhy(string kind)
    {
        using var rig = new Rig(HyperDriveModes.Legacy, a =>
        { if (kind == "inactive") a.IsActive = false; else a.DeletedDate = DateTime.UtcNow; });
        var token = rig.UnboundToken();
        var (context, log, called) = await Run(token);
        Assert.True(called);
        Assert.False(context.Items.ContainsKey("Avatar"));
        Assert.True(context.Items.ContainsKey(JwtMiddleware.AuthenticationErrorItemKey));
        var entry = Assert.Single(log.Entries, e => e.Message.Contains("AVATAR_NOT_ACTIVE"));
        Assert.Equal(LogLevel.Information, entry.Level);
        Assert.Contains(rig.Avatar.Id.ToString(), entry.Message);
        Assert.Contains("/api/avatar/probe", entry.Message);
        Assert.DoesNotContain(log.Entries, e => e.Message.Contains(token));
    }

    // A password reset writes the avatar's revocation cutoff. A Legacy token has no session to revoke, so the
    // cutoff is what ends it: a token issued before the reset is refused, one issued after it is accepted.
    private const string RevocationCutoffKey = "oasis_session_revoked_before_utc";

    [Fact]
    public async Task LegacyModeRefusesATokenIssuedBeforeAPasswordResetAndLogsWhy()
    {
        using var rig = new Rig(HyperDriveModes.Legacy);
        var token = rig.UnboundToken();
        // The reset is in a later whole second than the token's issue time.
        rig.Avatar.MetaData = new Dictionary<string, object>
            { [RevocationCutoffKey] = DateTime.UtcNow.AddSeconds(2).ToString("O", CultureInfo.InvariantCulture) };
        var (context, log, called) = await Run(token);
        Assert.True(called);
        Assert.False(context.Items.ContainsKey("Avatar"));
        Assert.True(context.Items.ContainsKey(JwtMiddleware.AuthenticationErrorItemKey));
        var entry = Assert.Single(log.Entries, e => e.Message.Contains("TOKEN_REVOKED"));
        Assert.Equal(LogLevel.Information, entry.Level);
        Assert.Contains(rig.Avatar.Id.ToString(), entry.Message);
        Assert.DoesNotContain(log.Entries, e => e.Message.Contains(token));
    }

    [Fact]
    public async Task LegacyModeAcceptsATokenIssuedAfterAPasswordReset()
    {
        using var rig = new Rig(HyperDriveModes.Legacy, a => a.MetaData = new Dictionary<string, object>
            { [RevocationCutoffKey] = DateTime.UtcNow.AddMinutes(-5).ToString("O", CultureInfo.InvariantCulture) });
        var (context, _, called) = await Run(rig.UnboundToken());
        Assert.True(called);
        Assert.Equal(rig.Avatar.Id, Assert.IsAssignableFrom<IAvatar>(context.Items["Avatar"]).Id);
        Assert.False(context.Items.ContainsKey(JwtMiddleware.AuthenticationErrorItemKey));
    }

    [Fact]
    public async Task LegacyModeReportsAnUnreadableAvatarStoreAs503()
    {
        using var rig = new Rig(HyperDriveModes.Legacy) { LoadFails = true };
        var token = rig.UnboundToken();
        var (context, log, called) = await Run(token);
        Assert.False(called);
        Assert.Equal(503, context.Response.StatusCode);
        Assert.Contains(log.Entries, e => e.Message.Contains("AVATAR_LOOKUP_UNAVAILABLE"));
        Assert.DoesNotContain(log.Entries, e => e.Message.Contains(token));
    }

    [Fact]
    public async Task V2ModeStillRefusesAnUnboundTokenAndLogsWhy()
    {
        using var rig = new Rig(HyperDriveModes.V2);
        var token = rig.UnboundToken();
        var (context, log, called) = await Run(token);
        Assert.True(called);
        Assert.False(context.Items.ContainsKey("Avatar"));
        Assert.True(context.Items.ContainsKey(JwtMiddleware.AuthenticationErrorItemKey));
        var entry = Assert.Single(log.Entries, e => e.Message.Contains("TOKEN_NOT_SESSION_BOUND"));
        Assert.Equal(LogLevel.Information, entry.Level);
        Assert.Contains(rig.Avatar.Id.ToString(), entry.Message);
        Assert.DoesNotContain(log.Entries, e => e.Message.Contains(token));
    }

    [Fact]
    public async Task AMalformedTokenIsRefusedAndLoggedWithoutTheTokenText()
    {
        using var rig = new Rig(HyperDriveModes.Legacy);
        const string token = "not.a.real-token-AAAA";
        var (context, log, called) = await Run(token);
        Assert.True(called);
        Assert.False(context.Items.ContainsKey("Avatar"));
        Assert.Contains(log.Entries, e => e.Level == LogLevel.Information && e.Message.Contains("TOKEN_INVALID"));
        Assert.DoesNotContain(log.Entries, e => e.Message.Contains(token));
    }
}
