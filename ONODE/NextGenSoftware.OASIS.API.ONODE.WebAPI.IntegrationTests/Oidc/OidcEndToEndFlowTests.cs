using System.Net;
using System.Reflection;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using FluentAssertions;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.ApplicationParts;
using Microsoft.AspNetCore.Mvc.Controllers;
using Microsoft.AspNetCore.TestHost;
using Microsoft.AspNetCore.WebUtilities;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.IdentityModel.JsonWebTokens;
using Microsoft.IdentityModel.Tokens;
using NextGenSoftware.OASIS.API.Core.Enums;
using NextGenSoftware.OASIS.API.Core.Managers;
using NextGenSoftware.OASIS.API.Core.Objects;
using NextGenSoftware.OASIS.API.DNA;
using NextGenSoftware.OASIS.API.ONODE.WebAPI.Controllers;
using NextGenSoftware.OASIS.API.ONODE.WebAPI.Middleware;
using NextGenSoftware.OASIS.API.ONODE.WebAPI.Services.Oidc;
using NextGenSoftware.OASIS.API.Providers.LocalFileOASIS;
using NextGenSoftware.Utilities;
using Boot = NextGenSoftware.OASIS.OASISBootLoader.OASISBootLoader;
using CoreAvatar = NextGenSoftware.OASIS.API.Core.Holons.Avatar;

namespace NextGenSoftware.OASIS.API.ONODE.WebAPI.IntegrationTests.Oidc
{
    /// <summary>The OIDC flow sets process-wide state (the DNA and the avatar manager), so it runs on its own.</summary>
    [CollectionDefinition(Name, DisableParallelization = true)]
    public sealed class OidcFlowCollection
    {
        public const string Name = "OIDC end-to-end flow";
    }

    /// <summary>
    /// The whole "Login with OASIS" flow over HTTP on a TestServer: the WEB4 request pipeline (routing, the bearer middleware, the
    /// real OidcController) over a real AvatarManager and a real local file store on a HyperDrive V2 instance. A client reads the
    /// discovery document, the avatar's own WEB4 session authorises a code (PKCE S256), the client exchanges it, verifies the
    /// ID token with the keys from /oauth/jwks only, reads /oauth/userinfo with the access token and refreshes it. The signing key
    /// is made in memory for the run; nothing is stored outside a temporary folder.
    /// </summary>
    [Collection(OidcFlowCollection.Name)]
    public sealed class OidcEndToEndFlowTests : IAsyncLifetime
    {
        private const string Issuer = "https://oasis.e2e.test";
        private const string ClientId = "e2e-app";
        private const string ClientSecret = "e2e-client-secret-for-this-test";
        private const string RedirectUri = "https://e2e.example/cb";
        private const string HubOrigin = "https://hub.e2e.test";
        private const string Verifier = "dBjftJeZ4CVP-mB92K27uhbUJU1p1r_wW1gFWFOEjXk";
        private const string Challenge = "E9Melhoa2OwvFrEMTJguCHaoeK1t8URWbuGJSstw-cM";   // RFC 7636 appendix B

        private readonly DirectoryInfo _folder = Directory.CreateTempSubdirectory("oasis-oidc-e2e-");
        private readonly FieldInfo _managerField = typeof(Program).GetField("_avatarManager", BindingFlags.Static | BindingFlags.NonPublic)!;
        private OASISDNA? _previousBootDna;
        private OASISDNA? _previousManagerDna;
        private object? _previousManager;
        private AvatarManager _manager = null!;
        private CoreAvatar _avatar = null!;
        private IHost _host = null!;
        private HttpClient _client = null!;

        public async Task InitializeAsync()
        {
            using var rsa = RSA.Create(2048);
            var dna = new OASISDNA();
            dna.OASIS.HyperDriveMode = HyperDriveModes.V2;
            dna.OASIS.StorageProviders = new StorageProviderSettings { ProviderMethodCallTimeOutSeconds = 30 };
            dna.OASIS.Email ??= new EmailSettings();
            dna.OASIS.Email.DisableAllEmails = true;
            dna.OASIS.Security = new SecuritySettings
            {
                SecretKey = Convert.ToHexString(RandomNumberGenerator.GetBytes(32)),
                JwtTokenExpirationMinutes = 15,
                RefreshTokenExpirationDays = 7,
                Oidc = new OidcSettings
                {
                    Enabled = true,
                    Issuer = Issuer,
                    HubOrigins = new() { HubOrigin },
                    SigningKeys = new() { new() { Kid = "e2e-key", PrivateKeyPem = rsa.ExportPkcs8PrivateKeyPem() } },
                    Clients = new()
                    {
                        new()
                        {
                            ClientId = ClientId, Name = "End-to-end app", RedirectUris = new() { RedirectUri },
                            ClientSecretSha256 = Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(ClientSecret))).ToLowerInvariant(),
                            AllowedScopes = new() { "openid", "profile", "email" },
                        },
                    },
                },
            };

            var store = new LocalFileOASIS(storageDirectory: _folder.FullName);
            (await store.ActivateProviderAsync()).IsError.Should().BeFalse();
            var providers = new ProviderManager(null, dna) { IsAutoFailOverEnabled = false, IsAutoLoadBalanceEnabled = false, IsAutoReplicationEnabled = false };
            providers.RegisterProvider(store).Should().BeTrue();
            providers.SetAndActivateCurrentStorageProvider(store).IsError.Should().BeFalse();
            providers.SetAutoFailOverForProvidersForAvatarLogin(true, new[] { ProviderType.LocalFileOASIS }).Should().BeTrue();
            _manager = (AvatarManager)Activator.CreateInstance(typeof(AvatarManager),
                BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public, null, new object[] { store, dna, providers }, null)!;

            _previousBootDna = Boot.OASISDNA;
            _previousManagerDna = OASISDNAManager.OASISDNA;
            _previousManager = _managerField.GetValue(null);
            _managerField.SetValue(null, _manager);
            Boot.OASISDNA = dna;
            OASISDNAManager.OASISDNA = dna;

            _avatar = new CoreAvatar
            {
                Id = Guid.NewGuid(),
                Username = "oidc-e2e-" + Guid.NewGuid().ToString("N")[..8],
                FirstName = "Ada",
                LastName = "Flow",
                Email = $"oidc-e2e-{Guid.NewGuid():N}@example.invalid",
                IsActive = true,
                Verified = DateTime.UtcNow,
                Password = BCrypt.Net.BCrypt.HashPassword("a-long-test-password"),
                AvatarType = new EnumValue<AvatarType>(AvatarType.User),
            };
            (await store.SaveAvatarAsync(_avatar)).IsError.Should().BeFalse();

            _host = await new HostBuilder()
                .ConfigureWebHost(web => web
                    .UseTestServer()
                    .ConfigureServices(services => services
                        .AddCors(options => OidcHubOrigins.AddPolicy(options, dna.OASIS.Security.Oidc.HubOrigins))
                        .AddControllers().ConfigureApplicationPartManager(manager =>
                    {
                        manager.ApplicationParts.Clear();
                        manager.ApplicationParts.Add(new AssemblyPart(typeof(OidcController).Assembly));
                        foreach (var provider in manager.FeatureProviders.OfType<ControllerFeatureProvider>().ToList())
                            manager.FeatureProviders.Remove(provider);
                        manager.FeatureProviders.Add(new OnlyOidcController());
                    }))
                    .Configure(app =>
                    {
                        // The production order: routing, then the policy the endpoint names (the hub's, on authorize), then the bearer check.
                        app.UseRouting();
                        app.UseCors();
                        app.UseMiddleware<JwtMiddleware>();
                        app.UseEndpoints(endpoints => endpoints.MapControllers());
                    }))
                .StartAsync();
            _client = _host.GetTestClient();
        }

        public async Task DisposeAsync()
        {
            _client?.Dispose();
            if (_host != null)
            {
                await _host.StopAsync();
                _host.Dispose();
            }
            _managerField.SetValue(null, _previousManager);
            Boot.OASISDNA = _previousBootDna!;
            OASISDNAManager.OASISDNA = _previousManagerDna!;
            try { _folder.Delete(true); } catch (IOException) { /* a store handle may still be open */ }
        }

        private async Task<JsonElement> Json(HttpResponseMessage response, HttpStatusCode expected)
        {
            var text = await response.Content.ReadAsStringAsync();
            response.StatusCode.Should().Be(expected, text);
            return JsonDocument.Parse(text).RootElement.Clone();
        }

        private Task<HttpResponseMessage> PostToken(params (string, string)[] fields)
        {
            var form = fields.ToDictionary(f => f.Item1, f => f.Item2);
            form["client_id"] = ClientId;
            form["client_secret"] = ClientSecret;
            return _client.PostAsync("/oauth/token", new FormUrlEncodedContent(form));
        }

        private async Task<JsonElement> UserInfo(string accessToken)
        {
            using var request = new HttpRequestMessage(HttpMethod.Get, "/oauth/userinfo");
            request.Headers.TryAddWithoutValidation("Authorization", "Bearer " + accessToken);
            return await Json(await _client.SendAsync(request), HttpStatusCode.OK);
        }

        [Fact]
        public async Task A_client_signs_an_avatar_in_verifies_the_ID_token_with_the_published_keys_and_reads_userinfo()
        {
            // 1. Discovery: the configured issuer, the key set and the algorithms.
            var discovery = await Json(await _client.GetAsync("/.well-known/openid-configuration"), HttpStatusCode.OK);
            discovery.GetProperty("issuer").GetString().Should().Be(Issuer);
            discovery.GetProperty("jwks_uri").GetString().Should().Be(Issuer + "/oauth/jwks");
            discovery.GetProperty("id_token_signing_alg_values_supported").EnumerateArray().Select(a => a.GetString()).Should().Equal("RS256");
            discovery.GetProperty("code_challenge_methods_supported").EnumerateArray().Select(a => a.GetString()).Should().Equal("S256");

            // 2. The avatar's own WEB4 session (signed in to OASIS) authorises a code for the client.
            var session = await _manager.IssueSessionAsync(_avatar.Id, "203.0.113.9");
            session.IsError.Should().BeFalse(session.Message);
            var authorize = QueryHelpers.AddQueryString("/oauth/authorize", new Dictionary<string, string?>
            {
                ["response_type"] = "code", ["client_id"] = ClientId, ["redirect_uri"] = RedirectUri, ["scope"] = "openid profile email",
                ["state"] = "e2e-state", ["nonce"] = "e2e-nonce-1", ["code_challenge"] = Challenge, ["code_challenge_method"] = "S256",
            });
            using var authorizeRequest = new HttpRequestMessage(HttpMethod.Get, authorize);
            authorizeRequest.Headers.TryAddWithoutValidation("Authorization", "Bearer " + session.Result.JwtToken);
            authorizeRequest.Headers.TryAddWithoutValidation("Origin", HubOrigin);
            var redirect = await _client.SendAsync(authorizeRequest);
            redirect.StatusCode.Should().Be(HttpStatusCode.Redirect, await redirect.Content.ReadAsStringAsync());
            redirect.Headers.GetValues("Access-Control-Allow-Origin").Should().Equal(HubOrigin);
            redirect.Headers.Location!.ToString().Should().StartWith(RedirectUri + "?");
            var query = QueryHelpers.ParseQuery(redirect.Headers.Location!.Query);
            query["state"].ToString().Should().Be("e2e-state");
            var code = query["code"].ToString();
            code.Should().NotBeNullOrEmpty();

            // 3. The client exchanges the code with its secret and PKCE verifier.
            var tokens = await Json(await PostToken(("grant_type", "authorization_code"), ("code", code), ("redirect_uri", RedirectUri), ("code_verifier", Verifier)), HttpStatusCode.OK);
            tokens.GetProperty("token_type").GetString().Should().Be("Bearer");
            tokens.GetProperty("scope").GetString().Should().Be("openid profile email");
            var idToken = tokens.GetProperty("id_token").GetString()!;
            var accessToken = tokens.GetProperty("access_token").GetString()!;
            var refreshToken = tokens.GetProperty("refresh_token").GetString()!;

            // 4. The ID token verifies with the published keys only, RS256, for this issuer and client, with the nonce sent.
            var jwksText = await (await _client.GetAsync("/oauth/jwks")).Content.ReadAsStringAsync();
            var keySet = new JsonWebKeySet(jwksText);
            keySet.Keys.Should().ContainSingle().Which.Kid.Should().Be("e2e-key");
            keySet.Keys[0].HasPrivateKey.Should().BeFalse();
            var validated = await new JsonWebTokenHandler().ValidateTokenAsync(idToken, new TokenValidationParameters
            {
                ValidIssuer = Issuer, ValidAudience = ClientId, IssuerSigningKeys = keySet.GetSigningKeys(),
                ValidAlgorithms = new[] { SecurityAlgorithms.RsaSha256 }, RequireSignedTokens = true, ClockSkew = TimeSpan.Zero,
            });
            validated.IsValid.Should().BeTrue(validated.Exception?.Message);
            var id = (JsonWebToken)validated.SecurityToken;
            id.Kid.Should().Be("e2e-key");
            id.Subject.Should().Be(_avatar.Id.ToString());
            id.GetClaim("azp").Value.Should().Be(ClientId);
            id.GetClaim("nonce").Value.Should().Be("e2e-nonce-1");
            long.Parse(id.GetClaim("auth_time").Value).Should().BeGreaterThan(0);

            // 5. userinfo answers the access token with the claims of the granted scopes.
            var user = await UserInfo(accessToken);
            user.GetProperty("sub").GetString().Should().Be(_avatar.Id.ToString());
            user.GetProperty("email").GetString().Should().Be(_avatar.Email);
            user.TryGetProperty("name", out _).Should().BeTrue();

            // 6. The refresh grant gives a new access token that userinfo answers too; no new ID token is needed for it.
            var refreshed = await Json(await PostToken(("grant_type", "refresh_token"), ("refresh_token", refreshToken)), HttpStatusCode.OK);
            var renewed = refreshed.GetProperty("access_token").GetString()!;
            renewed.Should().NotBe(accessToken);
            (await UserInfo(renewed)).GetProperty("sub").GetString().Should().Be(_avatar.Id.ToString());
        }

        private sealed class OnlyOidcController : ControllerFeatureProvider
        {
            protected override bool IsController(TypeInfo typeInfo) => typeInfo.AsType() == typeof(OidcController);
        }
    }
}
