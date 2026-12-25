using System.Buffers.Binary;
using System.Net;
using System.Net.Http.Headers;
using System.Reflection;
using Google.Protobuf;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Hosting.Server;
using Microsoft.AspNetCore.Hosting.Server.Features;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Server.Kestrel.Core;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Moq;
using NextGenSoftware.OASIS.API.Core.Enums;
using NextGenSoftware.OASIS.API.Core.Interfaces;
using NextGenSoftware.OASIS.API.Core.Managers;
using NextGenSoftware.OASIS.API.DNA;
using NextGenSoftware.OASIS.API.ONODE.WebAPI.Filters;
using NextGenSoftware.OASIS.API.ONODE.WebAPI.Grpc;
using NextGenSoftware.OASIS.API.ONODE.WebAPI.GrpcServices;
using NextGenSoftware.OASIS.API.ONODE.WebAPI.Models;
using NextGenSoftware.OASIS.API.ONODE.WebAPI.Security;
using NextGenSoftware.OASIS.Common;
using NextGenSoftware.Utilities;
using Boot = NextGenSoftware.OASIS.OASISBootLoader.OASISBootLoader;
using NextGenSoftware.OASIS.API.ONODE.WebAPI.Controllers;
using Microsoft.AspNetCore.Mvc.Routing;

namespace NextGenSoftware.OASIS.API.ONODE.WebAPI.UnitTests;

/// <summary>Runs the shipping gRPC service, interceptor and MVC filter over real HTTP.</summary>
[Collection("COSMIC hosted global state")]
public class AccountSurfacePolicyTests
{
    [Theory]
    [InlineData(null, "Wizard", AvatarType.User)]
    [InlineData(null, "System", AvatarType.User)]
    [InlineData(null, "", AvatarType.User)]
    [InlineData(AvatarType.User, "Wizard", AvatarType.User)]
    [InlineData(AvatarType.Wizard, "Wizard", AvatarType.Wizard)]
    public async Task GrpcRegisterStoresOnlyATypeTheCallerMayChoose(AvatarType? caller, string requested, AvatarType expected)
    {
        IAvatar? stored = null;
        var provider = new Mock<IOASISStorageProvider>();
        provider.As<NextGenSoftware.OASIS.API.Core.Interfaces.IPrivateAccountStore>();
        provider.SetupAllProperties();
        provider.SetupGet(p => p.ProviderType).Returns(new EnumValue<ProviderType>(ProviderType.MongoDBOASIS));
        provider.SetupGet(p => p.ProviderCategory).Returns(new EnumValue<ProviderCategory>(ProviderCategory.Storage));
        provider.SetupGet(p => p.ProviderName).Returns("fixture");
        provider.SetupGet(p => p.IsProviderActivated).Returns(true);
        OASISResult<IAvatar> Missing() => new() { ErrorCode = OASISResultErrorCodes.RecordNotFound };
        // Core reads the caller's Wizard role from storage, never from the request, so the caller is a stored avatar.
        var callerId = Guid.NewGuid();
        IAvatar? StoredCaller() => caller == null ? null
            : new global::NextGenSoftware.OASIS.API.Core.Holons.Avatar { Id = callerId, AvatarType = new EnumValue<AvatarType>(caller.Value) };
        provider.Setup(p => p.LoadAvatar(callerId, It.IsAny<int>())).Returns(() => StoredCaller() is { } a ? new OASISResult<IAvatar>(a) : Missing());
        provider.Setup(p => p.LoadAvatarAsync(callerId, It.IsAny<int>())).ReturnsAsync(() => StoredCaller() is { } a ? new OASISResult<IAvatar>(a) : Missing());
        provider.Setup(p => p.LoadAvatarByEmail(It.IsAny<string>(), It.IsAny<int>())).Returns(Missing);
        provider.Setup(p => p.LoadAvatarByUsername(It.IsAny<string>(), It.IsAny<int>())).Returns(Missing);
        provider.Setup(p => p.LoadAvatarByEmailAsync(It.IsAny<string>(), It.IsAny<int>())).ReturnsAsync(Missing);
        provider.Setup(p => p.LoadAvatarByUsernameAsync(It.IsAny<string>(), It.IsAny<int>())).ReturnsAsync(Missing);
        provider.Setup(p => p.SaveAvatar(It.IsAny<IAvatar>())).Returns((IAvatar value) =>
        { stored = value; return new OASISResult<IAvatar>(value) { IsSaved = true }; });
        provider.Setup(p => p.SaveAvatarDetail(It.IsAny<IAvatarDetail>())).Returns((IAvatarDetail value) =>
            new OASISResult<IAvatarDetail>(value) { IsSaved = true });
        provider.Setup(p => p.SaveAvatarAsync(It.IsAny<IAvatar>())).ReturnsAsync((IAvatar value) =>
        { stored = value; return new OASISResult<IAvatar>(value) { IsSaved = true }; });
        provider.Setup(p => p.SaveAvatarDetailAsync(It.IsAny<IAvatarDetail>())).ReturnsAsync((IAvatarDetail value) =>
            new OASISResult<IAvatarDetail>(value) { IsSaved = true });

        var dna = new OASISDNA();
        dna.OASIS.HyperDriveMode = HyperDriveModes.Legacy;
        dna.OASIS.StorageProviders = new StorageProviderSettings { ProviderMethodCallTimeOutSeconds = 30 };
        dna.OASIS.Security ??= new SecuritySettings();
        dna.OASIS.Email ??= new EmailSettings();
        dna.OASIS.Email.DisableAllEmails = true;
        var routing = new ProviderManager(null, dna)
            { IsAutoFailOverEnabled = false, IsAutoReplicationEnabled = false, IsAutoLoadBalanceEnabled = false };
        Assert.True(routing.RegisterProvider(provider.Object));
        Assert.False(routing.SetAndActivateCurrentStorageProvider(provider.Object).IsError);

        var field = typeof(Program).GetField("_avatarManager", BindingFlags.Static | BindingFlags.NonPublic)!;
        var previous = field.GetValue(null);
        field.SetValue(null, Activator.CreateInstance(typeof(AvatarManager),
            BindingFlags.Instance | BindingFlags.NonPublic, null, new object[] { provider.Object, dna, routing }, null));
        try
        {
            var (_, body) = await CallGrpc("/oasis.web4.AvatarService/Register", new RegisterAvatarRequest
            {
                Title = "Mx", FirstName = "Test", LastName = "User", Email = "policy@example.invalid",
                Password = "fixture-password", Username = "policy-fixture", AvatarType = requested
            }, caller, callerId);
            var response = AvatarResponse.Parser.ParseFrom(body);
            Assert.False(response.IsError, response.Message);
            Assert.NotNull(stored);
            Assert.Equal(expected, stored!.AvatarType.Value);
        }
        finally { field.SetValue(null, previous); }
    }

    [Theory]
    [InlineData(null, "", true, "16")]                       // Unauthenticated
    [InlineData(AvatarType.User, "", true, "7")]             // PermissionDenied
    [InlineData(null, "SQLLiteDBOASIS", false, "16")]
    [InlineData(AvatarType.User, "SQLLiteDBOASIS", false, "7")]
    public async Task GrpcCallerCannotChangeNodeWideRouting(AvatarType? caller, string provider, bool global, string status)
    {
        using var node = new Node();
        var (grpcStatus, _) = await CallGrpc("/oasis.web4.AvatarService/Authenticate", new AuthenticateAvatarRequest
            { Username = "nobody", Password = "nothing", ProviderType = provider, SetGlobally = global }, caller);
        Assert.Equal(status, grpcStatus);
        node.AssertUnchanged();
    }

    public static IEnumerable<object?[]> RestCases()
    {
        foreach (var path in new[] { "sync", "async", "sync-custom", "async-custom", "engine", "engine-async" })
        foreach (var global in new[] { false, true })
        {
            yield return new object?[] { path, "SQLLiteDBOASIS", global, null, HttpStatusCode.Unauthorized };
            yield return new object?[] { path, "SQLLiteDBOASIS", global, AvatarType.User, HttpStatusCode.Forbidden };
            yield return new object?[] { path, "SQLLiteDBOASIS", global, AvatarType.Wizard, HttpStatusCode.OK };
        }
        yield return new object?[] { "async", "MongoDBOASIS", true, AvatarType.User, HttpStatusCode.Forbidden };
        yield return new object?[] { "async", "MongoDBOASIS", false, null, HttpStatusCode.OK };
        yield return new object?[] { "sync", "Default", false, null, HttpStatusCode.OK };
        yield return new object?[] { "async", "Default", false, AvatarType.User, HttpStatusCode.OK };
    }

    [Theory]
    [MemberData(nameof(RestCases))]
    public async Task RestCallerNeedsWizardToChangeNodeWideRouting(string path, string provider, bool global,
        AvatarType? caller, HttpStatusCode expected)
    {
        using var node = new Node();
        var builder = WebApplication.CreateBuilder();
        builder.Logging.ClearProviders();
        builder.WebHost.ConfigureKestrel(options => options.Listen(IPAddress.Loopback, 0));
        builder.Services.AddControllers(options => options.Filters.Add(new NodeRoutingAuthorizationFilter()))
            .ConfigureApplicationPartManager(parts =>
            {
                parts.ApplicationParts.Clear();
                parts.FeatureProviders.Add(new OnlyProbe());
            });
        await using var app = builder.Build();
        UseCaller(app, caller);
        app.MapControllers();
        await app.StartAsync();
        using var client = new HttpClient { BaseAddress = new Uri(Address(app)) };
        var body = $"{{\"providerType\":\"{provider}\",\"setGlobally\":{(global ? "true" : "false")}}}";
        using var response = await client.PostAsync(path.StartsWith("engine") ? "probe/" + path : $"probe/{path}/{provider}/{global}",
            new StringContent(body, System.Text.Encoding.UTF8, "application/json"));
        Assert.Equal(expected, response.StatusCode);
        if (caller != AvatarType.Wizard) node.AssertUnchanged();
        else Assert.Equal(ProviderType.SQLLiteDBOASIS, node.Manager.CurrentStorageProviderType.Value);
    }

    /// <summary>Every action that changes node-wide providers or saves node settings is for Wizards only.</summary>
    [Theory]
    [InlineData(typeof(ProviderController))]
    [InlineData(typeof(HyperDriveController))]
    public void NodeAdministrationActionsRequireWizard(Type controller)
    {
        var open = controller.GetMethods(BindingFlags.Instance | BindingFlags.Public | BindingFlags.DeclaredOnly)
            .Where(action => action.GetCustomAttributes<HttpMethodAttribute>().Any(verb => !verb.HttpMethods.Contains("GET"))
                || action.Name == "GetSubscriptionConfig")
            .Where(action => StatusFor(action, AvatarType.User) != 403 || StatusFor(action, AvatarType.Wizard) != null)
            .Select(action => action.Name).ToArray();
        Assert.True(open.Length == 0, $"{open.Length} open: " + string.Join(", ", open));
    }

    private static int? StatusFor(MethodInfo action, AvatarType caller)
    {
        var http = new DefaultHttpContext();
        http.Items["Avatar"] = new global::NextGenSoftware.OASIS.API.Core.Holons.Avatar
            { Id = Guid.NewGuid(), AvatarType = new EnumValue<AvatarType>(caller) };
        var context = new Microsoft.AspNetCore.Mvc.Filters.AuthorizationFilterContext(
            new ActionContext(http, new Microsoft.AspNetCore.Routing.RouteData(),
                new Microsoft.AspNetCore.Mvc.Abstractions.ActionDescriptor { EndpointMetadata = new List<object>() }),
            new List<Microsoft.AspNetCore.Mvc.Filters.IFilterMetadata>());
        foreach (var rule in action.GetCustomAttributes<global::AuthorizeAttribute>())
            if (context.Result == null) rule.OnAuthorization(context);
        return (context.Result as JsonResult)?.StatusCode;
    }

    /// <summary>A booted node with two registered providers; the first is the one everybody uses.</summary>
    private sealed class Node : IDisposable
    {
        private static readonly FieldInfo Instance = typeof(ProviderManager).GetField("_instance", BindingFlags.Static | BindingFlags.NonPublic)!;
        private static readonly PropertyInfo Booted = typeof(Boot).GetProperty(nameof(Boot.IsOASISBooted))!;
        private readonly object? _manager = Instance.GetValue(null);
        private readonly object? _booted = Booted.GetValue(null);
        private readonly OASISDNA _dna = OASISDNAManager.OASISDNA;
        private readonly IOASISStorageProvider _current = Provider(ProviderType.MongoDBOASIS);
        public ProviderManager Manager { get; }

        public Node()
        {
            var dna = new OASISDNA();
            dna.OASIS.HyperDriveMode = HyperDriveModes.Legacy;
            dna.OASIS.StorageProviders ??= new StorageProviderSettings();
            Manager = new ProviderManager(null, dna);
            Assert.True(Manager.RegisterProvider(_current));
            Assert.True(Manager.RegisterProvider(Provider(ProviderType.SQLLiteDBOASIS)));
            Assert.False(Manager.SetAndActivateCurrentStorageProvider(ProviderType.MongoDBOASIS, false).IsError);
            Manager.OverrideProviderType = false;
            OASISDNAManager.OASISDNA = dna;
            Instance.SetValue(null, Manager);
            Booted.SetValue(null, true);
        }

        public void AssertUnchanged()
        {
            Assert.Same(_current, Manager.CurrentStorageProvider);
            Assert.Null(Manager.DefaultGlobalStorageProvider);
            Assert.False(Manager.OverrideProviderType);
        }

        public void Dispose()
        {
            Instance.SetValue(null, _manager);
            Booted.SetValue(null, _booted);
            OASISDNAManager.OASISDNA = _dna;
        }

        private static IOASISStorageProvider Provider(ProviderType type)
        {
            var provider = new Mock<IOASISStorageProvider>();
            provider.As<NextGenSoftware.OASIS.API.Core.Interfaces.IPrivateAccountStore>();
            provider.SetupAllProperties();
            provider.SetupGet(p => p.ProviderType).Returns(new EnumValue<ProviderType>(type));
            provider.SetupGet(p => p.ProviderCategory).Returns(new EnumValue<ProviderCategory>(ProviderCategory.Storage));
            provider.SetupGet(p => p.ProviderName).Returns(type.ToString());
            provider.SetupGet(p => p.IsProviderActivated).Returns(true);
            return provider.Object;
        }
    }

    [Fact]
    public void ShippingHostRegistersTheFilter()
    {
        var source = typeof(Startup).GetMethod("ConfigureMvcFilters", BindingFlags.Static | BindingFlags.NonPublic)!;
        var options = new MvcOptions();
        source.Invoke(null, new object[] { options });
        Assert.Contains(options.Filters, filter => filter is NodeRoutingAuthorizationFilter);
    }

    private sealed class OnlyProbe : Microsoft.AspNetCore.Mvc.Controllers.ControllerFeatureProvider,
        Microsoft.AspNetCore.Mvc.ApplicationParts.IApplicationFeatureProvider<Microsoft.AspNetCore.Mvc.Controllers.ControllerFeature>
    {
        void Microsoft.AspNetCore.Mvc.ApplicationParts.IApplicationFeatureProvider<Microsoft.AspNetCore.Mvc.Controllers.ControllerFeature>
            .PopulateFeature(IEnumerable<Microsoft.AspNetCore.Mvc.ApplicationParts.ApplicationPart> parts,
                Microsoft.AspNetCore.Mvc.Controllers.ControllerFeature feature) => feature.Controllers.Add(typeof(ProbeController).GetTypeInfo());
    }

    /// <summary>Calls the shipping base-controller methods the way the real routes do, ignoring the result.</summary>
    [Route("probe")]
    public class ProbeController : OASISControllerBase
    {
        [HttpPost("sync/{providerType}/{setGlobally}")]
        public IActionResult Sync(ProviderType providerType, bool setGlobally = false)
        { GetAndActivateProvider(providerType, setGlobally); return Ok(); }

        [HttpPost("async/{providerType}/{setGlobally}")]
        public async Task<IActionResult> Async(ProviderType providerType, bool setGlobally = false)
        { await GetAndActivateProviderAsync(providerType, setGlobally); return Ok(); }

        [HttpPost("sync-custom/{providerType}/{setGlobally}")]
        public IActionResult SyncCustom(ProviderType providerType, bool setGlobally = false)
        { GetAndActivateProvider(providerType, null, false, setGlobally); return Ok(); }

        [HttpPost("async-custom/{providerType}/{setGlobally}")]
        public async Task<IActionResult> AsyncCustom(ProviderType providerType, bool setGlobally = false)
        { await GetAndActivateProviderAsync(providerType, null, false, setGlobally); return Ok(); }

        [HttpPost("engine")]
        public IActionResult Engine([FromBody] OASISRequest request)
        { ConfigureOASISEngine<bool>(request); return Ok(); }

        [HttpPost("engine-async")]
        public async Task<IActionResult> EngineAsync([FromBody] OASISRequest request)
        { await ConfigureOASISEngineAsync<bool>(request); return Ok(); }
    }

    private static void UseCaller(IApplicationBuilder app, AvatarType? caller, Guid? callerId = null) => app.Use(async (context, next) =>
    {
        if (caller != null)
            context.Items["Avatar"] = new global::NextGenSoftware.OASIS.API.Core.Holons.Avatar { Id = callerId ?? Guid.NewGuid(), AvatarType = new EnumValue<AvatarType>(caller.Value) };
        await next(context);
    });

    private static string Address(WebApplication app)
        => app.Services.GetRequiredService<IServer>().Features.Get<IServerAddressesFeature>()!.Addresses.Single();

    internal static async Task<(string Status, byte[] Body)> CallGrpc(string method, IMessage message, AvatarType? caller, Guid? callerId = null)
    {
        var builder = WebApplication.CreateBuilder();
        builder.Logging.ClearProviders();
        builder.WebHost.ConfigureKestrel(options => options.Listen(IPAddress.Loopback, 0, o => o.Protocols = HttpProtocols.Http2));
        builder.Services.AddGrpc(options => options.Interceptors.Add<OASISGrpcAuthorizationInterceptor>());
        await using var app = builder.Build();
        UseCaller(app, caller, callerId);
        app.MapGrpcService<AvatarGrpcService>();
        await app.StartAsync();
        using var client = new HttpClient { BaseAddress = new Uri(Address(app)), Timeout = TimeSpan.FromSeconds(30) };
        var payload = message.ToByteArray();
        var frame = new byte[payload.Length + 5];
        BinaryPrimitives.WriteInt32BigEndian(frame.AsSpan(1, 4), payload.Length);
        payload.CopyTo(frame, 5);
        using var request = new HttpRequestMessage(HttpMethod.Post, method)
        {
            Version = HttpVersion.Version20, VersionPolicy = HttpVersionPolicy.RequestVersionExact, Content = new ByteArrayContent(frame)
        };
        request.Content.Headers.ContentType = new MediaTypeHeaderValue("application/grpc");
        request.Headers.TryAddWithoutValidation("TE", "trailers");
        using var response = await client.SendAsync(request);
        var bytes = await response.Content.ReadAsByteArrayAsync();
        var status = response.TrailingHeaders.TryGetValues("grpc-status", out var trailing) ? trailing.Single()
            : response.Headers.TryGetValues("grpc-status", out var leading) ? leading.Single() : "missing";
        return (status, bytes.Length >= 5 ? bytes[5..] : Array.Empty<byte>());
    }
}

public class SubscriptionSecretsTests
{
    [Xunit.Fact]
    public void ReadsHideTheSecretsAndUpdatesKeepThem()
    {
        var stored = new NextGenSoftware.OASIS.API.DNA.SubscriptionConfig { PlanType = "Gold" };
        (stored.Stripe.SecretKey, stored.Stripe.WebhookSecret, stored.Stripe.PublishableKey) = ("dummy-a", "dummy-b", "public");
        var read = NextGenSoftware.OASIS.API.ONODE.WebAPI.Helpers.SubscriptionConfigRedactor.WithoutSecrets(stored);
        Xunit.Assert.Equal(("", "", "public", "Gold"), (read.Stripe.SecretKey, read.Stripe.WebhookSecret, read.Stripe.PublishableKey, read.PlanType));
        Xunit.Assert.Equal("dummy-a", stored.Stripe.SecretKey);
        var kept = NextGenSoftware.OASIS.API.ONODE.WebAPI.Helpers.SubscriptionConfigRedactor.KeepStored(read, stored);
        Xunit.Assert.Equal(("dummy-a", "dummy-b"), (kept.Stripe.SecretKey, kept.Stripe.WebhookSecret));
        kept = NextGenSoftware.OASIS.API.ONODE.WebAPI.Helpers.SubscriptionConfigRedactor.KeepStored(
            new() { Stripe = new() { SecretKey = "dummy-new" } }, stored);
        Xunit.Assert.Equal(("dummy-new", "dummy-b"), (kept.Stripe.SecretKey, kept.Stripe.WebhookSecret));
    }
}

