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
        /// URI normalisation: the string the client sends must be one of the strings registered.</summary>
        public static bool IsRegisteredRedirectUri(OidcClientSettings client, string redirectUri)
        {
            if (client?.RedirectUris == null || string.IsNullOrEmpty(redirectUri))
                return false;
            return client.RedirectUris.Any(registered => string.Equals(registered, redirectUri, StringComparison.Ordinal));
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

        /// <summary>The problems with the registered clients (empty when they are usable): a duplicate id, no redirect URI, a
        /// redirect URI that is not absolute, has a fragment, or uses http anywhere but localhost.</summary>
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
                    if (!Uri.TryCreate(uri, UriKind.Absolute, out var parsed) || parsed.Fragment.Length > 0 || uri.Contains('#'))
                        problems.Add($"Client '{client.ClientId}': redirect URI '{uri}' must be absolute and have no fragment.");
                    else if (parsed.Scheme == Uri.UriSchemeHttp && !parsed.IsLoopback)
                        problems.Add($"Client '{client.ClientId}': redirect URI '{uri}' uses http; only localhost may.");
                }
            }
            return problems;
        }
    }
}
