using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Cors.Infrastructure;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Net.Http.Headers;
using CoreAvatar = NextGenSoftware.OASIS.API.Core.Holons.Avatar;
using NextGenSoftware.OASIS.API.Core.Interfaces;
using NextGenSoftware.OASIS.API.ONODE.WebAPI.Controllers;
using NextGenSoftware.OASIS.API.ONODE.WebAPI.Helpers;
using NextGenSoftware.OASIS.Common;

namespace NextGenSoftware.OASIS.API.ONODE.WebAPI.UnitTests;

public sealed class SandboxSessionRenewalTests
{
    [Fact]
    public async Task NonLoopbackRailwayProxyPublishesSecureRefreshCookie()
    {
        var services = new ServiceCollection();
        services.AddLogging();
        await using var provider = services.BuildServiceProvider();
        var app = new ApplicationBuilder(provider);
        // The Railway edge reaches the app from a private network address, which the default trusted networks cover.
        var options = NextGenSoftware.OASIS.API.Core.Services.Hosting.TrustedProxyForwarding.CreateOptions(
            NextGenSoftware.OASIS.API.DNA.SecuritySettings.DefaultTrustedProxyNetworks);
        Assert.Empty(options.KnownProxies);
        Assert.Equal(1, options.ForwardLimit);
        app.UseForwardedHeaders(options);
        app.Run(context =>
        {
            Assert.True(context.Request.IsHttps);
            AvatarSessionCookie.Append(context, "controlled-refresh");
            return Task.CompletedTask;
        });
        var context = new DefaultHttpContext { RequestServices = provider };
        context.Connection.RemoteIpAddress = System.Net.IPAddress.Parse("10.23.45.67");
        context.Request.Scheme = "http";
        context.Request.Headers["X-Forwarded-Proto"] = "https";
        await app.Build()(context);
        Assert.True(SetCookieHeaderValue.Parse(Assert.Single(context.Response.Headers.SetCookie)).Secure);
    }

    [Theory]
    [InlineData(true, 3)]
    [InlineData(false, 3)]
    [InlineData(true, 0)]
    [InlineData(true, -1)]
    public void SharedCookieOptionsPreserveExpiryAndTransportBoundary(bool secure, int days)
    {
        var now = new DateTime(2026, 11, 1, 12, 0, 0, DateTimeKind.Utc);
        var options = AvatarSessionCookie.CreateOptions(secure, days, now);
        Assert.True(options.HttpOnly);
        Assert.Equal(secure, options.Secure);
        Assert.Equal(Microsoft.AspNetCore.Http.SameSiteMode.Lax, options.SameSite);
        Assert.Equal("/", options.Path);
        Assert.Equal(now.AddDays(days > 0 ? days : 7), options.Expires!.Value.UtcDateTime);
    }

    [Fact]
    public void SuccessfulDemoPublishesTheSameAvatarAndItsRefreshCookie()
    {
        var context = new DefaultHttpContext();
        context.Request.Scheme = "https";
        var avatar = new CoreAvatar { Id = Guid.NewGuid(), Username = "sandbox-controlled",
            JwtToken = "controlled-jwt", RefreshToken = "controlled-refresh" };
        var authenticated = new OASISResult<IAvatar> { Result = avatar };
        var response = SandboxController.CompleteSession(context, authenticated);
        var published = Assert.IsType<OkObjectResult>(response.Result);
        Assert.Same(authenticated, published.Value);
        var cookie = SetCookieHeaderValue.Parse(Assert.Single(context.Response.Headers.SetCookie));
        Assert.Equal("refreshToken", cookie.Name.ToString());
        Assert.Equal("controlled-refresh", cookie.Value.ToString());
        Assert.True(cookie.HttpOnly);
        Assert.True(cookie.Secure);
        Assert.Equal("lax", cookie.SameSite.ToString().ToLowerInvariant());
        Assert.Equal("/", cookie.Path.ToString());
        Assert.True(cookie.Expires > DateTimeOffset.UtcNow);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public void IncompleteAuthenticationCannotReleaseABearerOrCookie(bool missingJwt)
    {
        var context = new DefaultHttpContext();
        var result = new OASISResult<IAvatar> { Result = new CoreAvatar {
            JwtToken = missingJwt ? null : "controlled-jwt",
            RefreshToken = missingJwt ? "controlled-refresh" : null } };
        var response = Assert.IsType<ObjectResult>(SandboxController.CompleteSession(context, result).Result);
        Assert.Equal(503, response.StatusCode);
        var error = Assert.IsType<OASISResult<IAvatar>>(response.Value);
        Assert.True(error.IsError);
        Assert.Null(error.Result);
        Assert.Equal("AUTH_SESSION_INCOMPLETE", error.ErrorCode);
        Assert.Equal(0, context.Response.Headers.SetCookie.Count);
    }

    [Fact]
    public void FailedAuthenticationDoesNotIssueARefreshCookie()
    {
        var context = new DefaultHttpContext();
        var response = SandboxController.CompleteSession(context, new OASISResult<IAvatar> { IsError = true, Message = "controlled error" });
        Assert.IsType<BadRequestObjectResult>(response.Result);
        Assert.Equal(0, context.Response.Headers.SetCookie.Count);
    }

    [Fact]
    public void MissingRefreshCredentialIsRejectedBeforeCookiePublication()
    {
        var context = new DefaultHttpContext();
        Assert.Throws<ArgumentException>(() => AvatarSessionCookie.Append(context, ""));
        Assert.Equal(0, context.Response.Headers.SetCookie.Count);
    }

    [Fact]
    public void LogoutClearsTheSameRefreshCookieScope()
    {
        var context = new DefaultHttpContext(); context.Request.Scheme = "https";
        AvatarSessionCookie.Clear(context);
        var cookie = SetCookieHeaderValue.Parse(Assert.Single(context.Response.Headers.SetCookie));
        Assert.Equal("refreshToken", cookie.Name.ToString());
        Assert.Equal("/", cookie.Path.ToString());
        Assert.True(cookie.HttpOnly); Assert.True(cookie.Secure);
        Assert.True(cookie.Expires < DateTimeOffset.UtcNow);
    }

    [Theory]
    [InlineData("https://web4.oasisomniverse.one", false, "production", true)]
    [InlineData("https://web4.oasisomniverse.one", true, "dev", true)]
    [InlineData("https://sandbox.web4.oasisomniverse.one", false, "dev", false)]
    [InlineData("https://sandbox.web4.oasisomniverse.one", true, "dev", true)]
    [InlineData("https://sandbox.web4.oasisomniverse.one", true, "production", false)]
    [InlineData("https://sandbox.web4.oasisomniverse.one.attacker.example", true, "dev", false)]
    [InlineData("https://dev.web4.oasisomniverse.one", true, "dev", false)]
    [InlineData("https://sandbox.web4.oasisomniverse.one", true, "staging", false)]
    [InlineData("https://third-party.example", true, "dev", false)]
    [InlineData("https://web4.oasisomniverse.one.attacker.example", false, "production", false)]
    public async Task ActualPreflightAllowsCredentialCookiesOnlyForTheExactFirstParty(
        string origin, bool allowDevelopmentPreview, string railwayEnvironment, bool credentialed)
    {
        var services = new ServiceCollection();
        services.AddLogging(); services.AddCors();
        await using var provider = services.BuildServiceProvider();
        var app = new ApplicationBuilder(provider);
        var sandbox = new NextGenSoftware.OASIS.API.DNA.SandboxSettings
        {
            EnableDevelopmentWeb4Preview = allowDevelopmentPreview
        };
        Startup.ConfigureBrowserCors(app, sandbox,
            name => name == "RAILWAY_ENVIRONMENT_NAME" ? railwayEnvironment : null);
        var invoked = false;
        app.Run(context => { invoked = true; return Task.CompletedTask; });
        var context = new DefaultHttpContext { RequestServices = provider };
        context.Request.Method = "OPTIONS";
        context.Request.Headers.Origin = origin;
        context.Request.Headers.AccessControlRequestMethod = "POST";
        context.Request.Headers.AccessControlRequestHeaders = "authorization,content-type,idempotency-key";
        await app.Build()(context);
        Assert.False(invoked);
        Assert.Equal(204, context.Response.StatusCode);
        Assert.Equal(credentialed ? origin : "*", context.Response.Headers.AccessControlAllowOrigin.ToString());
        Assert.Equal(credentialed ? "true" : "", context.Response.Headers.AccessControlAllowCredentials.ToString());
        Assert.Contains("Origin", context.Response.Headers.Vary.ToString());
    }

    [Fact]
    public void BothBrowserPoliciesExposeTheOriginalOperationIdentity()
    {
        foreach (var configure in new Action<CorsPolicyBuilder>[] {
            Startup.ConfigureCorsPolicy, policy => Startup.ConfigureSessionCookieCorsPolicy(policy) })
        {
            var builder = new CorsPolicyBuilder(); configure(builder);
            Assert.Contains("X-OASIS-Operation-Id", builder.Build().ExposedHeaders);
        }
    }
}
