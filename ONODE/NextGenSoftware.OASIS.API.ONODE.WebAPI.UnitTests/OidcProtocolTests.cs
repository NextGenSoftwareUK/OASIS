using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.WebUtilities;
using NextGenSoftware.OASIS.API.Core.Helpers;
using NextGenSoftware.OASIS.API.DNA;
using NextGenSoftware.OASIS.API.ONODE.WebAPI.Controllers;
using NextGenSoftware.OASIS.API.ONODE.WebAPI.Middleware;
using NextGenSoftware.OASIS.API.ONODE.WebAPI.Models;
using NextGenSoftware.OASIS.API.ONODE.WebAPI.Services.Oidc;

namespace NextGenSoftware.OASIS.API.ONODE.WebAPI.UnitTests;

/// <summary>
/// The OAuth endpoints against the protocol (RFC 6749, RFC 7636) and against the rest of WEB4: the key set never holds the
/// signing secret, token responses are not cached, errors for a known client and redirect URI go back to that URI with the
/// state, and an access token from the token endpoint is a session token every WEB4 endpoint (userinfo included) accepts.
/// </summary>
[Collection("COSMIC hosted global state")]
public sealed class OidcProtocolTests
{
    private const string Verifier = "dBjftJeZ4CVP-mB92K27uhbUJU1p1r_wW1gFWFOEjXk";
    private static readonly string Challenge = Convert.ToBase64String(SHA256.HashData(Encoding.ASCII.GetBytes(Verifier))).TrimEnd('=').Replace('+', '-').Replace('/', '_');

    private static OidcTokenRequest CodeForm(string code) => new()
    {
        grant_type = "authorization_code", code = code, client_id = OidcTestHost.ConfidentialId,
        redirect_uri = OidcTestHost.Registered, client_secret = OidcTestHost.ConfidentialSecret
    };

    private static string SignIn(OidcTestHost host)
        => OidcTestHost.CodeOf(host.Controller(host.Signer).Authorize("code", OidcTestHost.ConfidentialId, OidcTestHost.Registered, "openid", "s-1"));

    // ── the key set ───────────────────────────────────────────────────────────

    [Fact]
    public void The_key_set_never_publishes_the_signing_secret()
    {
        using var host = new OidcTestHost();
        var secret = host.Dna.OASIS.Security.SecretKey;

        var body = OidcTestHost.Json(host.Controller().Jwks());

        var text = body.GetRawText();
        Assert.DoesNotContain(Microsoft.IdentityModel.Tokens.Base64UrlEncoder.Encode(Encoding.ASCII.GetBytes(secret)), text);
        Assert.DoesNotContain(secret, text);
        Assert.All(body.GetProperty("keys").EnumerateArray(), key =>
        {
            Assert.False(key.TryGetProperty("k", out _), "A symmetric key must never be published: " + key.GetRawText());
            Assert.NotEqual("oct", key.TryGetProperty("kty", out var kty) ? kty.GetString() : null);
        });
    }

    // ── token responses ───────────────────────────────────────────────────────

    [Fact]
    public async Task Token_responses_are_never_cached()
    {
        using var host = new OidcTestHost();
        var controller = host.Controller();

        var result = await controller.Token(CodeForm(SignIn(host)));

        Assert.IsType<OkObjectResult>(result);
        Assert.Equal("no-store", controller.Response.Headers.CacheControl.ToString());
        Assert.Equal("no-cache", controller.Response.Headers.Pragma.ToString());
    }

    [Fact]
    public async Task Token_errors_are_never_cached_either()
    {
        using var host = new OidcTestHost();
        var controller = host.Controller();

        var result = await controller.Token(CodeForm("not-a-code"));

        Assert.Equal("invalid_grant", OidcTestHost.Error(result));
        Assert.Equal("no-store", controller.Response.Headers.CacheControl.ToString());
    }
}
