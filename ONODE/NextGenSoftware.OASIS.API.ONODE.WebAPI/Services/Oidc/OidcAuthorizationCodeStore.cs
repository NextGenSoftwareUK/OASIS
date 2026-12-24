using System;
using System.Collections.Concurrent;
using System.Linq;
using System.Security.Cryptography;
using System.Text;

namespace NextGenSoftware.OASIS.API.ONODE.WebAPI.Services.Oidc
{
    /// <summary>What an authorisation code was issued for: the avatar, client and redirect URI, the PKCE challenge, the scope granted
    /// (space-separated), the nonce the client sent, if any, and when the avatar approved the sign-in (the ID token's auth_time).</summary>
    public sealed record OidcAuthorizationGrant(Guid AvatarId, string ClientId, string RedirectUri, string CodeChallenge, DateTime ExpiresUtc,
        string Scope = "", string Nonce = null, DateTime AuthTimeUtc = default, DateTime? SignedInUtc = null);

    /// <summary>
    /// Authorisation codes: random, short-lived, single-use and bound to one avatar, client and redirect URI. Only the SHA-256 of
    /// a code is held, and taking a code removes it in one atomic step, so two exchanges of the same code can never both succeed.
    /// The store lives in this process; a deployment with several WEB4 instances must send /oauth/authorize and /oauth/token for
    /// one sign-in to the same instance (the codes live for seconds).
    /// </summary>
    public sealed class OidcAuthorizationCodeStore
    {
        private readonly ConcurrentDictionary<string, OidcAuthorizationGrant> _grants = new(StringComparer.Ordinal);
        private readonly Func<DateTime> _clock;

        public OidcAuthorizationCodeStore(Func<DateTime> clock = null) => _clock = clock ?? (() => DateTime.UtcNow);

        /// <summary>The store the controller uses.</summary>
        public static OidcAuthorizationCodeStore Shared { get; } = new OidcAuthorizationCodeStore();

        public int Count => _grants.Count;

        public string Issue(Guid avatarId, string clientId, string redirectUri, string codeChallenge, int lifetimeSeconds,
            string scope = "", string nonce = null, DateTime? signedInUtc = null)
        {
            if (lifetimeSeconds <= 0) lifetimeSeconds = 60;
            Prune();
            string code = Base64Url(RandomNumberGenerator.GetBytes(32));
            var now = _clock();
            _grants[Hash(code)] = new OidcAuthorizationGrant(avatarId, clientId, redirectUri, codeChallenge ?? "", now.AddSeconds(lifetimeSeconds),
                scope ?? "", nonce, signedInUtc ?? now, signedInUtc);
            return code;
        }

        /// <summary>Removes and returns the grant for this code; null when the code is unknown, already used or expired.</summary>
        public OidcAuthorizationGrant TryTake(string code)
        {
            if (string.IsNullOrEmpty(code) || code.Length > 256)
                return null;
            if (!_grants.TryRemove(Hash(code), out var grant))
                return null;
            return grant.ExpiresUtc > _clock() ? grant : null;
        }

        /// <summary>True when the code is known and unexpired, without using it.</summary>
        public bool Exists(string code) =>
            !string.IsNullOrEmpty(code) && _grants.TryGetValue(Hash(code), out var grant) && grant.ExpiresUtc > _clock();

        private void Prune()
        {
            var now = _clock();
            foreach (var key in _grants.Where(pair => pair.Value.ExpiresUtc <= now).Select(pair => pair.Key).ToList())
                _grants.TryRemove(key, out _);
        }

        private static string Hash(string code) => Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(code)));

        private static string Base64Url(byte[] bytes) => Convert.ToBase64String(bytes).TrimEnd('=').Replace('+', '-').Replace('/', '_');

        /// <summary>True for an S256 PKCE challenge: the base64url form (no padding) of a SHA-256 hash, 43 characters.</summary>
        public static bool IsChallenge(string codeChallenge)
            => codeChallenge != null && codeChallenge.Length == 43 && codeChallenge.All(c => char.IsAsciiLetterOrDigit(c) || c is '-' or '_');

        /// <summary>True when the PKCE verifier hashes (S256) to the challenge stored with the code.</summary>
        public static bool VerifierMatches(string codeChallenge, string codeVerifier)
        {
            if (string.IsNullOrEmpty(codeChallenge) || string.IsNullOrEmpty(codeVerifier) ||
                codeVerifier.Length < 43 || codeVerifier.Length > 128 ||
                !codeVerifier.All(c => char.IsAsciiLetterOrDigit(c) || c is '-' or '.' or '_' or '~'))
                return false;
            byte[] computed = Encoding.ASCII.GetBytes(Base64Url(SHA256.HashData(Encoding.ASCII.GetBytes(codeVerifier))));
            return CryptographicOperations.FixedTimeEquals(computed, Encoding.ASCII.GetBytes(codeChallenge));
        }
    }
}
