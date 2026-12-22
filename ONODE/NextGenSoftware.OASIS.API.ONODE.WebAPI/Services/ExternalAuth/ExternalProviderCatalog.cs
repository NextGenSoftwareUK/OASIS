using System;
using System.Collections.Generic;
using NextGenSoftware.OASIS.API.DNA;

namespace NextGenSoftware.OASIS.API.ONODE.WebAPI.Services.ExternalAuth
{
    public enum ExternalProviderKind { Oidc, OAuth2Profile }

    /// <summary>The fixed facts about one external identity provider. Credentials come from the DNA, never from here.</summary>
    public sealed class ExternalProviderDefinition
    {
        public string Name { get; init; }
        public ExternalProviderKind Kind { get; init; }
        public string AuthorizeUrl { get; init; }
        public string TokenUrl { get; init; }
        public string JwksUrl { get; init; }              // OIDC only
        public string[] Issuers { get; init; } = Array.Empty<string>(); // OIDC only; "{tid}" is replaced for Microsoft
        public string Scopes { get; init; }
        public bool UsesPkce { get; init; } = true;
        public bool ClientSecretInBasicAuth { get; init; }  // X
        public string ProfileUrl { get; init; }            // OAuth2Profile only
        public string EmailsUrl { get; init; }             // GitHub
        public Func<ExternalProviderSettings, string> SecretFactory { get; init; } // Apple: signed client secret
    }

    public static class ExternalProviderCatalog
    {
        public static readonly IReadOnlyDictionary<string, ExternalProviderDefinition> All = new Dictionary<string, ExternalProviderDefinition>(StringComparer.OrdinalIgnoreCase)
        {
            ["google"] = new ExternalProviderDefinition { Name = "google", Kind = ExternalProviderKind.Oidc,
                AuthorizeUrl = "https://accounts.google.com/o/oauth2/v2/auth", TokenUrl = "https://oauth2.googleapis.com/token",
                JwksUrl = "https://www.googleapis.com/oauth2/v3/certs", Issuers = new[] { "https://accounts.google.com", "accounts.google.com" },
                Scopes = "openid email profile" },
            ["apple"] = new ExternalProviderDefinition { Name = "apple", Kind = ExternalProviderKind.Oidc,
                AuthorizeUrl = "https://appleid.apple.com/auth/authorize", TokenUrl = "https://appleid.apple.com/auth/token",
                JwksUrl = "https://appleid.apple.com/auth/keys", Issuers = new[] { "https://appleid.apple.com" },
                Scopes = "name email", UsesPkce = false, SecretFactory = AppleClientSecret.Create },
            ["microsoft"] = new ExternalProviderDefinition { Name = "microsoft", Kind = ExternalProviderKind.Oidc,
                AuthorizeUrl = "https://login.microsoftonline.com/{tenant}/oauth2/v2.0/authorize", TokenUrl = "https://login.microsoftonline.com/{tenant}/oauth2/v2.0/token",
                JwksUrl = "https://login.microsoftonline.com/{tenant}/discovery/v2.0/keys", Issuers = new[] { "https://login.microsoftonline.com/{tid}/v2.0" },
                Scopes = "openid email profile" },
            ["facebook"] = new ExternalProviderDefinition { Name = "facebook", Kind = ExternalProviderKind.OAuth2Profile,
                AuthorizeUrl = "https://www.facebook.com/v19.0/dialog/oauth", TokenUrl = "https://graph.facebook.com/v19.0/oauth/access_token",
                ProfileUrl = "https://graph.facebook.com/me?fields=id,name,email", Scopes = "public_profile email", UsesPkce = false },
            ["x"] = new ExternalProviderDefinition { Name = "x", Kind = ExternalProviderKind.OAuth2Profile,
                AuthorizeUrl = "https://twitter.com/i/oauth2/authorize", TokenUrl = "https://api.twitter.com/2/oauth2/token",
                ProfileUrl = "https://api.twitter.com/2/users/me?user.fields=profile_image_url", Scopes = "users.read tweet.read", ClientSecretInBasicAuth = true },
            ["github"] = new ExternalProviderDefinition { Name = "github", Kind = ExternalProviderKind.OAuth2Profile,
                AuthorizeUrl = "https://github.com/login/oauth/authorize", TokenUrl = "https://github.com/login/oauth/access_token",
                ProfileUrl = "https://api.github.com/user", EmailsUrl = "https://api.github.com/user/emails", Scopes = "read:user user:email" },
        };

        public static ExternalProviderSettings SettingsFor(ExternalProvidersSettings s, string name) => name?.ToLowerInvariant() switch
        {
            "google" => s.Google, "apple" => s.Apple, "microsoft" => s.Microsoft, "facebook" => s.Facebook, "x" => s.X, "github" => s.GitHub, _ => null
        };
    }

    /// <summary>Apple wants the client secret as a short-lived ES256 JWT signed with the team's .p8 key.</summary>
    public static class AppleClientSecret
    {
        private static readonly object Gate = new();
        private static (string key, string secret, DateTime madeUtc) _cached;
        public static readonly TimeSpan CacheFor = TimeSpan.FromMinutes(1);

        /// <summary>Signed on demand and reused for a minute (the secret itself is valid for five).</summary>
        public static string Create(ExternalProviderSettings s)
        {
            var fingerprint = string.Join("|", s.TeamId, s.KeyId, s.ClientId, s.PrivateKey);
            lock (Gate)
            {
                if (_cached.secret != null && _cached.key == fingerprint && DateTime.UtcNow - _cached.madeUtc < CacheFor) return _cached.secret;
                var made = Sign(s);
                _cached = (fingerprint, made, DateTime.UtcNow);
                return made;
            }
        }

        /// <summary>Throws when the key is not a P-256 EC private key (used to disable Apple at startup with a clear error).</summary>
        public static void ValidateKey(ExternalProviderSettings s) { var secret = Sign(s); if (string.IsNullOrEmpty(secret)) throw new InvalidOperationException("Apple client secret could not be signed."); }

        private static string Sign(ExternalProviderSettings s)
        {
            using var ecdsa = System.Security.Cryptography.ECDsa.Create();
            var pem = (s.PrivateKey ?? "").Replace("-----BEGIN PRIVATE KEY-----", "").Replace("-----END PRIVATE KEY-----", "").Replace("\\n", "").Replace("\n", "").Replace("\r", "").Trim();
            ecdsa.ImportPkcs8PrivateKey(Convert.FromBase64String(pem), out _);
            if (ecdsa.KeySize != 256) throw new InvalidOperationException("The Apple key must be a P-256 key.");
            var key = new Microsoft.IdentityModel.Tokens.ECDsaSecurityKey(ecdsa) { KeyId = s.KeyId };
            var now = DateTime.UtcNow;
            var token = new System.IdentityModel.Tokens.Jwt.JwtSecurityToken(issuer: s.TeamId, audience: "https://appleid.apple.com",
                claims: new[] { new System.Security.Claims.Claim("sub", s.ClientId), new System.Security.Claims.Claim("iat", Microsoft.IdentityModel.Tokens.EpochTime.GetIntDate(now).ToString(), System.Security.Claims.ClaimValueTypes.Integer64) }, notBefore: now, expires: now.AddMinutes(5),
                signingCredentials: new Microsoft.IdentityModel.Tokens.SigningCredentials(key, Microsoft.IdentityModel.Tokens.SecurityAlgorithms.EcdsaSha256));
            return new System.IdentityModel.Tokens.Jwt.JwtSecurityTokenHandler().WriteToken(token);
        }
    }
}
