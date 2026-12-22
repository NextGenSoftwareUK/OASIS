using System;
using System.IdentityModel.Tokens.Jwt;
using System.Security.Cryptography;
using System.Threading.Tasks;
using FluentAssertions;
using Microsoft.IdentityModel.Tokens;
using NextGenSoftware.OASIS.API.DNA;
using NextGenSoftware.OASIS.API.ONODE.WebAPI.Services.ExternalAuth;
using Xunit;

namespace NextGenSoftware.OASIS.API.ONODE.WebAPI.UnitTests
{
    public class ExternalAuthHardeningTests
    {
        private static ExternalProviderSettings Apple(ECDsa key, string client = "com.example.web") => new ExternalProviderSettings
        {
            Enabled = true, ClientId = client, TeamId = "TEAM123456", KeyId = "KEY1234567",
            PrivateKey = Convert.ToBase64String(key.ExportPkcs8PrivateKey())
        };

        [Fact]
        public void The_apple_client_secret_carries_iat_and_is_reused_for_a_minute()
        {
            using var key = ECDsa.Create(ECCurve.NamedCurves.nistP256);
            var s = Apple(key, "com.example.iat");
            var first = ExternalProviderCatalog_AppleCreate(s);
            var jwt = new JwtSecurityTokenHandler().ReadJwtToken(first);
            jwt.Payload.IssuedAt.Should().BeCloseTo(DateTime.UtcNow, TimeSpan.FromMinutes(1));
            jwt.Payload.ContainsKey("iat").Should().BeTrue();
            jwt.Issuer.Should().Be("TEAM123456");
            ExternalProviderCatalog_AppleCreate(s).Should().Be(first);   // cached: not re-signed on every request
        }

        [Fact]
        public void An_apple_key_that_is_not_p256_is_refused()
        {
            using var key = ECDsa.Create(ECCurve.NamedCurves.nistP384);
            var act = () => ExternalProviderCatalog_AppleValidate(Apple(key, "com.example.p384"));
            act.Should().Throw<InvalidOperationException>().WithMessage("*P-256*");
        }

        [Fact]
        public async Task A_failing_jwks_fetch_is_not_retried_on_every_request()
        {
            var now = DateTime.UtcNow; var fetches = 0;
            using var rsa = RSA.Create(2048);
            var token = new JwtSecurityTokenHandler().WriteToken(new JwtSecurityToken("i", "aud", new[] { new System.Security.Claims.Claim("sub", "u") }, DateTime.UtcNow.AddMinutes(-1), DateTime.UtcNow.AddMinutes(5),
                new SigningCredentials(new RsaSecurityKey(rsa) { KeyId = "k1" }, SecurityAlgorithms.RsaSha256)));
            var v = new ExternalIdTokenValidator(url => { fetches++; throw new InvalidOperationException("down"); }, () => now);
            for (var i = 0; i < 5; i++)
                await Assert.ThrowsAnyAsync<Exception>(() => v.ValidateAsync(token, "https://keys/jwks", new[] { "i" }, "aud", "n"));
            fetches.Should().BeLessThanOrEqualTo(1);
        }

        // The catalog's Apple helper is reached through its public surface.
        private static string ExternalProviderCatalog_AppleCreate(ExternalProviderSettings s) => AppleClientSecret.Create(s);
        private static void ExternalProviderCatalog_AppleValidate(ExternalProviderSettings s) => AppleClientSecret.ValidateKey(s);
    }
}
