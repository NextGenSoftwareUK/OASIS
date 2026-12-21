using System.Security.Cryptography;
using System.Text;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.WebUtilities;
using Microsoft.Extensions.DependencyInjection;
using NextGenSoftware.OASIS.API.ONODE.WebAPI.Controllers;

namespace NextGenSoftware.OASIS.API.ONODE.WebAPI.UnitTests;

/// <summary>
/// /oauth/authorize in JSON mode (Accept: application/json) is for the OASIS sign-in hub: the same checks as the 302 path, the
/// reply is { redirect_url }, never cached, and only the hub origins may read it from a browser.
/// </summary>
[Collection("COSMIC hosted global state")]
public sealed class OidcAuthorizeJsonTests
{
    private const string Verifier = "dBjftJeZ4CVP-mB92K27uhbUJU1p1r_wW1gFWFOEjXk";
    private static readonly string Challenge = Convert.ToBase64String(SHA256.HashData(Encoding.ASCII.GetBytes(Verifier))).TrimEnd('=').Replace('+', '-').Replace('/', '_');
    private const string Hub = "https://oasisomniverse.one";

    private static OidcController Json(OidcTestHost host, bool signedIn = true)
    {
        var controller = host.Controller(signedIn ? host.Signer : null);
        controller.HttpContext.Request.Headers.Accept = "application/json";
        return controller;
    }

    [Fact]
    public void A_signed_in_avatar_gets_the_redirect_url_with_the_code_and_state_as_JSON_that_is_never_cached()
    {
        using var host = new OidcTestHost();
        var controller = Json(host);

        var result = controller.Authorize("code", OidcTestHost.PublicId, OidcTestHost.PublicRegistered, "openid", "st-1", Challenge, "S256");

        var ok = Assert.IsType<OkObjectResult>(result);
        var url = OidcTestHost.Json(ok).GetProperty("redirect_url").GetString()!;
        Assert.StartsWith(OidcTestHost.PublicRegistered + "?", url);
        var query = QueryHelpers.ParseQuery(new Uri(url).Query);
        Assert.False(string.IsNullOrEmpty(query["code"]));
        Assert.Equal("st-1", query["state"].ToString());
        Assert.Equal(new[] { "redirect_url" }, OidcTestHost.Json(ok).EnumerateObject().Select(p => p.Name).ToArray());
        Assert.Equal("no-store", controller.Response.Headers.CacheControl.ToString());
        Assert.Contains("Accept", controller.Response.Headers.Vary.ToString());
    }

    [Fact]
    public void The_302_path_is_unchanged_without_the_JSON_accept_header()
    {
        using var host = new OidcTestHost();

        var result = host.Controller(host.Signer).Authorize("code", OidcTestHost.PublicId, OidcTestHost.PublicRegistered, "openid", "st-2", Challenge, "S256");

        Assert.IsType<RedirectResult>(result);
    }

    [Fact]
    public void An_unknown_client_or_unregistered_redirect_uri_gets_no_code_and_no_url()
    {
        using var host = new OidcTestHost();

        var unknown = Json(host).Authorize("code", "nobody", OidcTestHost.PublicRegistered, "openid", "s", Challenge, "S256");
        var wrongUri = Json(host).Authorize("code", OidcTestHost.PublicId, "https://evil.example/cb", "openid", "s", Challenge, "S256");

        Assert.IsType<BadRequestObjectResult>(unknown);
        Assert.IsType<BadRequestObjectResult>(wrongUri);
    }

    [Theory]
    [InlineData(null, null)]
    [InlineData("short", "S256")]
    [InlineData(Verifier, "plain")]
    public void A_missing_or_wrong_PKCE_challenge_gives_an_error_url_and_no_code(string? challenge, string? method)
    {
        using var host = new OidcTestHost();

        var result = Json(host).Authorize("code", OidcTestHost.PublicId, OidcTestHost.PublicRegistered, "openid", "s", challenge, method);

        var url = OidcTestHost.Json(Assert.IsType<OkObjectResult>(result)).GetProperty("redirect_url").GetString()!;
        var query = QueryHelpers.ParseQuery(new Uri(url).Query);
        Assert.Equal("invalid_request", query["error"].ToString());
        Assert.False(query.ContainsKey("code"));
    }

    [Fact]
    public void Without_a_signed_in_avatar_the_answer_is_login_required_and_has_no_code()
    {
        using var host = new OidcTestHost();

        var result = Json(host, signedIn: false).Authorize("code", OidcTestHost.PublicId, OidcTestHost.PublicRegistered, "openid", "s", Challenge, "S256");

        var url = OidcTestHost.Json(Assert.IsType<OkObjectResult>(result)).GetProperty("redirect_url").GetString()!;
        var query = QueryHelpers.ParseQuery(new Uri(url).Query);
        Assert.Equal("login_required", query["error"].ToString());
        Assert.False(query.ContainsKey("code"));
    }

    private static async Task<DefaultHttpContext> Browser(string origin, string method = "GET", params string[] hubs)
    {
        var services = new ServiceCollection();
        services.AddLogging(); services.AddCors();
        await using var provider = services.BuildServiceProvider();
        var app = new ApplicationBuilder(provider);
        Startup.ConfigureBrowserCors(app, new NextGenSoftware.OASIS.API.DNA.SandboxSettings(), null, hubs);
        app.Run(c => c.Response.StartAsync());
        var context = new DefaultHttpContext { RequestServices = provider };
        context.Request.Method = method;
        context.Request.Path = "/oauth/authorize";
        context.Request.Headers.Origin = origin;
        if (method == "OPTIONS")
        {
            context.Request.Headers.AccessControlRequestMethod = "GET";
            context.Request.Headers.AccessControlRequestHeaders = "authorization,accept";
        }
        await app.Build()(context);
        return context;
    }

    [Fact]
    public async Task Only_the_hub_origin_gets_CORS_headers_on_authorize()
    {
        var hub = await Browser(Hub, "OPTIONS", Hub);
        var client = await Browser("https://app.example", "OPTIONS", Hub);
        var preflightHub = await Browser(Hub, "OPTIONS", Hub);
        var preflightClient = await Browser("https://app.example", "OPTIONS", Hub);

        Assert.Equal(Hub, hub.Response.Headers.AccessControlAllowOrigin.ToString());
        Assert.Equal("", client.Response.Headers.AccessControlAllowOrigin.ToString());
        Assert.Equal(Hub, preflightHub.Response.Headers.AccessControlAllowOrigin.ToString());
        Assert.Equal("", preflightHub.Response.Headers.AccessControlAllowCredentials.ToString());
        Assert.Equal("", preflightClient.Response.Headers.AccessControlAllowOrigin.ToString());
    }

    [Fact]
    public async Task With_no_hub_origins_nobody_gets_CORS_headers_on_authorize()
    {
        var context = await Browser(Hub, "OPTIONS");

        Assert.Equal("", context.Response.Headers.AccessControlAllowOrigin.ToString());
    }
}
