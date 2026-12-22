using System;
using System.Collections.Generic;
using System.Security.Claims;
using System.Security.Cryptography;
using System.Text;
using System.Threading.Tasks;
using Microsoft.IdentityModel.JsonWebTokens;
using Microsoft.IdentityModel.Tokens;

namespace NextGenSoftware.OASIS.API.ONODE.WebAPI.Services.Oidc
{
    /// <summary>
    /// The access token a client gets from /oauth/token when its grant does not include the full-access scope
    /// (<see cref="OidcScopes.FullAccess"/>): a JWT of type at+jwt that only /oauth/userinfo accepts. It is not a WEB4 session
    /// token, so the bearer middleware (which accepts only those) refuses it on every other route. It names the avatar, the
    /// client, the granted scope and the WEB4 session it belongs to, so revoking that session ends it.
    /// </summary>
    public static class OidcAccessTokens
    {
        public const string TokenType = "at+jwt";
        public const string ClientIdClaim = "client_id";
        public const string ScopeClaim = "scope";

        private static readonly byte[] Purpose = Encoding.ASCII.GetBytes("OASIS OIDC access token v1");

        public static string Issue(string issuer, Guid avatarId, string clientId, string scope, string sessionId, string sessionProvider,
            DateTime expiresUtc, string secretKey)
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
                SigningCredentials = new SigningCredentials(Key(secretKey), SecurityAlgorithms.HmacSha256),
            });
        }

        /// <summary>The claims of a userinfo access token this server issued for <paramref name="issuer"/>, or an exception: the
        /// signature, type, issuer, audience and lifetime are all checked.</summary>
        public static async Task<ClaimsIdentity> ValidateAsync(string token, string issuer, string secretKey)
        {
            var result = await new JsonWebTokenHandler().ValidateTokenAsync(token, new TokenValidationParameters
            {
                ValidateIssuerSigningKey = true, RequireSignedTokens = true, IssuerSigningKey = Key(secretKey),
                ValidAlgorithms = new[] { SecurityAlgorithms.HmacSha256 }, ValidTypes = new[] { TokenType },
                ValidateIssuer = true, ValidIssuer = issuer, ValidateAudience = true, ValidAudience = issuer,
                ValidateLifetime = true, RequireExpirationTime = true, ClockSkew = TimeSpan.Zero,
            });
            if (!result.IsValid)
                throw result.Exception as SecurityTokenException ?? new SecurityTokenValidationException("The access token is not valid.", result.Exception);
            return result.ClaimsIdentity;
        }

        private static SymmetricSecurityKey Key(string secretKey)
        {
            if (string.IsNullOrWhiteSpace(secretKey))
                throw new InvalidOperationException("OASIS.Security.SecretKey is not configured.");
            return new SymmetricSecurityKey(HKDF.DeriveKey(HashAlgorithmName.SHA256, Encoding.UTF8.GetBytes(secretKey), 32, null, Purpose));
        }
    }
}
