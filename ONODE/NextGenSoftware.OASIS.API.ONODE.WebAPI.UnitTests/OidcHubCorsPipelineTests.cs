using System.Net;
using System.Text.Json;
using Microsoft.AspNetCore.WebUtilities;

namespace NextGenSoftware.OASIS.API.ONODE.WebAPI.UnitTests;

/// <summary>
/// The CORS policy of /oauth/authorize through the real WEB4 pipeline (routing, Startup's browser CORS, JwtMiddleware, the
/// controllers): it is chosen by the routed endpoint, so every spelling routing maps to authorize (trailing slash, upper case)
/// gets only the hub policy, for the preflight and the request alike, while every other route keeps the policy it had.
/// </summary>
[Collection("COSMIC hosted global state")]
public sealed class OidcHubCorsPipelineTests
{
    private const string Hub = "https://signin.oasis.test";
    private const string Other = "https://app.example";
    private const string Challenge = "E9Melhoa2OwvFrEMTJguCHaoeK1t8URWbuGJSstw-cM";

    public static readonly TheoryData<string> AuthorizePaths = new() { "/oauth/authorize", "/oauth/authorize/", "/OAUTH/AUTHORIZE/", "/OAuth/Authorize" };

    private static string Query =>
        $"?response_type=code&client_id={OidcTestHost.PublicId}&redirect_uri={Uri.EscapeDataString(OidcTestHost.PublicRegistered)}" +
        $"&scope=openid&state=st-7&code_challenge={Challenge}&code_challenge_method=S256";

    private static OidcTestHost HubHost() => new(oidc => oidc.HubOrigins = new() { Hub });

    [Theory]
    [MemberData(nameof(AuthorizePaths))]
    public async Task The_hub_origin_passes_the_preflight_with_GET_and_only_the_Authorization_and_Accept_headers(string path)
    {
        using var oidc = HubHost();
        await using var pipeline = await OidcPipelineHost.StartAsync(oidc);

        var response = await pipeline.PreflightAsync(path, Hub);

        Assert.Equal(HttpStatusCode.NoContent, response.StatusCode);
        Assert.Equal(Hub, OidcPipelineHost.Header(response, "Access-Control-Allow-Origin"));
        Assert.Equal("", OidcPipelineHost.Header(response, "Access-Control-Allow-Credentials"));
        Assert.Equal("GET", OidcPipelineHost.Header(response, "Access-Control-Allow-Methods"));
        var allowed = OidcPipelineHost.Header(response, "Access-Control-Allow-Headers").ToLowerInvariant();
        Assert.Contains("authorization", allowed);
        Assert.Contains("accept", allowed);
    }

    [Theory]
    [MemberData(nameof(AuthorizePaths))]
    public async Task Another_origin_gets_no_CORS_headers_on_the_preflight(string path)
    {
        using var oidc = HubHost();
        await using var pipeline = await OidcPipelineHost.StartAsync(oidc);

        var response = await pipeline.PreflightAsync(path, Other);

        Assert.Equal("", OidcPipelineHost.Header(response, "Access-Control-Allow-Origin"));
    }

    [Theory]
    [MemberData(nameof(AuthorizePaths))]
    public async Task A_preflight_asking_for_other_headers_is_not_allowed_even_for_the_hub_and_only_GET_is_served(string path)
    {
        using var oidc = HubHost();
        await using var pipeline = await OidcPipelineHost.StartAsync(oidc);

        var otherHeader = await pipeline.PreflightAsync(path, Hub, headers: "authorization,content-type,idempotency-key");
        var post = await pipeline.SendAsync(HttpMethod.Post, path, ("Origin", Hub), ("Accept", "application/json"));

        // The browser sends the request only when the answer allows the method and every header it asked for.
        var allowedHeaders = OidcPipelineHost.Header(otherHeader, "Access-Control-Allow-Headers").ToLowerInvariant();
        Assert.DoesNotContain("content-type", allowedHeaders);
        Assert.DoesNotContain("idempotency-key", allowedHeaders);
        Assert.Equal("GET", OidcPipelineHost.Header(otherHeader, "Access-Control-Allow-Methods"));
        // The hub policy belongs to the GET endpoint. There is no other method on this path: a POST is refused and carries no
        // code, whichever policy answers its preflight.
        Assert.Equal(System.Net.HttpStatusCode.MethodNotAllowed, post.StatusCode);
        Assert.Null(post.Headers.Location);
        Assert.DoesNotContain("code", await post.Content.ReadAsStringAsync());
    }

    [Theory]
    [MemberData(nameof(AuthorizePaths))]
    public async Task The_hub_reads_the_JSON_answer_and_it_is_never_cached(string path)
    {
        using var oidc = HubHost();
        await using var pipeline = await OidcPipelineHost.StartAsync(oidc);

        var response = await pipeline.SendAsync(HttpMethod.Get, path + Query, ("Origin", Hub), ("Accept", "application/json"));

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal(Hub, OidcPipelineHost.Header(response, "Access-Control-Allow-Origin"));
        Assert.Equal("no-store", OidcPipelineHost.Header(response, "Cache-Control"));
        var url = JsonDocument.Parse(await response.Content.ReadAsStringAsync()).RootElement.GetProperty("redirect_url").GetString()!;
        // No bearer token: the answer is the error for the registered redirect URI, with the state and no code.
        var query = QueryHelpers.ParseQuery(new Uri(url).Query);
        Assert.Equal("login_required", query["error"].ToString());
        Assert.Equal("st-7", query["state"].ToString());
        Assert.False(query.ContainsKey("code"));
    }

    [Theory]
    [MemberData(nameof(AuthorizePaths))]
    public async Task Another_origin_gets_the_302_and_no_CORS_headers(string path)
    {
        using var oidc = HubHost();
        await using var pipeline = await OidcPipelineHost.StartAsync(oidc);

        var response = await pipeline.SendAsync(HttpMethod.Get, path + Query, ("Origin", Other), ("Accept", "application/json, text/plain, */*"));

        Assert.Equal(HttpStatusCode.Redirect, response.StatusCode);
        Assert.Equal("", OidcPipelineHost.Header(response, "Access-Control-Allow-Origin"));
        Assert.StartsWith(OidcTestHost.PublicRegistered + "?", response.Headers.Location!.OriginalString);
    }

    [Fact]
    public async Task With_no_hub_origins_no_origin_gets_CORS_headers_on_authorize()
    {
        using var oidc = new OidcTestHost();
        await using var pipeline = await OidcPipelineHost.StartAsync(oidc);

        var preflight = await pipeline.PreflightAsync("/oauth/authorize/", Hub);
        var get = await pipeline.SendAsync(HttpMethod.Get, "/oauth/authorize" + Query, ("Origin", Hub), ("Accept", "application/json"));

        Assert.Equal("", OidcPipelineHost.Header(preflight, "Access-Control-Allow-Origin"));
        Assert.Equal("", OidcPipelineHost.Header(get, "Access-Control-Allow-Origin"));
        Assert.Equal(HttpStatusCode.Redirect, get.StatusCode);
    }

    // ── every other route keeps the policy it had ─────────────────────────────

    [Theory]
    [InlineData("/oauth/token", "POST", "content-type")]
    [InlineData("/oauth/userinfo", "GET", "authorization")]
    [InlineData("/.well-known/openid-configuration", "GET", "accept")]
    [InlineData("/api/health", "GET", "authorization,content-type,idempotency-key")]
    [InlineData("/api/karma/weightings", "GET", "authorization")] // a controller with an unnamed [EnableCors()]
    public async Task Other_routes_keep_the_open_policy_for_any_origin(string path, string method, string headers)
    {
        using var oidc = HubHost();
        await using var pipeline = await OidcPipelineHost.StartAsync(oidc);

        var fromOther = await pipeline.PreflightAsync(path, Other, method, headers);
        var fromHub = await pipeline.PreflightAsync(path, Hub, method, headers);

        Assert.Equal("*", OidcPipelineHost.Header(fromOther, "Access-Control-Allow-Origin"));
        Assert.Equal("*", OidcPipelineHost.Header(fromHub, "Access-Control-Allow-Origin"));
    }

    [Fact]
    public async Task A_plain_API_request_keeps_the_open_policy_and_the_first_party_cookie_policy()
    {
        using var oidc = HubHost();
        await using var pipeline = await OidcPipelineHost.StartAsync(oidc);

        var open = await pipeline.SendAsync(HttpMethod.Get, "/api/health", ("Origin", Other));
        var firstParty = await pipeline.SendAsync(HttpMethod.Get, "/api/health", ("Origin", Startup.SessionCookieOrigin));
        var userinfo = await pipeline.SendAsync(HttpMethod.Get, "/oauth/userinfo", ("Origin", Other));

        Assert.Equal(HttpStatusCode.OK, open.StatusCode);
        Assert.Equal("*", OidcPipelineHost.Header(open, "Access-Control-Allow-Origin"));
        Assert.Equal(Startup.SessionCookieOrigin, OidcPipelineHost.Header(firstParty, "Access-Control-Allow-Origin"));
        Assert.Equal("true", OidcPipelineHost.Header(firstParty, "Access-Control-Allow-Credentials"));
        Assert.Equal("*", OidcPipelineHost.Header(userinfo, "Access-Control-Allow-Origin"));
    }
}
