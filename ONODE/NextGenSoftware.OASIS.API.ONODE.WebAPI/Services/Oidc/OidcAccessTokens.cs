using System;
using System.Collections.Generic;
using System.Linq;
using System.Security.Claims;
using System.Threading.Tasks;
using Microsoft.IdentityModel.JsonWebTokens;
using Microsoft.IdentityModel.Tokens;

namespace NextGenSoftware.OASIS.API.ONODE.WebAPI.Services.Oidc
{
    /// <summary>
    /// The access token a client gets from /oauth/token when its grant does not include the full-access scope
    /// (<see cref="OidcScopes.FullAccess"/>): a JWT of type at+jwt, signed RS256 with a key from OASIS.Security.Oidc.SigningKeys,
    /// that only /oauth/userinfo accepts. It is not a WEB4 session token, so the bearer middleware (which accepts only those) refuses
    /// it on every other route. It names the avatar, the client, the granted scope and the WEB4 session it belongs to, so revoking
    /// that session ends it.
    /// </summary>
    public static class OidcAccessTokens
    {
        public const string TokenType = "at+jwt";
        public const string ClientIdClaim = "client_id";
        public const string ScopeClaim = "scope";

        public static string Issue(string issuer, Guid avatarId, string clientId, string scope, string sessionId, string sessionProvider,
            DateTime expiresUtc, OidcSigningKey signer)
        {
            var claims = new Dictionary<string, object>
            {
                [JwtRegisteredClaimNames.Sub] = avatarId.ToString("D"),
                [ClientIdClaim] = clientId,
                [JwtRegisteredClaimNames.Azp] = clientId,
                [ScopeClaim] = scope,
                [JwtRegisteredClaimNames.Jti] = Guid.NewGuid().ToString("N"),
            };
            if (!string.IsNullOrEmpty(sessionId)) claims[NextGenSoftware.OASIS.API.Core.Helpers.AvatarSessionIdentity.SessionClaim] = sessionId;
            if (!string.IsNullOrEmpty(sessionProvider)) claims[NextGenSoftware.OASIS.API.Core.Helpers.AvatarSessionIdentity.ProviderClaim] = sessionProvider;
            var now = DateTime.UtcNow;
            return new JsonWebTokenHandler().CreateToken(new SecurityTokenDescriptor
            {
                TokenType = TokenType,
                Issuer = issuer,
                Audience = issuer,
                IssuedAt = now,
                NotBefore = now,
                Expires = expiresUtc,
                Claims = claims,
                SigningCredentials = signer.SigningCredentials,
            });
        }

        /// <summary>The claims of a userinfo access token this server issued for <paramref name="issuer"/>, or an exception. The
        /// token must be RS256, name in its header the kid of a published key (<paramref name="published"/>) and verify with that
        /// key's public part; its type, issuer, audience and lifetime are checked too. alg none, an HMAC algorithm (with any key,
        /// a public key used as a secret included), an unknown kid and a retired key are all refused.</summary>
        public static async Task<ClaimsIdentity> ValidateAsync(string token, string issuer, IReadOnlyList<OidcSigningKey> published)
        {
            var result = await new JsonWebTokenHandler().ValidateTokenAsync(token, new TokenValidationParameters
            {
                ValidateIssuerSigningKey = true,
                RequireSignedTokens = true,
                ValidAlgorithms = new[] { OidcSigningKeys.Algorithm },
                IssuerSigningKeyResolver = (_, _, kid, _) => string.IsNullOrEmpty(kid)
                    ? Array.Empty<SecurityKey>()
                    : published.Where(k => string.Equals(k.Kid, kid, StringComparison.Ordinal)).Select(k => (SecurityKey)k.PublicKey).ToArray(),
                TryAllIssuerSigningKeys = false,
                ValidTypes = new[] { TokenType },
                ValidateIssuer = true, ValidIssuer = issuer,
                ValidateAudience = true, ValidAudience = issuer,
                ValidateLifetime = true, RequireExpirationTime = true, ClockSkew = TimeSpan.Zero,
            });
            if (!result.IsValid)
                throw result.Exception as SecurityTokenException ?? new SecurityTokenValidationException("The access token is not valid.", result.Exception);
            return result.ClaimsIdentity;
        }
    }

    /// <summary>
    /// The ID token (OpenID Connect Core 2) /oauth/token returns for a code granted the openid scope: RS256 with the kid of the
    /// signing key, iss (the configured issuer), sub (the avatar), aud and azp (the client), exp, iat, auth_time (when the avatar
    /// approved the sign-in at /oauth/authorize) and the nonce the client sent there, if any. A client verifies it with the keys
    /// at /oauth/jwks.
    /// </summary>
    public static class OidcIdTokens
    {
        public static string Issue(string issuer, Guid avatarId, string clientId, DateTime authTimeUtc, string nonce, DateTime expiresUtc, OidcSigningKey signer)
        {
            var now = DateTime.UtcNow;
            var claims = new Dictionary<string, object>
            {
                [JwtRegisteredClaimNames.Sub] = avatarId.ToString("D"),
                [JwtRegisteredClaimNames.Azp] = clientId,
                [JwtRegisteredClaimNames.AuthTime] = EpochTime.GetIntDate(authTimeUtc),
            };
            if (!string.IsNullOrEmpty(nonce))
                claims[JwtRegisteredClaimNames.Nonce] = nonce;
            return new JsonWebTokenHandler().CreateToken(new SecurityTokenDescriptor
            {
                TokenType = "JWT",
                Issuer = issuer,
                Audience = clientId,
                IssuedAt = now,
                NotBefore = now,
                Expires = expiresUtc,
                Claims = claims,
                SigningCredentials = signer.SigningCredentials,
            });
        }
    }
}
