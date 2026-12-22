using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.IdentityModel.Tokens.Jwt;
using System.Linq;
using System.Net.Http;
using System.Security.Claims;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.IdentityModel.Tokens;

namespace NextGenSoftware.OASIS.API.ONODE.WebAPI.Services.ExternalAuth
{
    /// <summary>
    /// Validates an OIDC ID token against the provider's published keys: signature (RS256 only), issuer, audience, expiry, and the
    /// nonce this server issued. The key set is cached per URL and re-read at most once a minute when a token names an unknown kid.
    /// </summary>
    public sealed class ExternalIdTokenValidator
    {
        private sealed class KeyCache { public JsonWebKeySet Set; public DateTime AttemptedUtc; public readonly SemaphoreSlim Gate = new(1, 1); }
        private readonly ConcurrentDictionary<string, KeyCache> _caches = new();
        private readonly Func<string, Task<string>> _fetch;
        private readonly Func<DateTime> _now;
        public static readonly TimeSpan MinRefresh = TimeSpan.FromMinutes(1);
        public static readonly TimeSpan MaxAge = TimeSpan.FromHours(6);

        public ExternalIdTokenValidator(Func<string, Task<string>> fetchJson = null, Func<DateTime> utcNow = null)
        {
            _fetch = fetchJson ?? DefaultFetch; _now = utcNow ?? (() => DateTime.UtcNow);
        }

        private static readonly HttpClient Http = new HttpClient { Timeout = TimeSpan.FromSeconds(15) };
        private static Task<string> DefaultFetch(string url) => Http.GetStringAsync(url);

        public async Task<ClaimsPrincipal> ValidateAsync(string idToken, string jwksUrl, IEnumerable<string> issuers, string audience, string expectedNonce)
        {
            if (string.IsNullOrWhiteSpace(idToken)) throw new SecurityTokenException("No id_token.");
            var handler = new JwtSecurityTokenHandler { MapInboundClaims = false };
            if (!handler.CanReadToken(idToken)) throw new SecurityTokenException("The id_token is not a JWT.");
            var unverified = handler.ReadJwtToken(idToken);
            if (!string.Equals(unverified.Header.Alg, SecurityAlgorithms.RsaSha256, StringComparison.Ordinal))
                throw new SecurityTokenException("Only RS256 id_tokens are accepted.");
            var kid = unverified.Header.Kid;
            if (string.IsNullOrEmpty(kid)) throw new SecurityTokenException("The id_token has no kid.");

            var key = await FindKeyAsync(jwksUrl, kid).ConfigureAwait(false);
            var issuerList = issuers.ToList();
            if (issuerList.Any(i => i.Contains("{tid}")))
            {   // Microsoft: the issuer carries the token's own tenant id; accept it only for that exact pattern.
                var tid = unverified.Claims.FirstOrDefault(c => c.Type == "tid")?.Value;
                if (string.IsNullOrEmpty(tid) || !Guid.TryParse(tid, out _)) throw new SecurityTokenException("The id_token has no valid tid.");
                issuerList = issuerList.Select(i => i.Replace("{tid}", tid)).ToList();
            }
            var parameters = new TokenValidationParameters
            {
                ValidateIssuerSigningKey = true, IssuerSigningKey = key, RequireSignedTokens = true,
                ValidAlgorithms = new[] { SecurityAlgorithms.RsaSha256 },
                ValidateIssuer = true, ValidIssuers = issuerList,
                ValidateAudience = true, ValidAudience = audience,
                ValidateLifetime = true, RequireExpirationTime = true, ClockSkew = TimeSpan.FromMinutes(2),
                LifetimeValidator = (nb, exp, tok, p) => exp.HasValue && exp.Value > _now() - p.ClockSkew && (!nb.HasValue || nb.Value < _now() + p.ClockSkew),
            };
            var principal = handler.ValidateToken(idToken, parameters, out var validated);
            var jwt = (JwtSecurityToken)validated;
            // azp must match when the token has several audiences (OIDC Core 3.1.3.7).
            if (jwt.Audiences.Count() > 1 && jwt.Claims.FirstOrDefault(c => c.Type == "azp")?.Value != audience)
                throw new SecurityTokenException("The id_token azp does not match this client.");
            var nonce = jwt.Claims.FirstOrDefault(c => c.Type == "nonce")?.Value;
            if (string.IsNullOrEmpty(expectedNonce) || !string.Equals(nonce, expectedNonce, StringComparison.Ordinal))
                throw new SecurityTokenException("The id_token nonce does not match.");
            return principal;
        }

        private async Task<SecurityKey> FindKeyAsync(string jwksUrl, string kid)
        {
            var cache = _caches.GetOrAdd(jwksUrl, _ => new KeyCache());
            // One fetch at a time per URL; the key set and its time are swapped in together, and a failed attempt also counts as a fetch.
            await cache.Gate.WaitAsync().ConfigureAwait(false);
            try
            {
                SecurityKey Find() => cache.Set?.Keys.FirstOrDefault(k => k.Kid == kid && k.Kty == "RSA" && string.IsNullOrEmpty(k.D));
                var found = Find();
                var age = _now() - cache.AttemptedUtc;
                if (found != null && age < MaxAge) return found;
                if (age < MinRefresh && cache.AttemptedUtc != DateTime.MinValue) throw new SecurityTokenException("Unknown signing key.");
                cache.AttemptedUtc = _now();
                var json = await _fetch(jwksUrl).ConfigureAwait(false);
                cache.Set = new JsonWebKeySet(json);
                return Find() ?? throw new SecurityTokenException("Unknown signing key.");
            }
            finally { cache.Gate.Release(); }
        }
    }
}
