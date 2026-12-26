using System.Security.Cryptography;
using System.Text;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.WebUtilities;
using NextGenSoftware.OASIS.API.ONODE.WebAPI.Controllers;

namespace NextGenSoftware.OASIS.API.ONODE.WebAPI.UnitTests;

/// <summary>
/// /oauth/authorize in JSON mode is for the OASIS sign-in hub only: a request from a hub origin (OASIS.Security.Oidc.HubOrigins)
/// whose parsed Accept header prefers application/json gets { redirect_url } after the same checks as the 302 path. Every other
/// request, including one from a client's own origin or an SDK that always sends Accept: application/json, gets the 302, and no
/// answer is ever cached.
/// </summary>
[Collection("COSMIC hosted global state")]
public sealed class OidcAuthorizeJsonTests
{
    private const string Verifier = "dBjftJeZ4CVP-mB92K27uhbUJU1p1r_wW1gFWFOEjXk";
    private static readonly string Challenge = Convert.ToBase64String(SHA256.HashData(Encoding.ASCII.GetBytes(Verifier))).TrimEnd('=').Replace('+', '-').Replace('/', '_');
    private const string Hub = "https://signin.oasis.test";
    private const string AxiosAccept = "application/json, text/plain, */*";

    private static OidcTestHost HubHost() => new(oidc => oidc.HubOrigins = new() { Hub });

    private static OidcController Request(OidcTestHost host, string? origin, string? accept, bool signedIn = true)
    {
        var controller = host.Controller(signedIn ? host.Signer : null);
        if (origin != null) controller.HttpContext.Request.Headers.Origin = origin;
        if (accept != null) controller.HttpContext.Request.Headers.Accept = accept;
        return controller;
    }

    private static IActionResult Authorize(OidcController controller, string client = OidcTestHost.PublicId, string redirect = OidcTestHost.PublicRegistered)
        => controller.Authorize("code", client, redirect, "openid", "st-1", Challenge, "S256");

    private static string RedirectUrl(IActionResult result) => OidcTestHost.Json(Assert.IsType<OkObjectResult>(result)).GetProperty("redirect_url").GetString()!;

    [Theory]
    [InlineData("application/json")]
    [InlineData(AxiosAccept)]
    [InlineData("text/plain;q=0.5, application/json")]
    public void The_hub_asking_for_JSON_gets_the_redirect_url_with_the_code_and_state_never_cached(string accept)
    {
        using var host = HubHost();
        var controller = Request(host, Hub, accept);

        var result = Authorize(controller);

        var body = OidcTestHost.Json(Assert.IsType<OkObjectResult>(result));
        Assert.Equal(new[] { "redirect_url" }, body.EnumerateObject().Select(p => p.Name).ToArray());
        var url = body.GetProperty("redirect_url").GetString()!;
        Assert.StartsWith(OidcTestHost.PublicRegistered + "?", url);
        var query = QueryHelpers.ParseQuery(new Uri(url).Query);
        Assert.False(string.IsNullOrEmpty(query["code"]));
        Assert.Equal("st-1", query["state"].ToString());
        Assert.Equal("no-store", controller.Response.Headers.CacheControl.ToString());
        var vary = controller.Response.Headers.Vary.ToString();
        Assert.Contains("Accept", vary);
        Assert.Contains("Origin", vary);
    }

    [Theory]
    [InlineData(null, "application/json")]                       // the WEB4 npm SDK from a server: no Origin, always application/json
    [InlineData("https://app.example", AxiosAccept)]             // a client's own origin with axios's default Accept
    [InlineData("https://app.example", "application/json")]
    [InlineData("https://signin.oasis.test.evil.example", "application/json")]
    [InlineData("http://signin.oasis.test", "application/json")] // not the configured scheme
    [InlineData(Hub, "application/json;q=0")]                    // refused explicitly
    [InlineData(Hub, "text/html, application/json;q=0.9")]       // prefers HTML
    [InlineData(Hub, "text/html,application/xhtml+xml,application/xml;q=0.9,*/*;q=0.8")] // a browser navigation
    [InlineData(Hub, "application/jsonx")]
    [InlineData(Hub, null)]
    public void Every_request_that_is_not_the_hub_asking_for_JSON_gets_the_normal_302(string? origin, string? accept)
    {
        using var host = HubHost();
        var controller = Request(host, origin, accept);

        var result = Authorize(controller);

        Assert.StartsWith(OidcTestHost.PublicRegistered + "?code=", Assert.IsType<RedirectResult>(result).Url);
        Assert.Equal("no-store", controller.Response.Headers.CacheControl.ToString());
    }

    [Fact]
    public void With_no_hub_origins_configured_nobody_gets_JSON()
    {
        using var host = new OidcTestHost();
        var controller = Request(host, Hub, "application/json");

        Assert.IsType<RedirectResult>(Authorize(controller));
    }

    [Fact]
    public void An_unknown_client_or_unregistered_redirect_uri_gets_a_400_with_no_url_that_is_never_cached()
    {
        using var host = HubHost();
        var unknown = Request(host, Hub, "application/json");
        var wrongUri = Request(host, Hub, "application/json");

        var unknownResult = Authorize(unknown, client: "nobody");
        var wrongUriResult = Authorize(wrongUri, redirect: "https://evil.example/cb");

        Assert.Equal(400, Assert.IsType<BadRequestObjectResult>(unknownResult).StatusCode);
        Assert.Equal(400, Assert.IsType<BadRequestObjectResult>(wrongUriResult).StatusCode);
        Assert.False(OidcTestHost.Json(unknownResult).TryGetProperty("redirect_url", out _));
        Assert.Equal("no-store", unknown.Response.Headers.CacheControl.ToString());
        Assert.Equal("no-store", wrongUri.Response.Headers.CacheControl.ToString());
    }

    [Theory]
    [InlineData(null, null)]
    [InlineData("short", "S256")]
    [InlineData(Verifier, "plain")]
    public void A_missing_or_wrong_PKCE_challenge_gives_an_error_url_and_no_code_never_cached(string? challenge, string? method)
    {
        using var host = HubHost();
        var controller = Request(host, Hub, "application/json");

        var result = controller.Authorize("code", OidcTestHost.PublicId, OidcTestHost.PublicRegistered, "openid", "s", challenge, method);

        var query = QueryHelpers.ParseQuery(new Uri(RedirectUrl(result)).Query);
        Assert.Equal("invalid_request", query["error"].ToString());
        Assert.False(query.ContainsKey("code"));
        Assert.Equal("no-store", controller.Response.Headers.CacheControl.ToString());
    }

    [Fact]
    public void Without_a_signed_in_avatar_the_hub_gets_login_required_and_no_code()
    {
        using var host = HubHost();

        var result = Authorize(Request(host, Hub, "application/json", signedIn: false));

        var query = QueryHelpers.ParseQuery(new Uri(RedirectUrl(result)).Query);
        Assert.Equal("login_required", query["error"].ToString());
        Assert.False(query.ContainsKey("code"));
    }
}
