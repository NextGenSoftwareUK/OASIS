using System;
using System.Collections.Generic;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using NextGenSoftware.OASIS.API.DNA;

namespace NextGenSoftware.OASIS.API.ONODE.WebAPI.Services.Oidc
{
    /// <summary>
    /// The OAuth clients registered in OASIS.Security.Oidc.Clients. A request is only served for a registered client, to a
    /// redirect URI that equals one of that client's registered URIs character for character, and a confidential client is
    /// only authenticated by its secret (compared by its SHA-256, in constant time).
    /// </summary>
    public static class OidcClientRegistry
    {
        /// <summary>The registered client with this id (compared exactly), or null.</summary>
        public static OidcClientSettings Find(OidcSettings settings, string clientId)
        {
            if (settings?.Clients == null || string.IsNullOrEmpty(clientId))
                return null;
            return settings.Clients.FirstOrDefault(c => c != null && string.Equals(c.ClientId, clientId, StringComparison.Ordinal));
        }

        /// <summary>True when the client has a secret (a server-side application); false for a public client, which must use PKCE.</summary>
        public static bool IsConfidential(OidcClientSettings client) => !string.IsNullOrWhiteSpace(client?.ClientSecretSha256);

        /// <summary>Exact, ordinal match against the client's registered redirect URIs. No prefix, substring, case-folding or
        /// URI normalisation: the string the client sends must be one of the strings registered, and a registered URI that
        /// breaks the redirect URI rules (<see cref="IsUsableRedirectUri"/>) is never used.</summary>
        public static bool IsRegisteredRedirectUri(OidcClientSettings client, string redirectUri)
        {
            if (client?.RedirectUris == null || !IsUsableRedirectUri(redirectUri))
                return false;
            return client.RedirectUris.Any(registered => string.Equals(registered, redirectUri, StringComparison.Ordinal));
        }

        /// <summary>True when a URI may be a redirect URI at all: absolute, without a fragment, and https, http on a loopback
        /// host, or a native app's private-use scheme in reverse-domain form (RFC 8252 7.1, for example
        /// com.example.app:/callback). No other scheme (javascript, data, file and the like) is ever redirected to.</summary>
        public static bool IsUsableRedirectUri(string uri)
        {
            // A rooted path parses as an absolute file URI on Linux, so the text itself must start with its scheme.
            if (string.IsNullOrEmpty(uri) || uri.Contains('#') || !Uri.TryCreate(uri, UriKind.Absolute, out var parsed) ||
                parsed.IsFile || parsed.IsUnc || !uri.StartsWith(parsed.Scheme + ":", StringComparison.OrdinalIgnoreCase))
                return false;
            if (parsed.Scheme == Uri.UriSchemeHttps)
                return parsed.Host.Length > 0;
            if (parsed.Scheme == Uri.UriSchemeHttp)
                return parsed.IsLoopback;
            return parsed.Scheme.Contains('.');
        }

        /// <summary>True when the secret presented by a confidential client is the registered one.</summary>
        public static bool SecretMatches(OidcClientSettings client, string presentedSecret)
        {
            if (!IsConfidential(client) || string.IsNullOrEmpty(presentedSecret))
                return false;
            byte[] presented = Encoding.ASCII.GetBytes(Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(presentedSecret))).ToLowerInvariant());
            byte[] registered = Encoding.ASCII.GetBytes(client.ClientSecretSha256.Trim().ToLowerInvariant());
            return CryptographicOperations.FixedTimeEquals(presented, registered);
        }

        /// <summary>The problems with the registered clients (empty when they are usable): a duplicate id, no redirect URI, or a
        /// redirect URI that breaks the rules of <see cref="IsUsableRedirectUri"/>. WEB4 logs them at startup.</summary>
        public static IReadOnlyList<string> Validate(OidcSettings settings)
        {
            var problems = new List<string>();
            var seen = new HashSet<string>(StringComparer.Ordinal);
            foreach (var client in settings?.Clients ?? new List<OidcClientSettings>())
            {
                if (client == null || string.IsNullOrWhiteSpace(client.ClientId)) { problems.Add("A client has no ClientId."); continue; }
                if (!seen.Add(client.ClientId)) problems.Add($"Client '{client.ClientId}' is registered twice.");
                if (client.RedirectUris == null || client.RedirectUris.Count == 0) problems.Add($"Client '{client.ClientId}' has no RedirectUris.");
                foreach (var uri in client.RedirectUris ?? new List<string>())
                {
                    if (!IsUsableRedirectUri(uri))
                        problems.Add($"Client '{client.ClientId}': redirect URI '{uri}' is never used. It must be absolute with no fragment, " +
                            "and https, http on localhost, or a reverse-domain app scheme such as com.example.app:/callback.");
                }
                var scopes = client.AllowedScopes ?? new List<string>();
                if (!scopes.Contains(OidcScopes.OpenId, StringComparer.Ordinal))
                    problems.Add($"Client '{client.ClientId}': AllowedScopes has no openid, so /oauth/userinfo never answers its tokens.");
                foreach (var scope in scopes.Where(s => !OidcScopes.Supported.Contains(s, StringComparer.Ordinal)))
                    problems.Add($"Client '{client.ClientId}': scope '{scope}' in AllowedScopes is not a scope this server knows and is never granted.");
            }
            return problems;
        }
    }
}
