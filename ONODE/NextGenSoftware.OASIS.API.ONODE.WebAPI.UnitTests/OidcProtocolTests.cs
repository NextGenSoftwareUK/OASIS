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
/// state, and an access token from the token endpoint for a client granted the full-access scope is a session token every
/// WEB4 endpoint (userinfo included) accepts.
/// </summary>
[Collection("COSMIC hosted global state")]
public sealed class OidcProtocolTests
{
    private const string Verifier = "dBjftJeZ4CVP-mB92K27uhbUJU1p1r_wW1gFWFOEjXk";
    private static readonly string Challenge = Convert.ToBase64String(SHA256.HashData(Encoding.ASCII.GetBytes(Verifier))).TrimEnd('=').Replace('+', '-').Replace('/', '_');

    private static OidcTokenRequest CodeForm(string code) => new()
    {
        grant_type = "authorization_code", code = code, client_id = OidcTestHost.ConfidentialId,
        redirect_uri = OidcTestHost.Registered, client_secret = OidcTestHost.ConfidentialSecret, code_verifier = Verifier
    };

    private static string SignIn(OidcTestHost host, string scope = "openid")
        => OidcTestHost.CodeOf(host.Controller(host.Signer).Authorize("code", OidcTestHost.ConfidentialId, OidcTestHost.Registered, scope, "s-1", Challenge, "S256"));

    /// <summary>The confidential client may have the full-access scope, so its token is the WEB4 session token.</summary>
    private static void AllowFullAccess(OidcSettings oidc)
        => oidc.Clients[0].AllowedScopes = new() { "openid", "profile", "email", "oasis_api" };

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

    // ── with the full-access scope the access token is a WEB4 session token ──

    [Theory]
    [InlineData(OidcTestHost.Issuer)]
    [InlineData("")]
    public async Task The_full_access_token_from_a_code_is_accepted_by_WEB4_and_bound_to_the_new_session(string issuer)
    {
        using var host = new OidcTestHost(oidc => { oidc.Issuer = issuer; AllowFullAccess(oidc); }, HyperDriveModes.V2);

        var access = OidcTestHost.Prop(await host.Controller().Token(CodeForm(SignIn(host, "openid oasis_api"))), "access_token");

        var principal = OasisJwtValidation.Validate(access, host.Dna.OASIS.Security.SecretKey, host.Dna.OASIS.Security.Oidc.Issuer);
        Assert.True(AvatarSessionIdentity.TryReadBinding(principal, out var sessionId, out var authority), "The access token carries no session binding.");
        var session = await host.Manager.LoadAvatarForAccessSessionAsync(host.Signer.Id, sessionId, authority);
        Assert.False(session.IsError, session.Message);
        Assert.Equal(host.Signer.Id, session.Result.Id);
    }

    [Fact]
    public async Task The_full_access_token_from_the_refresh_grant_is_bound_to_the_rotated_session()
    {
        using var host = new OidcTestHost(AllowFullAccess, HyperDriveModes.V2);
        var first = await host.Controller().Token(CodeForm(SignIn(host, "openid oasis_api")));
        var refreshForm = new OidcTokenRequest
        {
            grant_type = "refresh_token", refresh_token = OidcTestHost.Prop(first, "refresh_token"),
            client_id = OidcTestHost.ConfidentialId, client_secret = OidcTestHost.ConfidentialSecret
        };

        var access = OidcTestHost.Prop(await host.Controller().Token(refreshForm), "access_token");

        var principal = OasisJwtValidation.Validate(access, host.Dna.OASIS.Security.SecretKey, host.Dna.OASIS.Security.Oidc.Issuer);
        Assert.True(AvatarSessionIdentity.TryReadBinding(principal, out var sessionId, out var authority));
        Assert.False((await host.Manager.LoadAvatarForAccessSessionAsync(host.Signer.Id, sessionId, authority)).IsError);
    }

    // ── authorize: errors go back to the registered redirect URI ──────────────

    [Theory]
    [InlineData(null, null)]
    [InlineData(null, "S256")]
    [InlineData(Verifier, "plain")]
    [InlineData("short", "S256")]
    public void A_public_client_without_S256_gets_the_error_at_its_registered_redirect_uri_with_the_state(string? challenge, string? method)
    {
        using var host = new OidcTestHost();

        var result = host.Controller(host.Signer).Authorize("code", OidcTestHost.PublicId, OidcTestHost.PublicRegistered, "openid", "st-9", challenge, method);

        var redirect = Assert.IsType<RedirectResult>(result);
        Assert.StartsWith(OidcTestHost.PublicRegistered + "?", redirect.Url);
        var query = QueryHelpers.ParseQuery(new Uri(redirect.Url).Query);
        Assert.Equal("invalid_request", query["error"].ToString());
        Assert.Equal("st-9", query["state"].ToString());
        Assert.False(query.ContainsKey("code"));
    }

    [Fact]
    public void An_unsupported_response_type_goes_back_to_the_registered_redirect_uri()
    {
        using var host = new OidcTestHost();

        var result = host.Controller(host.Signer).Authorize("token", OidcTestHost.ConfidentialId, OidcTestHost.Registered, "openid", "st-2");

        var query = QueryHelpers.ParseQuery(new Uri(Assert.IsType<RedirectResult>(result).Url).Query);
        Assert.Equal("unsupported_response_type", query["error"].ToString());
        Assert.Equal("st-2", query["state"].ToString());
        Assert.False(query.ContainsKey("code"));
    }

    [Fact]
    public void An_error_for_a_signed_out_caller_also_goes_back_to_the_client_and_never_to_the_sign_in_page()
    {
        using var host = new OidcTestHost();

        var result = host.Controller().Authorize("token", OidcTestHost.ConfidentialId, OidcTestHost.Registered, "openid", "st-3");

        Assert.StartsWith(OidcTestHost.Registered + "?", Assert.IsType<RedirectResult>(result).Url);
    }

    // ── authorize: what a registered redirect URI may be ──────────────────────

    [Theory]
    [InlineData("http://app.example/callback")]   // http on a public host
    [InlineData("https://app.example/callback#x")] // fragment
    [InlineData("app.example/callback")]           // not absolute
    [InlineData("/callback")]                      // a rooted path (an absolute file URI on Linux)
    [InlineData("javascript:alert(1)")]            // not a callback scheme
    [InlineData("data:text/html,x")]
    [InlineData("file:///etc/passwd")]
    [InlineData("myapp:/callback")]                // a private-use scheme must be in reverse-domain form (RFC 8252 7.1)
    public void A_registered_redirect_uri_that_breaks_the_rules_is_never_followed(string registered)
    {
        using var host = new OidcTestHost(oidc => oidc.Clients[0].RedirectUris = new() { registered });

        var result = host.Controller(host.Signer).Authorize("code", OidcTestHost.ConfidentialId, registered, "openid", "s");

        Assert.IsNotType<RedirectResult>(result);
        Assert.Equal("invalid_request", OidcTestHost.Error(result));
    }

    [Theory]
    [InlineData("http://localhost:5173/callback")]
    [InlineData("http://127.0.0.1:8080/cb")]
    [InlineData("com.example.app:/oauth/callback")] // a native app's private-use scheme (RFC 8252 7.1)
    public void A_loopback_http_or_native_app_redirect_uri_may_be_registered(string registered)
    {
        using var host = new OidcTestHost(oidc => oidc.Clients[0].RedirectUris = new() { registered });

        var result = host.Controller(host.Signer).Authorize("code", OidcTestHost.ConfidentialId, registered, "openid", "s", Challenge, "S256");

        Assert.StartsWith(registered + "?code=", Assert.IsType<RedirectResult>(result).Url);
    }

    [Fact]
    public void The_client_settings_check_names_every_redirect_uri_that_is_never_used()
    {
        var settings = new OidcSettings
        {
            Clients = new()
            {
                new() { ClientId = "a", RedirectUris = new() { "https://ok.example/cb", "javascript:alert(1)", "http://public.example/cb" } },
                new() { ClientId = "a", RedirectUris = new() { "com.example.app:/cb" } },
                new() { ClientId = "b" },
            }
        };

        var problems = OidcClientRegistry.Validate(settings);

        Assert.Equal(4, problems.Count);
        Assert.Contains(problems, p => p.Contains("'javascript:alert(1)'"));
        Assert.Contains(problems, p => p.Contains("'http://public.example/cb'"));
        Assert.Contains(problems, p => p.Contains("registered twice"));
        Assert.Contains(problems, p => p.Contains("'b' has no RedirectUris"));
    }

    [Fact]
    public void The_client_settings_check_names_allowed_scopes_that_never_work()
    {
        var settings = new OidcSettings
        {
            Clients = new()
            {
                new() { ClientId = "a", RedirectUris = new() { "https://a.example/cb" }, AllowedScopes = new() { "openid", "wallets" } },
                new() { ClientId = "b", RedirectUris = new() { "https://b.example/cb" }, AllowedScopes = new() { "profile" } },
                new() { ClientId = "c", RedirectUris = new() { "https://c.example/cb" } },   // the default scopes
            }
        };

        var problems = OidcClientRegistry.Validate(settings);

        Assert.Equal(2, problems.Count);
        Assert.Contains(problems, p => p.Contains("'wallets'"));
        Assert.Contains(problems, p => p.Contains("'b'") && p.Contains("no openid"));
    }

    // ── token: a public client always proves the code with PKCE ───────────────

    [Fact]
    public async Task A_public_clients_code_without_a_challenge_is_never_exchanged()
    {
        using var host = new OidcTestHost();
        // A code issued before the client became public (or by any path that skipped PKCE) carries no challenge.
        var code = OidcController.CodeStore.Issue(host.Signer.Id, OidcTestHost.PublicId, OidcTestHost.PublicRegistered, null, 60);

        var result = await host.Controller().Token(new OidcTokenRequest
        {
            grant_type = "authorization_code", code = code, client_id = OidcTestHost.PublicId, redirect_uri = OidcTestHost.PublicRegistered
        });

        Assert.Equal("invalid_grant", OidcTestHost.Error(result));
    }
}
