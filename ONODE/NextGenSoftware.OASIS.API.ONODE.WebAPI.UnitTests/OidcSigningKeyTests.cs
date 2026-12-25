using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using Microsoft.AspNetCore.Mvc;
using Microsoft.IdentityModel.JsonWebTokens;
using Microsoft.IdentityModel.Tokens;
using NextGenSoftware.OASIS.API.DNA;
using NextGenSoftware.OASIS.API.ONODE.WebAPI.Models;
using NextGenSoftware.OASIS.API.ONODE.WebAPI.Services.Oidc;

namespace NextGenSoftware.OASIS.API.ONODE.WebAPI.UnitTests;

/// <summary>
/// The RS256 signing keys (OASIS.Security.Oidc.SigningKeys): the key set publishes only public parts, ID tokens verify against
/// it, userinfo accepts only RS256 tokens signed by a published key, keys rotate without a gap, and an enabled instance with no
/// usable key or no configured issuer answers a clear configuration error instead of guessing. The issuer is never taken from
/// the request. All keys are generated in memory by the tests.
/// </summary>
[Collection("COSMIC hosted global state")]
public sealed class OidcSigningKeyTests
{
    private const string Nonce = "n-0S6_WzA2Mj";

    private static OidcSigningKeySettings Key(string kid, string? pem = null, DateTime? notBefore = null, DateTime? retireAfter = null)
        => new() { Kid = kid, PrivateKeyPem = pem ?? OidcTestHost.NewKeyPem(2048), NotBefore = notBefore, RetireAfter = retireAfter };

    private static string CodeFor(OidcTestHost host, string scope = "openid profile email", string? nonce = Nonce)
        => OidcTestHost.CodeOf(host.Controller(host.Signer).Authorize("code", OidcTestHost.ConfidentialId, OidcTestHost.Registered, scope, "s-1",
            OidcTestHost.Challenge, "S256", nonce));

    private static OidcTokenRequest CodeForm(string code) => new()
    {
        grant_type = "authorization_code", code = code, client_id = OidcTestHost.ConfidentialId, redirect_uri = OidcTestHost.Registered,
        client_secret = OidcTestHost.ConfidentialSecret, code_verifier = OidcTestHost.Verifier
    };

    private static async Task<JsonElement> TokensAsync(OidcTestHost host, string scope = "openid profile email", string? nonce = Nonce)
    {
        var result = await host.Controller().Token(CodeForm(CodeFor(host, scope, nonce)));
        return OidcTestHost.Json(Assert.IsType<OkObjectResult>(result));
    }

    private static JsonWebKeySet KeySet(OidcTestHost host) => new(OidcTestHost.Json(host.Controller().Jwks()).GetRawText());

    private static async Task<TokenValidationResult> VerifyIdTokenAsync(string idToken, JsonWebKeySet keys)
        => await new JsonWebTokenHandler().ValidateTokenAsync(idToken, new TokenValidationParameters
        {
            ValidAlgorithms = new[] { SecurityAlgorithms.RsaSha256 },
            IssuerSigningKeys = keys.GetSigningKeys(),
            ValidIssuer = OidcTestHost.Issuer,
            ValidAudience = OidcTestHost.ConfidentialId,
            ClockSkew = TimeSpan.Zero,
        });

    private static async Task<IActionResult> UserInfoAsync(OidcTestHost host, string accessToken)
        => await host.Controller(authorization: "Bearer " + accessToken).UserInfo();

    /// <summary>A userinfo access token as this server shapes one, signed by <paramref name="credentials"/>.</summary>
    private static string ForgedAccessToken(OidcTestHost host, SigningCredentials? credentials, string typ = OidcAccessTokens.TokenType)
        => new JsonWebTokenHandler().CreateToken(new SecurityTokenDescriptor
        {
            TokenType = typ,
            Issuer = OidcTestHost.Issuer,
            Audience = OidcTestHost.Issuer,
            Expires = DateTime.UtcNow.AddMinutes(5),
            Claims = new Dictionary<string, object>
            {
                ["sub"] = host.Signer.Id.ToString("D"), ["client_id"] = OidcTestHost.ConfidentialId, ["azp"] = OidcTestHost.ConfidentialId, ["scope"] = "openid email",
            },
            SigningCredentials = credentials,
        });

    // ── the key set ───────────────────────────────────────────────────────────

    [Fact]
    public void The_key_set_publishes_only_the_public_part_of_each_key_and_may_be_cached_for_an_hour()
    {
        using var host = new OidcTestHost();
        var controller = host.Controller();

        var body = OidcTestHost.Json(controller.Jwks());

        var key = Assert.Single(body.GetProperty("keys").EnumerateArray());
        Assert.Equal(new[] { "kty", "use", "alg", "kid", "n", "e" }, key.EnumerateObject().Select(p => p.Name).ToArray());
        Assert.Equal("RSA", key.GetProperty("kty").GetString());
        Assert.Equal("sig", key.GetProperty("use").GetString());
        Assert.Equal("RS256", key.GetProperty("alg").GetString());
        Assert.Equal(OidcTestHost.TestKid, key.GetProperty("kid").GetString());
        foreach (var privatePart in new[] { "d", "p", "q", "dp", "dq", "qi", "k" })
            Assert.False(key.TryGetProperty(privatePart, out _), $"The key set must never hold '{privatePart}'.");
        Assert.Equal("public, max-age=3600", controller.Response.Headers.CacheControl.ToString());

        using var rsa = RSA.Create();
        rsa.ImportFromPem(OidcTestHost.TestKeyPem);
        Assert.Equal(Base64UrlEncoder.Encode(rsa.ExportParameters(false).Modulus), key.GetProperty("n").GetString());
    }

    [Fact]
    public void Discovery_names_RS256_and_the_key_set_of_the_configured_issuer()
    {
        using var host = new OidcTestHost();

        var body = OidcTestHost.Json(host.Controller().Discovery());

        Assert.Equal(OidcTestHost.Issuer, body.GetProperty("issuer").GetString());
        Assert.Equal(OidcTestHost.Issuer + "/oauth/jwks", body.GetProperty("jwks_uri").GetString());
        Assert.Equal(new[] { "RS256" }, body.GetProperty("id_token_signing_alg_values_supported").EnumerateArray().Select(a => a.GetString()).ToArray());
        var claims = body.GetProperty("claims_supported").EnumerateArray().Select(c => c.GetString()).ToArray();
        Assert.Contains("nonce", claims);
        Assert.Contains("auth_time", claims);
        Assert.Contains("azp", claims);
    }

    // ── ID tokens ─────────────────────────────────────────────────────────────

    [Fact]
    public async Task A_code_granted_openid_returns_an_id_token_that_verifies_against_the_key_set()
    {
        using var host = new OidcTestHost();
        var before = DateTime.UtcNow.AddSeconds(-1);

        var tokens = await TokensAsync(host);

        var idToken = tokens.GetProperty("id_token").GetString()!;
        var header = new JsonWebToken(idToken);
        Assert.Equal("RS256", header.Alg);
        Assert.Equal(OidcTestHost.TestKid, header.Kid);
        var verified = await VerifyIdTokenAsync(idToken, KeySet(host));
        Assert.True(verified.IsValid, verified.Exception?.Message);
        var token = (JsonWebToken)verified.SecurityToken;
        Assert.Equal(host.Signer.Id.ToString("D"), token.Subject);
        Assert.Equal(OidcTestHost.ConfidentialId, token.GetClaim("azp").Value);
        Assert.Equal(Nonce, token.GetClaim("nonce").Value);
        var authTime = EpochTime.DateTime(long.Parse(token.GetClaim("auth_time").Value));
        Assert.InRange(authTime, before.AddSeconds(-1), DateTime.UtcNow.AddSeconds(1));
        Assert.False(token.TryGetClaim("email", out _), "Profile claims come from userinfo, not the ID token.");
    }

    [Fact]
    public async Task The_id_token_carries_no_nonce_when_the_client_sent_none()
    {
        using var host = new OidcTestHost();

        var tokens = await TokensAsync(host, nonce: null);

        Assert.False(new JsonWebToken(tokens.GetProperty("id_token").GetString()).TryGetClaim("nonce", out _));
    }

    [Fact]
    public async Task The_refresh_grant_returns_no_id_token()
    {
        using var host = new OidcTestHost();
        var tokens = await TokensAsync(host);

        var refreshed = await host.Controller().Token(new OidcTokenRequest
        {
            grant_type = "refresh_token", refresh_token = tokens.GetProperty("refresh_token").GetString(), client_id = OidcTestHost.ConfidentialId,
            client_secret = OidcTestHost.ConfidentialSecret
        });

        var body = OidcTestHost.Json(Assert.IsType<OkObjectResult>(refreshed));
        Assert.False(body.TryGetProperty("id_token", out _));
    }

    // ── the userinfo access token ─────────────────────────────────────────────

    [Fact]
    public async Task The_userinfo_access_token_is_RS256_with_the_kid_and_userinfo_accepts_it()
    {
        using var host = new OidcTestHost();
        var access = (await TokensAsync(host)).GetProperty("access_token").GetString()!;

        var header = new JsonWebToken(access);
        Assert.Equal("RS256", header.Alg);
        Assert.Equal(OidcTestHost.TestKid, header.Kid);
        Assert.Equal(OidcAccessTokens.TokenType, header.Typ);
        var claims = OidcTestHost.Json(Assert.IsType<OkObjectResult>(await UserInfoAsync(host, access)));
        Assert.Equal(host.Signer.Id.ToString("D"), claims.GetProperty("sub").GetString());
    }

    [Fact]
    public async Task Userinfo_refuses_an_unsigned_token()
    {
        using var host = new OidcTestHost();
        var real = new JsonWebToken((await TokensAsync(host)).GetProperty("access_token").GetString());
        var unsigned = Base64UrlEncoder.Encode("{\"alg\":\"none\",\"typ\":\"at+jwt\",\"kid\":\"" + OidcTestHost.TestKid + "\"}") + "." + real.EncodedPayload + ".";

        Assert.IsType<UnauthorizedObjectResult>(await UserInfoAsync(host, unsigned));
    }

    [Fact]
    public async Task Userinfo_refuses_HS256_tokens_whatever_the_secret_including_the_public_key()
    {
        using var host = new OidcTestHost();
        using var rsa = RSA.Create();
        rsa.ImportFromPem(OidcTestHost.TestKeyPem);
        var secrets = new[]
        {
            rsa.ExportParameters(false).Modulus!,
            Encoding.ASCII.GetBytes(rsa.ExportSubjectPublicKeyInfoPem()),
            Encoding.UTF8.GetBytes(host.Dna.OASIS.Security.SecretKey),
        };

        foreach (var secret in secrets)
        {
            var credentials = new SigningCredentials(new SymmetricSecurityKey(secret) { KeyId = OidcTestHost.TestKid }, SecurityAlgorithms.HmacSha256);
            Assert.IsType<UnauthorizedObjectResult>(await UserInfoAsync(host, ForgedAccessToken(host, credentials)));
        }
    }

    [Fact]
    public async Task Userinfo_refuses_a_token_signed_by_a_key_that_is_not_published()
    {
        using var host = new OidcTestHost();
        using var other = RSA.Create(2048);

        var unknownKid = ForgedAccessToken(host, new SigningCredentials(new RsaSecurityKey(other) { KeyId = "someone-else" }, SecurityAlgorithms.RsaSha256));
        var publishedKidOtherKey = ForgedAccessToken(host, new SigningCredentials(new RsaSecurityKey(other) { KeyId = OidcTestHost.TestKid }, SecurityAlgorithms.RsaSha256));
        var noKid = ForgedAccessToken(host, new SigningCredentials(new RsaSecurityKey(other), SecurityAlgorithms.RsaSha256));

        Assert.IsType<UnauthorizedObjectResult>(await UserInfoAsync(host, unknownKid));
        Assert.IsType<UnauthorizedObjectResult>(await UserInfoAsync(host, publishedKidOtherKey));
        Assert.IsType<UnauthorizedObjectResult>(await UserInfoAsync(host, noKid));
    }

    [Fact]
    public async Task Userinfo_refuses_an_id_token_or_a_token_of_another_type()
    {
        using var host = new OidcTestHost();
        var tokens = await TokensAsync(host);
        var signer = OidcSigningKeys.Signer(host.Dna.OASIS.Security.Oidc, DateTime.UtcNow)!;

        Assert.IsType<UnauthorizedObjectResult>(await UserInfoAsync(host, tokens.GetProperty("id_token").GetString()!));
        Assert.IsType<UnauthorizedObjectResult>(await UserInfoAsync(host, ForgedAccessToken(host, signer.SigningCredentials, typ: "JWT")));
    }

    // ── rotation ──────────────────────────────────────────────────────────────

    [Fact]
    public async Task During_a_rotation_both_keys_are_published_the_newest_signs_and_the_old_keys_tokens_still_work()
    {
        var now = DateTime.UtcNow;
        var oldKey = Key("old-key", notBefore: now.AddDays(-30));
        var newKey = Key("new-key", notBefore: now.AddMinutes(-5));
        var nextKey = Key("next-key", notBefore: now.AddDays(1));
        using var host = new OidcTestHost(oidc => oidc.SigningKeys = new() { oldKey, newKey, nextKey });
        var oidc = host.Dna.OASIS.Security.Oidc;

        Assert.Equal("new-key", OidcSigningKeys.Signer(oidc, now)!.Kid);
        Assert.Equal(new[] { "old-key", "new-key", "next-key" }, KeySet(host).Keys.Select(k => k.Kid).ToArray());
        Assert.Equal("new-key", new JsonWebToken((await TokensAsync(host)).GetProperty("id_token").GetString()).Kid);

        var oldSigner = OidcSigningKeys.Published(oidc, now).Single(k => k.Kid == "old-key");
        var fromOldKey = ForgedAccessToken(host, oldSigner.SigningCredentials);
        Assert.IsType<OkObjectResult>(await UserInfoAsync(host, fromOldKey));

        // Once the old key is retired it is neither published nor accepted.
        oidc.SigningKeys[0].RetireAfter = now.AddSeconds(-1);
        Assert.Equal(new[] { "new-key", "next-key" }, KeySet(host).Keys.Select(k => k.Kid).ToArray());
        Assert.IsType<UnauthorizedObjectResult>(await UserInfoAsync(host, fromOldKey));
    }

    [Fact]
    public void A_key_whose_NotBefore_is_still_ahead_is_published_but_never_signs()
    {
        var now = DateTime.UtcNow;
        using var host = new OidcTestHost(oidc => oidc.SigningKeys = new() { Key("only-later", notBefore: now.AddHours(1)) });

        Assert.Null(OidcSigningKeys.Signer(host.Dna.OASIS.Security.Oidc, now));
        var problem = OidcSigningKeys.ConfigurationError(host.Dna.OASIS.Security.Oidc, now);
        Assert.Contains("SigningKeys", problem);
    }

    // ── configuration errors ──────────────────────────────────────────────────

    public static IEnumerable<object[]> BrokenKeys()
    {
        yield return new object[] { "no keys", new List<OidcSigningKeySettings>(), "no RSA key that can sign" };
        yield return new object[] { "a 1024-bit key", new List<OidcSigningKeySettings> { Key("small", OidcTestHost.NewKeyPem(1024)) }, "1024 bits" };
        yield return new object[] { "a public key only", new List<OidcSigningKeySettings> { Key("public", PublicPem()) }, "not an RSA private key" };
        yield return new object[] { "text that is not a key", new List<OidcSigningKeySettings> { Key("junk", "pending") }, "not an RSA private key" };
        yield return new object[] { "no kid", new List<OidcSigningKeySettings> { Key("") }, "has no Kid" };
        yield return new object[] { "every key retired", new List<OidcSigningKeySettings> { Key("gone", retireAfter: DateTime.UtcNow.AddDays(-1)) }, "no RSA key that can sign" };
    }

    private static string PublicPem()
    {
        using var rsa = RSA.Create(2048);
        return rsa.ExportSubjectPublicKeyInfoPem();
    }

    [Theory]
    [MemberData(nameof(BrokenKeys))]
    public async Task An_enabled_instance_without_a_usable_signing_key_answers_a_clear_configuration_error_on_every_endpoint(
        string _, List<OidcSigningKeySettings> keys, string reason)
    {
        using var host = new OidcTestHost(oidc => oidc.SigningKeys = keys);

        var results = new[]
        {
            host.Controller().Discovery(),
            host.Controller().Jwks(),
            host.Controller(host.Signer).Authorize("code", OidcTestHost.ConfidentialId, OidcTestHost.Registered, "openid", "s", OidcTestHost.Challenge, "S256"),
            host.Controller(host.Signer).AuthorizeClient(OidcTestHost.ConfidentialId, OidcTestHost.Registered, "openid"),
            await host.Controller().Token(CodeForm("any-code")),
            await host.Controller(authorization: "Bearer x.y.z").UserInfo(),
        };

        foreach (var result in results)
        {
            var error = Assert.IsType<ObjectResult>(result);
            Assert.Equal(500, error.StatusCode);
            var body = OidcTestHost.Json(error);
            Assert.Equal("server_error", body.GetProperty("error").GetString());
            var description = body.GetProperty("error_description").GetString()!;
            Assert.Contains(reason, description);
            Assert.DoesNotContain("PRIVATE KEY", description);
            Assert.DoesNotContain(host.Dna.OASIS.Security.SecretKey, description);
        }
    }

    [Fact]
    public void Keys_are_read_again_when_the_settings_change()
    {
        using var host = new OidcTestHost();
        var oidc = host.Dna.OASIS.Security.Oidc;
        Assert.Equal(OidcTestHost.TestKid, OidcSigningKeys.Signer(oidc, DateTime.UtcNow)!.Kid);

        oidc.SigningKeys = new() { Key("replacement") };

        Assert.Equal("replacement", OidcSigningKeys.Signer(oidc, DateTime.UtcNow)!.Kid);
    }

    // ── the issuer ────────────────────────────────────────────────────────────

    [Fact]
    public void With_no_issuer_configured_discovery_never_names_the_host_the_request_claims()
    {
        using var host = new OidcTestHost(oidc => oidc.Issuer = "");
        var controller = host.Controller();
        controller.HttpContext.Request.Host = new Microsoft.AspNetCore.Http.HostString("other.example");
        controller.HttpContext.Request.Headers["X-Forwarded-Host"] = "other.example";

        var result = controller.Discovery();

        Assert.DoesNotContain("other.example", OidcTestHost.Json(result).GetRawText());
        var error = Assert.IsType<ObjectResult>(result);
        Assert.Equal(500, error.StatusCode);
        Assert.Contains("OASIS.Security.Oidc.Issuer", OidcTestHost.Json(error).GetProperty("error_description").GetString());
    }

    [Fact]
    public async Task With_no_issuer_configured_no_code_or_token_is_issued()
    {
        using var host = new OidcTestHost(oidc => oidc.Issuer = "");

        var authorize = host.Controller(host.Signer).Authorize("code", OidcTestHost.ConfidentialId, OidcTestHost.Registered, "openid", "s", OidcTestHost.Challenge, "S256");
        var token = await host.Controller().Token(CodeForm("any-code"));

        Assert.Equal(500, Assert.IsType<ObjectResult>(authorize).StatusCode);
        Assert.Equal(500, Assert.IsType<ObjectResult>(token).StatusCode);
    }

    [Theory]
    [InlineData("https://api.example", null)]
    [InlineData("https://api.example/", null)]
    [InlineData("http://localhost:5000", null)]
    [InlineData("http://127.0.0.1:4000", null)]
    [InlineData("", "is empty")]
    [InlineData("   ", "is empty")]
    [InlineData("http://api.example", "https")]
    [InlineData("api.example", "https")]
    [InlineData("https://api.example/?tenant=1", "no query")]
    [InlineData("https://api.example/#x", "no query")]
    [InlineData("https://user@api.example", "https")]
    public void The_issuer_must_be_an_https_url_or_loopback_http(string issuer, string? problem)
    {
        var found = OidcIssuer.Problem(issuer);

        if (problem == null)
        {
            Assert.Null(found);
            Assert.Equal(issuer.TrimEnd('/'), OidcIssuer.Resolve(new OidcSettings { Issuer = issuer }));
        }
        else
        {
            Assert.Contains(problem, found);
            Assert.Null(OidcIssuer.Resolve(new OidcSettings { Issuer = issuer }));
        }
    }

    [Fact]
    public void Discovery_trims_a_trailing_slash_from_the_issuer()
    {
        using var host = new OidcTestHost(oidc => oidc.Issuer = OidcTestHost.Issuer + "/");

        Assert.Equal(OidcTestHost.Issuer, OidcTestHost.Json(host.Controller().Discovery()).GetProperty("issuer").GetString());
    }
}
