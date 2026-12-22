using System;
using System.IdentityModel.Tokens.Jwt;
using System.Net;
using System.Net.Http;
using System.Security.Claims;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Linq;
using System.Threading.Tasks;
using FluentAssertions;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.IdentityModel.Tokens;
using NextGenSoftware.OASIS.API.DNA;
using NextGenSoftware.OASIS.API.ONODE.WebAPI.Services.ExternalAuth;

namespace NextGenSoftware.OASIS.API.ONODE.WebAPI.IntegrationTests.ExternalAuth
{
    /// <summary>
    /// The real client and validator over real HTTP, against an OpenID provider running on loopback (Kestrel) that serves
    /// discovery keys and a token endpoint and signs RS256 id_tokens. Only the provider is local; nothing is faked in the code under test.
    /// </summary>
    public class ExternalProviderLoopbackTests : IAsyncLifetime
    {
        private WebApplication _provider;
        private string _base;
        private readonly RSA _key = RSA.Create(2048);
        private string _nonceToSign = "n1", _audToSign = "client-1";
        private DateTime _expToSign = DateTime.UtcNow.AddMinutes(10);

        public async Task InitializeAsync()
        {
            var builder = WebApplication.CreateBuilder();
            builder.WebHost.UseUrls("http://127.0.0.1:0");
            _provider = builder.Build();
            _provider.MapGet("/jwks", () =>
            {
                var jwk = JsonWebKeyConverter.ConvertFromRSASecurityKey(new RsaSecurityKey(_key.ExportParameters(false)) { KeyId = "loop1" });
                return Results.Json(new { keys = new[] { new { kty = jwk.Kty, kid = "loop1", use = "sig", alg = "RS256", n = jwk.N, e = jwk.E } } });
            });
            _provider.MapPost("/token", (HttpRequest r) =>
            {
                var form = r.ReadFormAsync().Result;
                if (form["code"] != "good-code") return Results.Json(new { error = "invalid_grant" }, statusCode: 400);
                var creds = new SigningCredentials(new RsaSecurityKey(_key) { KeyId = "loop1" }, SecurityAlgorithms.RsaSha256);
                var tok = new JwtSecurityToken(_base, _audToSign, new[] { new Claim("sub", "sub-77"), new Claim("email", "loop@example.com"), new Claim("email_verified", "true"), new Claim("name", "Loop Back"), new Claim("nonce", _nonceToSign) },
                    _expToSign.AddMinutes(-11), _expToSign, creds);
                return Results.Json(new { access_token = "unused", id_token = new JwtSecurityTokenHandler().WriteToken(tok) });
            });
            await _provider.StartAsync();
            _base = _provider.Urls.First().Replace("localhost", "127.0.0.1");
        }
        public async Task DisposeAsync() { await _provider.StopAsync(); await _provider.DisposeAsync(); _key.Dispose(); }

        private ExternalProviderDefinition Definition() => new ExternalProviderDefinition
        {
            Name = "loopback", Kind = ExternalProviderKind.Oidc, AuthorizeUrl = _base + "/authorize", TokenUrl = _base + "/token",
            JwksUrl = _base + "/jwks", Issuers = new[] { _base }, Scopes = "openid email profile"
        };
        private static ExternalAuthFlow Flow() => new ExternalAuthFlow { State = "s", Nonce = "n1", CodeVerifier = "v", ReturnUrl = "https://x/" };
        private static readonly ExternalProviderSettings Settings = new ExternalProviderSettings { Enabled = true, ClientId = "client-1", ClientSecret = "secret" };

        [Fact]
        public async Task A_good_code_gives_a_proven_identity()
        {
            var id = await new ExternalProviderClient().ExchangeAsync(Definition(), Settings, "good-code", "https://api/cb", Flow());
            id.Subject.Should().Be("sub-77"); id.Email.Should().Be("loop@example.com"); id.EmailVerified.Should().BeTrue(); id.Name.Should().Be("Loop Back");
        }
        [Fact]
        public async Task A_bad_code_is_refused() => await Assert.ThrowsAsync<InvalidOperationException>(() => new ExternalProviderClient().ExchangeAsync(Definition(), Settings, "bad", "https://api/cb", Flow()));
        [Fact]
        public async Task A_token_for_another_nonce_is_refused()
        {
            _nonceToSign = "attacker";
            await Assert.ThrowsAnyAsync<SecurityTokenException>(() => new ExternalProviderClient().ExchangeAsync(Definition(), Settings, "good-code", "https://api/cb", Flow()));
        }
        [Fact]
        public async Task A_token_for_another_client_is_refused()
        {
            _audToSign = "someone-else";
            await Assert.ThrowsAnyAsync<SecurityTokenException>(() => new ExternalProviderClient().ExchangeAsync(Definition(), Settings, "good-code", "https://api/cb", Flow()));
        }
        [Fact]
        public async Task An_expired_token_is_refused()
        {
            _expToSign = DateTime.UtcNow.AddMinutes(-20);
            await Assert.ThrowsAnyAsync<SecurityTokenException>(() => new ExternalProviderClient().ExchangeAsync(Definition(), Settings, "good-code", "https://api/cb", Flow()));
        }
    }
}
