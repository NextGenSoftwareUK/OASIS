using System;
using System.Collections.Generic;
using System.Linq;
using NextGenSoftware.OASIS.API.DNA;

namespace NextGenSoftware.OASIS.API.ONODE.WebAPI.Services.Oidc
{
    /// <summary>
    /// The scopes OASIS grants (RFC 6749 3.3). A client is granted the scopes it asks for that its registration allows
    /// (OASIS.Security.Oidc.Clients[].AllowedScopes); an unknown scope is refused. Only <see cref="FullAccess"/> gives the client the
    /// avatar's full WEB4 session token; every other grant gets an access token that only /oauth/userinfo accepts.
    /// </summary>
    public static class OidcScopes
    {
        public const string OpenId = "openid";
        public const string Profile = "profile";
        public const string Email = "email";
        public const string HerzId = "herzid";

        /// <summary>Full access to the WEB4 API as the avatar (wallets included): the access token is the avatar's WEB4 session token.</summary>
        public const string FullAccess = "oasis_api";

        /// <summary>Every scope this server knows, in the order the discovery document lists them.</summary>
        public static readonly IReadOnlyList<string> Supported = new[] { OpenId, Profile, Email, HerzId, FullAccess };

        /// <summary>The scope tokens of a scope string (space-separated, case-sensitive), without duplicates, in the order given.
        /// Null when a token breaks the RFC 6749 3.3 character rules.</summary>
        public static IReadOnlyList<string> Parse(string scope)
        {
            var tokens = new List<string>();
            foreach (var token in (scope ?? "").Split(' ', StringSplitOptions.RemoveEmptyEntries))
            {
                if (!token.All(c => c == 0x21 || (c >= 0x23 && c <= 0x5B) || (c >= 0x5D && c <= 0x7E)))
                    return null;
                if (!tokens.Contains(token, StringComparer.Ordinal))
                    tokens.Add(token);
            }
            return tokens;
        }

        /// <summary>The scopes a client may be granted: its AllowedScopes that this server supports.</summary>
        public static IReadOnlyList<string> Allowed(OidcClientSettings client)
            => (client?.AllowedScopes ?? new List<string>()).Where(s => Supported.Contains(s, StringComparer.Ordinal)).Distinct(StringComparer.Ordinal).ToList();

        /// <summary>
        /// The scope granted for a request: the requested scopes the client is allowed, in the order requested. The error is an
        /// RFC 6749 4.1.2.1 code with a description: invalid_scope when the scope is missing or malformed, names a scope this
        /// server does not know, or leaves nothing the client is allowed.
        /// </summary>
        public static (IReadOnlyList<string> Granted, string Error, string Description) Grant(OidcClientSettings client, string requested)
        {
            var tokens = Parse(requested);
            if (tokens == null)
                return (null, "invalid_scope", "scope is malformed.");
            if (tokens.Count == 0)
                return (null, "invalid_scope", "scope is required, for example scope=openid.");
            var unknown = tokens.FirstOrDefault(t => !Supported.Contains(t, StringComparer.Ordinal));
            if (unknown != null)
                return (null, "invalid_scope", $"The scope '{unknown}' is not supported. Supported: {string.Join(" ", Supported)}.");
            var allowed = Allowed(client);
            var granted = tokens.Where(t => allowed.Contains(t, StringComparer.Ordinal)).ToList();
            if (granted.Count == 0)
                return (null, "invalid_scope", "None of the requested scopes is allowed for this client.");
            return (granted, null, null);
        }

        /// <summary>The granted scopes as a scope string.</summary>
        public static string Join(IEnumerable<string> scopes) => string.Join(" ", scopes ?? Enumerable.Empty<string>());

        /// <summary>True when the scope string holds the scope.</summary>
        public static bool Has(string scope, string wanted) => (Parse(scope) ?? new List<string>()).Contains(wanted, StringComparer.Ordinal);

        /// <summary>The scopes of <paramref name="scope"/> the client is still allowed now (its registration may have changed since
        /// the grant).</summary>
        public static IReadOnlyList<string> StillAllowed(OidcClientSettings client, string scope)
        {
            var allowed = Allowed(client);
            return (Parse(scope) ?? new List<string>()).Where(s => allowed.Contains(s, StringComparer.Ordinal)).ToList();
        }
    }
}
