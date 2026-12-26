using System.Net;
using System.Text.Json;
using Microsoft.AspNetCore.WebUtilities;
using Newtonsoft.Json;
using NextGenSoftware.OASIS.API.Core.Helpers;
using NextGenSoftware.OASIS.API.DNA;

namespace NextGenSoftware.OASIS.API.ONODE.WebAPI.UnitTests;

/// <summary>
/// GET /oauth/authorize/client, through the WEB4 pipeline on a HyperDrive V2 instance: what the sign-in hub shows the avatar
/// before it approves (the client's name, the redirect origin and the scopes the client would be granted), with the checks of
/// /oauth/authorize, the avatar's own session token only, no code issued, hub-only CORS and nothing cached.
/// </summary>
[Collection("COSMIC hosted global state")]
public sealed class OidcAuthorizeClientTests
{
    private const string Hub = "https://signin.oasis.test";
    private const string NativeId = "native-app";
    private const string NativeRedirect = "com.example.app:/oauth/callback";

    private static OidcTestHost Host() => new(oidc =>
    {
        oidc.HubOrigins = new() { Hub };
        oidc.Clients.Add(JsonConvert.DeserializeObject<OidcClientSettings>(
            "{\"ClientId\":\"" + NativeId + "\",\"Name\":\"Native app\",\"RedirectUris\":[\"" + NativeRedirect + "\"],\"AllowedScopes\":[\"openid\",\"herzid\"]}")!);
    }, HyperDriveModes.V2);

    private static async Task<string> FirstPartyToken(OidcTestHost host)
    {
        var session = await host.Manager.IssueSessionAsync(host.Signer.Id, "203.0.113.9");
        Assert.False(session.IsError, session.Message);
        return session.Result.JwtToken;
    }

    private static string Path(string? client, string? redirect, string? scope)
    {
        var query = new Dictionary<string, string?>();
        if (client != null) query["client_id"] = client;
        if (redirect != null) query["redirect_uri"] = redirect;
        if (scope != null) query["scope"] = scope;
        return QueryHelpers.AddQueryString("/oauth/authorize/client", query);
    }

    private static async Task<(HttpResponseMessage Response, JsonElement Body)> Get(OidcPipelineHost web, string path, string? bearer, string origin = Hub)
    {
        var response = await web.SendAsync(HttpMethod.Get, path, ("Origin", origin), ("Accept", "application/json"),
            ("Authorization", bearer == null ? null : "Bearer " + bearer));
        var text = await response.Content.ReadAsStringAsync();
        return (response, string.IsNullOrEmpty(text) ? default : JsonDocument.Parse(text).RootElement.Clone());
    }

    [Fact]
    public async Task The_hub_gets_the_client_name_the_redirect_origin_and_the_scopes_it_would_grant()
    {
        using var host = Host();
        await using var web = await OidcPipelineHost.StartAsync(host);

        var (response, body) = await Get(web, Path(OidcTestHost.ConfidentialId, OidcTestHost.RegisteredWithQuery, "openid email herzid"), await FirstPartyToken(host));

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal(OidcTestHost.ConfidentialId, body.GetProperty("client_id").GetString());
        Assert.Equal("Web app", body.GetProperty("client_name").GetString());
        Assert.Equal("https://app.example", body.GetProperty("redirect_origin").GetString());
        // herzid is not in this client's AllowedScopes (the default), so the hub never shows it.
        Assert.Equal(new[] { "openid", "email" }, body.GetProperty("scopes").EnumerateArray().Select(s => s.GetString()).ToArray());
        Assert.Equal(Hub, OidcPipelineHost.Header(response, "Access-Control-Allow-Origin"));
        Assert.Equal("no-store", OidcPipelineHost.Header(response, "Cache-Control"));
        Assert.Contains("Origin", OidcPipelineHost.Header(response, "Vary"));
    }

    [Fact]
    public async Task No_code_is_issued()
    {
        using var host = Host();
        await using var web = await OidcPipelineHost.StartAsync(host);

        var (response, body) = await Get(web, Path(OidcTestHost.ConfidentialId, OidcTestHost.Registered, "openid"), await FirstPartyToken(host));

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Null(response.Headers.Location);
        Assert.DoesNotContain("code", body.EnumerateObject().Select(p => p.Name));
        Assert.DoesNotContain("redirect_url", body.EnumerateObject().Select(p => p.Name));
    }

    [Fact]
    public async Task A_native_app_shows_its_scheme_as_the_redirect_origin()
    {
        using var host = Host();
        await using var web = await OidcPipelineHost.StartAsync(host);

        var (response, body) = await Get(web, Path(NativeId, NativeRedirect, "openid herzid"), await FirstPartyToken(host));

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal("com.example.app:", body.GetProperty("redirect_origin").GetString());
        Assert.Equal("Native app", body.GetProperty("client_name").GetString());
    }

    [Theory]
    [InlineData("not-a-client", OidcTestHost.Registered, "openid", 400, "unauthorized_client")]
    [InlineData(null, OidcTestHost.Registered, "openid", 400, "unauthorized_client")]
    [InlineData(OidcTestHost.ConfidentialId, "https://app.example/callback/", "openid", 400, "invalid_request")]
    [InlineData(OidcTestHost.ConfidentialId, OidcTestHost.OtherRegistered, "openid", 400, "invalid_request")]
    [InlineData(OidcTestHost.ConfidentialId, null, "openid", 400, "invalid_request")]
    [InlineData(OidcTestHost.ConfidentialId, OidcTestHost.Registered, "openid wallets", 400, "invalid_scope")]
    [InlineData(OidcTestHost.ConfidentialId, OidcTestHost.Registered, "oasis_api", 400, "invalid_scope")]
    [InlineData(OidcTestHost.ConfidentialId, OidcTestHost.Registered, null, 400, "invalid_scope")]
    public async Task A_request_authorize_would_refuse_gets_the_same_error_as_JSON(string? client, string? redirect, string? scope, int status, string error)
    {
        using var host = Host();
        await using var web = await OidcPipelineHost.StartAsync(host);

        var (response, body) = await Get(web, Path(client, redirect, scope), await FirstPartyToken(host));

        Assert.Equal(status, (int)response.StatusCode);
        Assert.Equal(error, body.GetProperty("error").GetString());
        Assert.Null(response.Headers.Location);
        Assert.Equal("no-store", OidcPipelineHost.Header(response, "Cache-Control"));
    }

    [Fact]
    public async Task Without_the_avatars_own_session_token_the_answer_is_login_required()
    {
        using var host = Host();
        await using var web = await OidcPipelineHost.StartAsync(host);
        var path = Path(OidcTestHost.ConfidentialId, OidcTestHost.Registered, "openid");
        // A token issued to a client names that client (azp): it never stands in for the avatar.
        var clientToken = (await host.Manager.IssueSessionAsync(host.Signer.Id, "203.0.113.9", OidcTestHost.ConfidentialId, "openid oasis_api")).Result.JwtToken;

        var (none, noneBody) = await Get(web, path, null);
        var (issued, issuedBody) = await Get(web, path, clientToken);

        Assert.Equal(HttpStatusCode.Unauthorized, none.StatusCode);
        Assert.Equal("login_required", noneBody.GetProperty("error").GetString());
        Assert.Equal(HttpStatusCode.Unauthorized, issued.StatusCode);
        Assert.Equal("login_required", issuedBody.GetProperty("error").GetString());
    }

    [Fact]
    public async Task Only_the_hub_origin_gets_CORS_headers()
    {
        using var host = Host();
        await using var web = await OidcPipelineHost.StartAsync(host);
        var path = Path(OidcTestHost.ConfidentialId, OidcTestHost.Registered, "openid");

        var hubPreflight = await web.PreflightAsync(path, Hub);
        var otherPreflight = await web.PreflightAsync(path, "https://app.example");
        var (other, _) = await Get(web, path, await FirstPartyToken(host), origin: "https://app.example");

        Assert.Equal(Hub, OidcPipelineHost.Header(hubPreflight, "Access-Control-Allow-Origin"));
        Assert.Equal("GET", OidcPipelineHost.Header(hubPreflight, "Access-Control-Allow-Methods"));
        Assert.Equal("", OidcPipelineHost.Header(otherPreflight, "Access-Control-Allow-Origin"));
        Assert.Equal("", OidcPipelineHost.Header(other, "Access-Control-Allow-Origin"));
    }

    [Fact]
    public async Task With_OIDC_off_the_endpoint_is_not_there()
    {
        using var host = new OidcTestHost(oidc => oidc.Enabled = false, HyperDriveModes.V2);
        await using var web = await OidcPipelineHost.StartAsync(host);

        var (response, _) = await Get(web, Path(OidcTestHost.ConfidentialId, OidcTestHost.Registered, "openid"), await FirstPartyToken(host));

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
    }
}
