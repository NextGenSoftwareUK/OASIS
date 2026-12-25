using System.IdentityModel.Tokens.Jwt;
using System.Net;
using System.Text.Json;
using Microsoft.AspNetCore.WebUtilities;
using Newtonsoft.Json;
using NextGenSoftware.OASIS.API.Core.Helpers;
using NextGenSoftware.OASIS.API.DNA;
using NextGenSoftware.OASIS.API.ONODE.WebAPI.Controllers;
using NextGenSoftware.OASIS.API.ONODE.WebAPI.Middleware;

namespace NextGenSoftware.OASIS.API.ONODE.WebAPI.UnitTests;

/// <summary>
/// What a client gets from the OAuth endpoints, over HTTP through the WEB4 pipeline (routing, bearer middleware, controller) on a
/// HyperDrive V2 instance: only the requested scopes its registration allows (an unknown scope is refused); a full WEB4 session
/// token only with the full-access scope, otherwise an access token that only /oauth/userinfo accepts; every token names its
/// client, and /oauth/authorize accepts only first-party session tokens; a refresh token works only for its client and scope;
/// and every client uses S256 PKCE.
/// </summary>
[Collection("COSMIC hosted global state")]
public sealed class OidcScopeAndClientTests
{
    private const string Verifier = "dBjftJeZ4CVP-mB92K27uhbUJU1p1r_wW1gFWFOEjXk";
    private const string Challenge = "E9Melhoa2OwvFrEMTJguCHaoeK1t8URWbuGJSstw-cM";   // RFC 7636 appendix B
    private const string FullId = "full-app";
    private const string FullSecret = "full-access-client-secret-for-tests";
    private const string FullRedirect = "https://full.example/cb";

    /// <summary>A V2 instance with the usual clients plus one allowed every scope, the full-access scope included. The client is
    /// read from JSON as the DNA is.</summary>
    private static OidcTestHost Host() => new(oidc => oidc.Clients.Add(JsonConvert.DeserializeObject<OidcClientSettings>(
        "{\"ClientId\":\"" + FullId + "\",\"Name\":\"Full access\",\"ClientSecretSha256\":\"" + OidcTestHost.Sha256(FullSecret) + "\"," +
        "\"RedirectUris\":[\"" + FullRedirect + "\"],\"AllowedScopes\":[\"openid\",\"profile\",\"email\",\"herzid\",\"oasis_api\"]}")!),
        HyperDriveModes.V2);

    private static async Task<string> FirstPartyToken(OidcTestHost host)
    {
        var session = await host.Manager.IssueSessionAsync(host.Signer.Id, "203.0.113.9");
        Assert.False(session.IsError, session.Message);
        return session.Result.JwtToken;
    }

    private static string AuthorizePath(string client, string redirect, string? scope, string? challenge = Challenge, string? method = "S256")
    {
        var query = new Dictionary<string, string?> { ["response_type"] = "code", ["client_id"] = client, ["redirect_uri"] = redirect, ["state"] = "st-1" };
        if (scope != null) query["scope"] = scope;
        if (challenge != null) query["code_challenge"] = challenge;
        if (method != null) query["code_challenge_method"] = method;
        return QueryHelpers.AddQueryString("/oauth/authorize", query);
    }

    /// <summary>The query of the redirect /oauth/authorize answered with.</summary>
    private static async Task<Dictionary<string, string>> Authorize(OidcPipelineHost web, string bearer, string client, string redirect,
        string? scope, string? challenge = Challenge, string? method = "S256")
    {
        var response = await web.SendAsync(HttpMethod.Get, AuthorizePath(client, redirect, scope, challenge, method), ("Authorization", "Bearer " + bearer));
        Assert.True(response.StatusCode == HttpStatusCode.Redirect, $"Expected a redirect, got {(int)response.StatusCode}: {await response.Content.ReadAsStringAsync()}");
        Assert.StartsWith(redirect, response.Headers.Location!.ToString());
        return QueryHelpers.ParseQuery(response.Headers.Location!.Query).ToDictionary(p => p.Key, p => p.Value.ToString());
    }

    private static (string Id, string? Secret, string Redirect) Client(string id) => id switch
    {
        OidcTestHost.ConfidentialId => (id, OidcTestHost.ConfidentialSecret, OidcTestHost.Registered),
        OidcTestHost.OtherId => (id, "other-secret", OidcTestHost.OtherRegistered),
        FullId => (id, FullSecret, FullRedirect),
        _ => (id, null, OidcTestHost.PublicRegistered),
    };

    private static async Task<(HttpStatusCode Status, JsonElement Body)> PostToken(OidcPipelineHost web, string clientId, params (string, string?)[] fields)
    {
        var (id, secret, _) = Client(clientId);
        var form = fields.Where(f => f.Item2 != null).ToDictionary(f => f.Item1, f => f.Item2!);
        form["client_id"] = id;
        if (secret != null) form["client_secret"] = secret;
        var response = await web.Client.PostAsync("/oauth/token", new FormUrlEncodedContent(form));
        var text = await response.Content.ReadAsStringAsync();
        return (response.StatusCode, JsonDocument.Parse(text).RootElement.Clone());
    }

    /// <summary>Signs the avatar in through a client: authorize with a first-party token, then exchange the code.</summary>
    private static async Task<JsonElement> SignIn(OidcTestHost host, OidcPipelineHost web, string clientId, string scope)
    {
        var (id, _, redirect) = Client(clientId);
        var code = (await Authorize(web, await FirstPartyToken(host), id, redirect, scope))["code"];
        var (status, body) = await PostToken(web, clientId, ("grant_type", "authorization_code"), ("code", code), ("redirect_uri", redirect), ("code_verifier", Verifier));
        Assert.True(status == HttpStatusCode.OK, "Token exchange failed: " + body.GetRawText());
        return body;
    }

    private static Task<(HttpStatusCode Status, JsonElement Body)> Refresh(OidcPipelineHost web, string clientId, string refreshToken, string? scope = null)
        => PostToken(web, clientId, ("grant_type", "refresh_token"), ("refresh_token", refreshToken), ("scope", scope));

    private static string Str(JsonElement body, string name)
    {
        Assert.True(body.TryGetProperty(name, out var value), $"No {name} in " + body.GetRawText());
        return value.GetString()!;
    }

    private static bool IsWeb4SessionToken(OidcTestHost host, string token)
    {
        try
        {
            var principal = OasisJwtValidation.Validate(token, host.Dna.OASIS.Security.SecretKey, host.Dna.OASIS.Security.Oidc.Issuer);
            return AvatarSessionIdentity.TryReadBinding(principal, out var sessionId, out var authority) &&
                   !host.Manager.LoadAvatarForAccessSessionAsync(host.Signer.Id, sessionId, authority).Result.IsError;
        }
        catch (Exception ex) when (ex is Microsoft.IdentityModel.Tokens.SecurityTokenException or ArgumentException) { return false; }
    }

    private static async Task<(HttpStatusCode Status, JsonElement Body)> UserInfo(OidcPipelineHost web, string token)
    {
        var response = await web.SendAsync(HttpMethod.Get, "/oauth/userinfo", ("Authorization", "Bearer " + token));
        var text = await response.Content.ReadAsStringAsync();
        return (response.StatusCode, string.IsNullOrEmpty(text) ? default : JsonDocument.Parse(text).RootElement.Clone());
    }

    private static string? Claim(string jwt, string type) => new JwtSecurityTokenHandler().ReadJwtToken(jwt).Claims.FirstOrDefault(c => c.Type == type)?.Value;

    // ── scope ─────────────────────────────────────────────────────────────────

    [Fact]
    public async Task A_grant_holds_only_the_requested_scopes_the_client_is_allowed()
    {
        using var host = Host();
        await using var web = await OidcPipelineHost.StartAsync(host);

        var tokens = await SignIn(host, web, OidcTestHost.ConfidentialId, "openid email herzid");

        Assert.Equal("openid email", Str(tokens, "scope"));
    }

    [Theory]
    [InlineData("openid admin")]
    [InlineData("")]
    [InlineData(null)]
    [InlineData("herzid oasis_api")]   // known scopes, none of them allowed for this client
    public async Task A_scope_that_is_unknown_missing_or_not_allowed_at_all_is_refused_with_invalid_scope(string? scope)
    {
        using var host = Host();
        await using var web = await OidcPipelineHost.StartAsync(host);

        var query = await Authorize(web, await FirstPartyToken(host), OidcTestHost.ConfidentialId, OidcTestHost.Registered, scope);

        Assert.Equal("invalid_scope", query.GetValueOrDefault("error"));
        Assert.Equal("st-1", query.GetValueOrDefault("state"));
        Assert.False(query.ContainsKey("code"));
    }

    [Fact]
    public async Task Without_the_full_access_scope_the_access_token_works_only_at_userinfo()
    {
        using var host = Host();
        await using var web = await OidcPipelineHost.StartAsync(host);

        var access = Str(await SignIn(host, web, OidcTestHost.ConfidentialId, "openid email"), "access_token");

        Assert.False(IsWeb4SessionToken(host, access), "A token without the full-access scope must not be a WEB4 session token.");
        var (status, claims) = await UserInfo(web, access);
        Assert.Equal(HttpStatusCode.OK, status);
        Assert.Equal(host.Signer.Id.ToString(), Str(claims, "sub"));
        Assert.Equal(host.Signer.Email, Str(claims, "email"));
        // WEB4 itself does not take it: /oauth/authorize sees no signed-in avatar.
        var asBearer = await Authorize(web, access, OidcTestHost.ConfidentialId, OidcTestHost.Registered, "openid");
        Assert.Equal("login_required", asBearer.GetValueOrDefault("error"));
    }

    [Fact]
    public async Task A_full_access_scope_the_client_is_not_allowed_is_left_out()
    {
        using var host = Host();
        await using var web = await OidcPipelineHost.StartAsync(host);

        var tokens = await SignIn(host, web, OidcTestHost.ConfidentialId, "openid oasis_api");

        Assert.Equal("openid", Str(tokens, "scope"));
        Assert.False(IsWeb4SessionToken(host, Str(tokens, "access_token")));
    }

    [Fact]
    public async Task The_full_access_scope_gives_a_WEB4_session_token_marked_with_its_client_and_scope()
    {
        using var host = Host();
        await using var web = await OidcPipelineHost.StartAsync(host);

        var tokens = await SignIn(host, web, FullId, "openid oasis_api");
        var access = Str(tokens, "access_token");

        Assert.Equal("openid oasis_api", Str(tokens, "scope"));
        Assert.True(IsWeb4SessionToken(host, access));
        Assert.Equal(FullId, Claim(access, "azp"));
        Assert.Equal("openid oasis_api", Claim(access, "scope"));
    }

    [Theory]
    [InlineData(OidcTestHost.ConfidentialId, "openid")]
    [InlineData(FullId, "openid oasis_api")]
    public async Task Every_access_token_from_the_token_endpoint_names_its_client(string client, string scope)
    {
        using var host = Host();
        await using var web = await OidcPipelineHost.StartAsync(host);

        var tokens = await SignIn(host, web, client, scope);
        var refreshed = await Refresh(web, client, Str(tokens, "refresh_token"));

        Assert.Equal(client, Claim(Str(tokens, "access_token"), "azp"));
        Assert.Equal(HttpStatusCode.OK, refreshed.Status);
        Assert.Equal(client, Claim(Str(refreshed.Body, "access_token"), "azp"));
    }

    [Fact]
    public async Task The_discovery_document_lists_the_full_access_scope_and_only_S256()
    {
        using var host = Host();
        await using var web = await OidcPipelineHost.StartAsync(host);

        var doc = JsonDocument.Parse(await web.Client.GetStringAsync("/.well-known/openid-configuration")).RootElement;

        Assert.Contains("oasis_api", doc.GetProperty("scopes_supported").EnumerateArray().Select(s => s.GetString()));
        Assert.Equal(new[] { "S256" }, doc.GetProperty("code_challenge_methods_supported").EnumerateArray().Select(s => s.GetString()));
    }

    // ── first-party tokens only at /oauth/authorize ───────────────────────────

    [Fact]
    public async Task The_authorize_endpoint_accepts_only_first_party_session_tokens()
    {
        using var host = Host();
        await using var web = await OidcPipelineHost.StartAsync(host);
        var clientToken = Str(await SignIn(host, web, FullId, "openid oasis_api"), "access_token");
        Assert.True(IsWeb4SessionToken(host, clientToken));

        var withClientToken = await Authorize(web, clientToken, OidcTestHost.ConfidentialId, OidcTestHost.Registered, "openid");
        var withFirstParty = await Authorize(web, await FirstPartyToken(host), OidcTestHost.ConfidentialId, OidcTestHost.Registered, "openid");

        Assert.Equal("login_required", withClientToken.GetValueOrDefault("error"));
        Assert.False(withClientToken.ContainsKey("code"));
        Assert.False(string.IsNullOrEmpty(withFirstParty.GetValueOrDefault("code")));
    }

    // ── refresh ───────────────────────────────────────────────────────────────

    [Fact]
    public async Task A_refresh_token_works_only_for_the_client_it_was_issued_to()
    {
        using var host = Host();
        await using var web = await OidcPipelineHost.StartAsync(host);
        var refresh = Str(await SignIn(host, web, OidcTestHost.ConfidentialId, "openid"), "refresh_token");

        var other = await Refresh(web, OidcTestHost.OtherId, refresh);
        var own = await Refresh(web, OidcTestHost.ConfidentialId, refresh);

        Assert.Equal(HttpStatusCode.BadRequest, other.Status);
        Assert.Equal("invalid_grant", Str(other.Body, "error"));
        Assert.Equal(HttpStatusCode.OK, own.Status);
    }

    [Fact]
    public async Task A_refresh_keeps_the_granted_scope_may_narrow_it_and_never_widens_it()
    {
        using var host = Host();
        await using var web = await OidcPipelineHost.StartAsync(host);
        var first = await SignIn(host, web, FullId, "openid email");

        var same = await Refresh(web, FullId, Str(first, "refresh_token"));
        var wider = await Refresh(web, FullId, Str(same.Body, "refresh_token"), "openid email oasis_api");
        var narrower = await Refresh(web, FullId, Str(same.Body, "refresh_token"), "openid");
        var afterNarrowing = await Refresh(web, FullId, Str(narrower.Body, "refresh_token"));

        Assert.Equal("openid email", Str(same.Body, "scope"));
        Assert.False(IsWeb4SessionToken(host, Str(same.Body, "access_token")));
        Assert.Equal(HttpStatusCode.BadRequest, wider.Status);
        Assert.Equal("invalid_scope", Str(wider.Body, "error"));
        Assert.Equal("openid", Str(narrower.Body, "scope"));
        Assert.Equal("openid email", Str(afterNarrowing.Body, "scope"));
    }

    [Fact]
    public async Task A_WEB4_refresh_token_is_not_accepted_at_the_token_endpoint()
    {
        using var host = Host();
        await using var web = await OidcPipelineHost.StartAsync(host);
        var web4 = await host.Manager.IssueSessionAsync(host.Signer.Id, "203.0.113.9");

        var result = await Refresh(web, OidcTestHost.ConfidentialId, web4.Result.RefreshToken);

        Assert.Equal(HttpStatusCode.BadRequest, result.Status);
        Assert.Equal("invalid_grant", Str(result.Body, "error"));
    }

    [Fact]
    public async Task The_refresh_token_a_client_holds_is_not_a_WEB4_refresh_token()
    {
        using var host = Host();
        await using var web = await OidcPipelineHost.StartAsync(host);
        var refresh = Str(await SignIn(host, web, OidcTestHost.ConfidentialId, "openid"), "refresh_token");

        var asWeb4 = host.Manager.RefreshToken(refresh, "203.0.113.9");

        Assert.True(asWeb4.IsError, "The WEB4 refresh route must not take a client's refresh token.");
    }

    // ── PKCE ──────────────────────────────────────────────────────────────────

    [Theory]
    [InlineData(null, null)]
    [InlineData(Challenge, "plain")]
    [InlineData(Challenge, null)]
    public async Task Every_client_must_use_S256_PKCE(string? challenge, string? method)
    {
        using var host = Host();
        await using var web = await OidcPipelineHost.StartAsync(host);

        var query = await Authorize(web, await FirstPartyToken(host), OidcTestHost.ConfidentialId, OidcTestHost.Registered, "openid", challenge, method);

        Assert.Equal("invalid_request", query.GetValueOrDefault("error"));
        Assert.False(query.ContainsKey("code"));
    }

    [Fact]
    public async Task A_code_without_a_challenge_is_never_exchanged_even_for_a_confidential_client()
    {
        using var host = Host();
        await using var web = await OidcPipelineHost.StartAsync(host);
        var code = OidcController.CodeStore.Issue(host.Signer.Id, OidcTestHost.ConfidentialId, OidcTestHost.Registered, null, 60);

        var result = await PostToken(web, OidcTestHost.ConfidentialId, ("grant_type", "authorization_code"), ("code", code), ("redirect_uri", OidcTestHost.Registered));

        Assert.Equal("invalid_grant", Str(result.Body, "error"));
    }

    // ── userinfo ──────────────────────────────────────────────────────────────

    [Theory]
    [InlineData("openid", new[] { "sub", "id" }, new[] { "name", "email", "did", "herzid" })]
    [InlineData("openid profile", new[] { "sub", "id", "name" }, new[] { "email", "herzid" })]
    [InlineData("openid email", new[] { "sub", "id", "email" }, new[] { "name", "herzid" })]
    public async Task Userinfo_returns_only_the_claims_of_the_granted_scopes(string scope, string[] present, string[] absent)
    {
        using var host = Host();
        await using var web = await OidcPipelineHost.StartAsync(host);
        var access = Str(await SignIn(host, web, FullId, scope), "access_token");

        var (status, claims) = await UserInfo(web, access);

        Assert.Equal(HttpStatusCode.OK, status);
        Assert.All(present, name => Assert.True(claims.TryGetProperty(name, out _), $"{name} missing from {claims.GetRawText()}"));
        Assert.All(absent, name => Assert.False(claims.TryGetProperty(name, out _), $"{name} returned for scope '{scope}': {claims.GetRawText()}"));
    }

    [Fact]
    public async Task Userinfo_needs_the_openid_scope()
    {
        using var host = Host();
        await using var web = await OidcPipelineHost.StartAsync(host);
        var access = Str(await SignIn(host, web, FullId, "profile email"), "access_token");

        var (status, body) = await UserInfo(web, access);

        Assert.Equal(HttpStatusCode.Forbidden, status);
        Assert.Equal("insufficient_scope", Str(body, "error"));
    }

    [Fact]
    public async Task A_userinfo_access_token_ends_with_its_session()
    {
        using var host = Host();
        await using var web = await OidcPipelineHost.StartAsync(host);
        var first = await SignIn(host, web, OidcTestHost.ConfidentialId, "openid");
        Assert.Equal(HttpStatusCode.OK, (await UserInfo(web, Str(first, "access_token"))).Status);

        // Refreshing rotates the session: the credential the first access token belongs to is revoked.
        Assert.Equal(HttpStatusCode.OK, (await Refresh(web, OidcTestHost.ConfidentialId, Str(first, "refresh_token"))).Status);

        Assert.Equal(HttpStatusCode.Unauthorized, (await UserInfo(web, Str(first, "access_token"))).Status);
        Assert.Equal(HttpStatusCode.Unauthorized, (await UserInfo(web, "not-a-token")).Status);
    }
}
