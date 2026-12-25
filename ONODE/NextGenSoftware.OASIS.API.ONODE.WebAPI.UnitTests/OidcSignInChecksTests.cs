using System.Linq;
using System.Text;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.WebUtilities;
using NextGenSoftware.OASIS.API.Core.Helpers;
using NextGenSoftware.OASIS.API.ONODE.WebAPI.Models;
using NextGenSoftware.OASIS.API.ONODE.WebAPI.Services.Oidc;

namespace NextGenSoftware.OASIS.API.ONODE.WebAPI.UnitTests;

/// <summary>
/// The OAuth authorize and token endpoints, run as shipped over a real AvatarManager: only registered clients are served,
/// the redirect URI must equal a registered one exactly (and is never followed otherwise), a code works once for the client
/// and redirect URI it was issued to, a confidential client proves its secret, and a code never yields the stored token.
/// </summary>
[Collection("COSMIC hosted global state")]
public sealed class OidcSignInChecksTests
{
    private static IActionResult Authorize(OidcTestHost host, string client, string redirect, string? state = "s-1", bool signedIn = true)
        => host.Controller(signedIn ? host.Signer : null).Authorize("code", client, redirect, "openid", state, OidcTestHost.Challenge, "S256");

    // ── authorize: clients and redirect URIs ──────────────────────────────────

    [Fact]
    public void An_unregistered_client_is_refused_and_never_redirected()
    {
        using var host = new OidcTestHost();

        var result = Authorize(host, "not-a-client", "https://evil.example/steal");

        Assert.IsNotType<RedirectResult>(result);
        Assert.Equal(400, Assert.IsAssignableFrom<ObjectResult>(result).StatusCode);
        Assert.Equal("unauthorized_client", OidcTestHost.Error(result));
    }

    [Fact]
    public void With_no_clients_registered_nothing_can_sign_in_through_authorize()
    {
        using var host = new OidcTestHost(oidc => oidc.Clients = new());

        var result = Authorize(host, OidcTestHost.ConfidentialId, OidcTestHost.Registered);

        Assert.IsNotType<RedirectResult>(result);
    }

    [Theory]
    [InlineData("https://app.example/callback/extra")]                 // path prefix
    [InlineData("https://app.example/callbackx")]                      // path prefix, longer
    [InlineData("https://app.example/callback/")]                      // trailing slash
    [InlineData("https://app.example/Callback")]                       // path case
    [InlineData("https://APP.example/callback")]                       // host case: not the registered string
    [InlineData("https://app.example.evil.example/callback")]          // host prefix
    [InlineData("https://evil.example/?u=https://app.example/callback")] // substring
    [InlineData("https://app.example@evil.example/callback")]          // user info
    [InlineData("https://app.example:8443/callback")]                  // port
    [InlineData("http://app.example/callback")]                        // scheme
    [InlineData("https://app.example/callback#frag")]                  // fragment
    [InlineData("https://app.example/callback?x=1")]                   // query the client did not register
    [InlineData("https://app.example/callback/../callback")]           // dot segments
    [InlineData("//app.example/callback")]                             // scheme-relative
    [InlineData("/callback")]                                          // relative
    [InlineData("")]
    [InlineData(null)]
    public void A_redirect_uri_that_is_not_registered_exactly_is_never_followed(string? redirect)
    {
        using var host = new OidcTestHost();

        var signedIn = Authorize(host, OidcTestHost.ConfidentialId, redirect!);
        var signedOut = Authorize(host, OidcTestHost.ConfidentialId, redirect!, signedIn: false);

        Assert.IsNotType<RedirectResult>(signedIn);
        Assert.IsNotType<RedirectResult>(signedOut);   // not even to the login page: a bad request is not worth a sign-in
        Assert.Equal(400, Assert.IsAssignableFrom<ObjectResult>(signedIn).StatusCode);
        Assert.Equal("invalid_request", OidcTestHost.Error(signedIn));
    }

    [Fact]
    public void A_redirect_uri_registered_for_another_client_is_refused()
    {
        using var host = new OidcTestHost();

        var result = Authorize(host, OidcTestHost.ConfidentialId, OidcTestHost.OtherRegistered);

        Assert.IsNotType<RedirectResult>(result);
    }

    [Fact]
    public void An_exact_match_redirects_with_the_code_and_the_state_and_keeps_the_registered_query()
    {
        using var host = new OidcTestHost();

        var plain = Assert.IsType<RedirectResult>(Authorize(host, OidcTestHost.ConfidentialId, OidcTestHost.Registered, state: "a b&c=d"));
        var withQuery = Assert.IsType<RedirectResult>(Authorize(host, OidcTestHost.ConfidentialId, OidcTestHost.RegisteredWithQuery));

        var plainQuery = QueryHelpers.ParseQuery(new Uri(plain.Url).Query);
        Assert.StartsWith(OidcTestHost.Registered + "?", plain.Url);
        Assert.False(string.IsNullOrEmpty(plainQuery["code"]));
        Assert.Equal("a b&c=d", plainQuery["state"].ToString());
        var queryOfRegistered = QueryHelpers.ParseQuery(new Uri(withQuery.Url).Query);
        Assert.Equal("1", queryOfRegistered["tenant"].ToString());
        Assert.False(string.IsNullOrEmpty(queryOfRegistered["code"]));
        Assert.StartsWith("https://app.example/cb?", withQuery.Url);
    }

    [Fact]
    public void No_state_is_sent_back_when_none_was_given()
    {
        using var host = new OidcTestHost();

        var redirect = Assert.IsType<RedirectResult>(Authorize(host, OidcTestHost.ConfidentialId, OidcTestHost.Registered, state: null));

        Assert.DoesNotContain("state=", redirect.Url);
    }

    [Fact]
    public void A_signed_out_caller_with_a_valid_request_goes_back_to_the_client_with_login_required()
    {
        // WEB4 has no sign-in page: the client signs the avatar in first and calls authorize with its bearer token.
        using var host = new OidcTestHost();

        var redirect = Assert.IsType<RedirectResult>(Authorize(host, OidcTestHost.ConfidentialId, OidcTestHost.Registered, state: "st-4", signedIn: false));

        Assert.StartsWith(OidcTestHost.Registered + "?", redirect.Url);
        var query = QueryHelpers.ParseQuery(new Uri(redirect.Url).Query);
        Assert.Equal("login_required", query["error"].ToString());
        Assert.Equal("st-4", query["state"].ToString());
        Assert.False(query.ContainsKey("code"));
    }

    // ── token: the code grant ─────────────────────────────────────────────────

    private static OidcTokenRequest Form(string code, string client = OidcTestHost.ConfidentialId, string redirect = OidcTestHost.Registered, string? secret = OidcTestHost.ConfidentialSecret)
        => new() { grant_type = "authorization_code", code = code, client_id = client, redirect_uri = redirect, client_secret = secret, code_verifier = OidcTestHost.Verifier };

    private static async Task<IActionResult> Exchange(OidcTestHost host, OidcTokenRequest form, string? authorization = null)
        => await host.Controller(authorization: authorization).Token(form);

    [Fact]
    public async Task Exchanging_a_code_issues_a_new_hashed_refresh_token_and_never_the_stored_one()
    {
        using var host = new OidcTestHost();
        var stored = host.Signer.RefreshToken;
        var code = OidcTestHost.CodeOf(Authorize(host, OidcTestHost.ConfidentialId, OidcTestHost.Registered));

        var result = await Exchange(host, Form(code));

        var refresh = OidcTestHost.Prop(result, "refresh_token");
        Assert.False(string.IsNullOrEmpty(refresh));
        Assert.NotEqual(stored, refresh);
        Assert.False(refresh!.StartsWith(RefreshCredentialStorage.StoredPrefix, System.StringComparison.Ordinal));
        Assert.False(string.IsNullOrEmpty(OidcTestHost.Prop(result, "access_token")));
        // The client's refresh token seals the new session's credential; the avatar holds only its hash, next to the earlier
        // credential, which stays as it was. Loaded with its auth details (the default load hides the refresh credentials).
        var session = OidcRefreshTokens.Unprotect(refresh!, host.Dna.OASIS.Security.SecretKey)!.SessionRefreshToken;
        var reloaded = (await host.Manager.LoadAvatarAsync(host.Signer.Id, loadPrivateKeys: false, hideAuthDetails: false)).Result;
        Assert.Contains(reloaded.RefreshTokens, t => t.Token == RefreshCredentialStorage.StoredForm(session));
        Assert.DoesNotContain(reloaded.RefreshTokens, t => t.Token == session || t.Token == refresh);
        Assert.Contains(reloaded.RefreshTokens, t => t.Token == stored && t.IsActive);
    }

    [Fact]
    public async Task The_token_response_never_carries_a_stored_credential()
    {
        using var host = new OidcTestHost();
        var code = OidcTestHost.CodeOf(Authorize(host, OidcTestHost.ConfidentialId, OidcTestHost.Registered));

        var text = OidcTestHost.Json(await Exchange(host, Form(code))).GetRawText();

        Assert.DoesNotContain(host.Signer.RefreshToken, text);
        // A stored credential is a value that STARTS with the prefix; random tokens can contain those characters.
        using var response = System.Text.Json.JsonDocument.Parse(text);
        foreach (var value in response.RootElement.EnumerateObject().Where(p => p.Value.ValueKind == System.Text.Json.JsonValueKind.String))
            Assert.False(value.Value.GetString()!.StartsWith(RefreshCredentialStorage.StoredPrefix, System.StringComparison.Ordinal), value.Name);
    }

    [Fact]
    public async Task A_code_works_once()
    {
        using var host = new OidcTestHost();
        var code = OidcTestHost.CodeOf(Authorize(host, OidcTestHost.ConfidentialId, OidcTestHost.Registered));

        var first = await Exchange(host, Form(code));
        var second = await Exchange(host, Form(code));

        Assert.False(string.IsNullOrEmpty(OidcTestHost.Prop(first, "access_token")));
        Assert.Equal("invalid_grant", OidcTestHost.Error(second));
    }

    [Fact]
    public async Task Two_exchanges_of_one_code_at_once_succeed_only_once()
    {
        using var host = new OidcTestHost();
        var code = OidcTestHost.CodeOf(Authorize(host, OidcTestHost.ConfidentialId, OidcTestHost.Registered));

        var results = await Task.WhenAll(Enumerable.Range(0, 8).Select(_ => Exchange(host, Form(code))));

        Assert.Equal(1, results.Count(r => r is OkObjectResult));
    }

    [Fact]
    public async Task A_code_is_bound_to_its_client()
    {
        using var host = new OidcTestHost();
        var code = OidcTestHost.CodeOf(Authorize(host, OidcTestHost.ConfidentialId, OidcTestHost.Registered));

        var result = await Exchange(host, Form(code, OidcTestHost.OtherId, OidcTestHost.OtherRegistered, "other-secret"));

        Assert.Equal("invalid_grant", OidcTestHost.Error(result));
    }

    [Fact]
    public async Task A_code_is_bound_to_its_redirect_uri()
    {
        using var host = new OidcTestHost();
        var code = OidcTestHost.CodeOf(Authorize(host, OidcTestHost.ConfidentialId, OidcTestHost.Registered));

        var wrong = await Exchange(host, Form(code, redirect: OidcTestHost.RegisteredWithQuery));   // registered, but not the one used
        var missing = await Exchange(host, Form(code, redirect: ""));

        Assert.Equal("invalid_grant", OidcTestHost.Error(wrong));
        Assert.Equal("invalid_grant", OidcTestHost.Error(missing));
    }

    [Fact]
    public async Task A_code_that_was_not_issued_by_this_server_is_refused()
    {
        using var host = new OidcTestHost();

        foreach (var forged in new[] { "", "not-a-code", "eyJhbGciOiJIUzI1NiJ9.e30.x", new string('A', 43) })
            Assert.Equal("invalid_grant", OidcTestHost.Error(await Exchange(host, Form(forged))));
    }

    // ── token: client authentication ──────────────────────────────────────────

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("wrong-secret")]
    public async Task A_confidential_client_must_present_its_secret(string? secret)
    {
        using var host = new OidcTestHost();
        var code = OidcTestHost.CodeOf(Authorize(host, OidcTestHost.ConfidentialId, OidcTestHost.Registered));

        var result = await Exchange(host, Form(code, secret: secret));

        Assert.Equal(401, Assert.IsAssignableFrom<ObjectResult>(result).StatusCode);
        Assert.Equal("invalid_client", OidcTestHost.Error(result));
    }

    [Fact]
    public async Task A_refused_client_does_not_spend_the_code()
    {
        using var host = new OidcTestHost();
        var code = OidcTestHost.CodeOf(Authorize(host, OidcTestHost.ConfidentialId, OidcTestHost.Registered));

        await Exchange(host, Form(code, secret: "wrong-secret"));
        var result = await Exchange(host, Form(code));

        Assert.False(string.IsNullOrEmpty(OidcTestHost.Prop(result, "access_token")));
    }

    [Fact]
    public async Task A_confidential_client_can_authenticate_with_basic_authorization()
    {
        using var host = new OidcTestHost();
        var code = OidcTestHost.CodeOf(Authorize(host, OidcTestHost.ConfidentialId, OidcTestHost.Registered));
        var basic = "Basic " + Convert.ToBase64String(Encoding.UTF8.GetBytes($"{OidcTestHost.ConfidentialId}:{OidcTestHost.ConfidentialSecret}"));

        var result = await Exchange(host, Form(code, client: "", secret: null), basic);

        Assert.False(string.IsNullOrEmpty(OidcTestHost.Prop(result, "access_token")));
    }

    [Fact]
    public async Task An_unregistered_client_gets_no_token()
    {
        using var host = new OidcTestHost();

        var result = await Exchange(host, Form("anything", "not-a-client", secret: "x"));

        Assert.Equal("invalid_client", OidcTestHost.Error(result));
    }

    [Fact]
    public async Task Another_clients_secret_does_not_open_this_clients_code()
    {
        using var host = new OidcTestHost();
        var code = OidcTestHost.CodeOf(Authorize(host, OidcTestHost.ConfidentialId, OidcTestHost.Registered));

        var result = await Exchange(host, Form(code, secret: "other-secret"));

        Assert.Equal("invalid_client", OidcTestHost.Error(result));
    }

    // ── token: the refresh grant ──────────────────────────────────────────────

    [Fact]
    public async Task The_refresh_grant_also_needs_the_client_to_authenticate()
    {
        using var host = new OidcTestHost();
        var code = OidcTestHost.CodeOf(Authorize(host, OidcTestHost.ConfidentialId, OidcTestHost.Registered));
        var refresh = OidcTestHost.Prop(await Exchange(host, Form(code)), "refresh_token");

        var refused = await Exchange(host, new OidcTokenRequest { grant_type = "refresh_token", refresh_token = refresh, client_id = OidcTestHost.ConfidentialId, client_secret = "wrong" });
        var unknown = await Exchange(host, new OidcTokenRequest { grant_type = "refresh_token", refresh_token = refresh, client_id = "not-a-client" });
        var accepted = await Exchange(host, new OidcTokenRequest { grant_type = "refresh_token", refresh_token = refresh, client_id = OidcTestHost.ConfidentialId, client_secret = OidcTestHost.ConfidentialSecret });

        Assert.Equal("invalid_client", OidcTestHost.Error(refused));
        Assert.Equal("invalid_client", OidcTestHost.Error(unknown));
        var rotated = OidcTestHost.Prop(accepted, "refresh_token");
        Assert.False(string.IsNullOrEmpty(rotated));
        Assert.NotEqual(refresh, rotated);
    }
}
