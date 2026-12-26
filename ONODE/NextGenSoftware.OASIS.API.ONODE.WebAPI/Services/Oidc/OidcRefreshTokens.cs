using System;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace NextGenSoftware.OASIS.API.ONODE.WebAPI.Services.Oidc
{
    /// <summary>What a refresh token from /oauth/token is bound to: the client it was issued to, the scope the avatar granted it,
    /// and the avatar's WEB4 session refresh credential it rotates.</summary>
    public sealed record OidcRefreshGrant(string ClientId, string Scope, string SessionRefreshToken);

    /// <summary>
    /// The refresh token a client gets from /oauth/token: the grant above, sealed with AES-256-GCM under a key derived from
    /// OASIS.Security.SecretKey. The client cannot read or change it, so the WEB4 session refresh credential inside is never in
    /// its hands (it could otherwise redeem it at the WEB4 refresh route for a full session token), and the client and scope it
    /// was granted travel with it. The session stays the avatar's ordinary WEB4 session: it is rotated on every refresh, and
    /// revoking it ends the refresh token.
    /// </summary>
    public static class OidcRefreshTokens
    {
        private const string Prefix = "oidc-r1.";
        private static readonly byte[] Purpose = Encoding.ASCII.GetBytes("OASIS OIDC refresh token v1");
        private static readonly byte[] AssociatedData = Encoding.ASCII.GetBytes(Prefix);
        private const int NonceSize = 12, TagSize = 16;

        public static string Protect(OidcRefreshGrant grant, string secretKey)
        {
            if (grant == null || string.IsNullOrEmpty(grant.SessionRefreshToken) || string.IsNullOrEmpty(grant.ClientId))
                throw new ArgumentException("A refresh grant needs a client and a session refresh credential.", nameof(grant));
            var plain = JsonSerializer.SerializeToUtf8Bytes(grant);
            var sealedBytes = new byte[NonceSize + plain.Length + TagSize];
            var nonce = sealedBytes.AsSpan(0, NonceSize);
            RandomNumberGenerator.Fill(nonce);
            using (var aes = new AesGcm(Key(secretKey), TagSize))
                aes.Encrypt(nonce, plain, sealedBytes.AsSpan(NonceSize, plain.Length), sealedBytes.AsSpan(NonceSize + plain.Length), AssociatedData);
            CryptographicOperations.ZeroMemory(plain);
            return Prefix + Base64Url(sealedBytes);
        }

        /// <summary>The grant sealed in the token, or null when it was not sealed by this server (or was changed).</summary>
        public static OidcRefreshGrant Unprotect(string token, string secretKey)
        {
            if (string.IsNullOrEmpty(token) || token.Length > 4096 || !token.StartsWith(Prefix, StringComparison.Ordinal) || string.IsNullOrWhiteSpace(secretKey))
                return null;
            byte[] sealedBytes;
            try { sealedBytes = FromBase64Url(token.Substring(Prefix.Length)); }
            catch (FormatException) { return null; }
            if (sealedBytes.Length <= NonceSize + TagSize)
                return null;
            var plain = new byte[sealedBytes.Length - NonceSize - TagSize];
            try
            {
                using var aes = new AesGcm(Key(secretKey), TagSize);
                aes.Decrypt(sealedBytes.AsSpan(0, NonceSize), sealedBytes.AsSpan(NonceSize, plain.Length), sealedBytes.AsSpan(NonceSize + plain.Length), plain, AssociatedData);
                var grant = JsonSerializer.Deserialize<OidcRefreshGrant>(plain);
                return grant == null || string.IsNullOrEmpty(grant.ClientId) || string.IsNullOrEmpty(grant.SessionRefreshToken) ? null : grant;
            }
            catch (CryptographicException) { return null; }
            catch (JsonException) { return null; }
            finally { CryptographicOperations.ZeroMemory(plain); }
        }

        private static byte[] Key(string secretKey)
        {
            if (string.IsNullOrWhiteSpace(secretKey))
                throw new InvalidOperationException("OASIS.Security.SecretKey is not configured.");
            return HKDF.DeriveKey(HashAlgorithmName.SHA256, Encoding.UTF8.GetBytes(secretKey), 32, null, Purpose);
        }

        private static string Base64Url(byte[] bytes) => Convert.ToBase64String(bytes).TrimEnd('=').Replace('+', '-').Replace('/', '_');

        private static byte[] FromBase64Url(string text)
        {
            var s = text.Replace('-', '+').Replace('_', '/');
            return Convert.FromBase64String(s.PadRight(s.Length + (4 - s.Length % 4) % 4, '='));
        }
    }
}
