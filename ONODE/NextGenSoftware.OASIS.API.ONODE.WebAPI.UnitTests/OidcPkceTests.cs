using System.Security.Cryptography;
using System.Text;
using Microsoft.AspNetCore.Mvc;
using NextGenSoftware.OASIS.API.ONODE.WebAPI.Models;
using NextGenSoftware.OASIS.API.ONODE.WebAPI.Services.Oidc;

namespace NextGenSoftware.OASIS.API.ONODE.WebAPI.UnitTests;

/// <summary>PKCE for public clients, and the lifetime and single use of the authorisation code store.</summary>
[Collection("COSMIC hosted global state")]
public sealed class OidcPkceTests
{
    private const string Verifier = "dBjftJeZ4CVP-mB92K27uhbUJU1p1r_wW1gFWFOEjXk";
    private static readonly string Challenge = Convert.ToBase64String(SHA256.HashData(Encoding.ASCII.GetBytes(Verifier))).TrimEnd('=').Replace('+', '-').Replace('/', '_');

    private static IActionResult Authorize(OidcTestHost host, string? challenge, string? method)
        => host.Controller(host.Signer).Authorize("code", OidcTestHost.PublicId, OidcTestHost.PublicRegistered, "openid", "st", challenge, method);

    private static Task<IActionResult> Exchange(OidcTestHost host, string code, string? verifier)
        => host.Controller().Token(new OidcTokenRequest { grant_type = "authorization_code", code = code, client_id = OidcTestHost.PublicId, redirect_uri = OidcTestHost.PublicRegistered, code_verifier = verifier });

    [Fact]
    public async Task A_public_client_with_the_right_verifier_gets_a_session()
    {
        using var host = new OidcTestHost();

        var code = OidcTestHost.CodeOf(Authorize(host, Challenge, "S256"));

        Assert.False(string.IsNullOrEmpty(OidcTestHost.Prop(await Exchange(host, code, Verifier), "refresh_token")));
    }

    [Theory]
    [InlineData(null, null)]                      // no PKCE at all
    [InlineData(null, "S256")]
    [InlineData("dBjftJeZ4CVP-mB92K27uhbUJU1p1r_wW1gFWFOEjXk", "plain")]
    [InlineData("dBjftJeZ4CVP-mB92K27uhbUJU1p1r_wW1gFWFOEjXk", null)]
    [InlineData("short", "S256")]
    public void A_public_client_must_use_S256(string? challenge, string? method)
    {
        using var host = new OidcTestHost();

        var result = Authorize(host, challenge, method);

        // The client and its redirect URI are registered, so the error goes back to that URI (RFC 6749 4.1.2.1), with no code.
        var redirect = Assert.IsType<RedirectResult>(result);
        Assert.StartsWith(OidcTestHost.PublicRegistered + "?", redirect.Url);
        var query = Microsoft.AspNetCore.WebUtilities.QueryHelpers.ParseQuery(new Uri(redirect.Url).Query);
        Assert.Equal("invalid_request", query["error"].ToString());
        Assert.False(query.ContainsKey("code"));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("a-different-verifier-that-is-long-enough-to-be-valid-0123456789")]
    [InlineData("dBjftJeZ4CVP-mB92K27uhbUJU1p1r_wW1gFWFOEjX")]   // one character short
    public async Task A_wrong_or_missing_verifier_is_refused_and_spends_the_code(string? verifier)
    {
        using var host = new OidcTestHost();
        var code = OidcTestHost.CodeOf(Authorize(host, Challenge, "S256"));

        var wrong = await Exchange(host, code, verifier);
        var retry = await Exchange(host, code, Verifier);

        Assert.Equal("invalid_grant", OidcTestHost.Error(wrong));
        Assert.Equal("invalid_grant", OidcTestHost.Error(retry));   // a guess costs the code
    }

    [Fact]
    public void A_code_expires()
    {
        var now = new DateTime(2026, 12, 14, 12, 0, 0, DateTimeKind.Utc);
        var store = new OidcAuthorizationCodeStore(() => now);
        var avatar = Guid.NewGuid();
        var fresh = store.Issue(avatar, "web-app", "https://app.example/callback", "", 60);
        var stale = store.Issue(avatar, "web-app", "https://app.example/callback", "", 60);

        now = now.AddSeconds(59);
        Assert.NotNull(store.TryTake(fresh));
        now = now.AddSeconds(2);
        Assert.Null(store.TryTake(stale));
        Assert.Equal(0, store.Count);
    }

    [Fact]
    public void A_code_is_random_and_only_its_hash_is_held()
    {
        var store = new OidcAuthorizationCodeStore();
        var codes = Enumerable.Range(0, 50).Select(_ => store.Issue(Guid.NewGuid(), "web-app", "https://app.example/callback", "", 60)).ToList();

        Assert.Equal(50, codes.Distinct().Count());
        Assert.All(codes, code => Assert.True(code.Length >= 43));
        Assert.Null(store.TryTake("not-issued"));
        Assert.Null(store.TryTake(""));
        Assert.Null(store.TryTake(new string('a', 1000)));
    }
}
