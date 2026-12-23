using System;
using System.Collections.Generic;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using Microsoft.IdentityModel.Tokens;
using NextGenSoftware.OASIS.API.DNA;

namespace NextGenSoftware.OASIS.API.ONODE.WebAPI.Services.Oidc
{
    /// <summary>One RSA key from OASIS.Security.Oidc.SigningKeys, read and checked.</summary>
    public sealed class OidcSigningKey
    {
        internal OidcSigningKey(string kid, RSA rsa, DateTime? notBefore, DateTime? retireAfter)
        {
            Kid = kid;
            NotBefore = notBefore;
            RetireAfter = retireAfter;
            var publicParameters = rsa.ExportParameters(false);
            Modulus = publicParameters.Modulus;
            Exponent = publicParameters.Exponent;
            SigningCredentials = new SigningCredentials(new RsaSecurityKey(rsa) { KeyId = kid }, SecurityAlgorithms.RsaSha256);
            PublicKey = new RsaSecurityKey(publicParameters) { KeyId = kid };
        }

        public string Kid { get; }
        public DateTime? NotBefore { get; }
        public DateTime? RetireAfter { get; }

        /// <summary>Signs with this key (RS256, kid in the header).</summary>
        public SigningCredentials SigningCredentials { get; }

        /// <summary>The public part only: what token validation uses.</summary>
        public RsaSecurityKey PublicKey { get; }

        internal byte[] Modulus { get; }
        internal byte[] Exponent { get; }

        /// <summary>True once the key is past RetireAfter: it is neither published nor accepted.</summary>
        public bool IsRetired(DateTime utcNow) => RetireAfter.HasValue && utcNow >= RetireAfter.Value;

        /// <summary>True when the key may sign now: NotBefore has passed and it is not retired.</summary>
        public bool CanSign(DateTime utcNow) => (!NotBefore.HasValue || NotBefore.Value <= utcNow) && !IsRetired(utcNow);
    }

    /// <summary>
    /// The RS256 keys that sign ID tokens and OAuth access tokens (OASIS.Security.Oidc.SigningKeys). There is no generated key and
    /// no fallback to the shared secret: an enabled instance with no usable key, or with no issuer, answers a configuration error
    /// on every OAuth endpoint. The newest key whose NotBefore has passed signs; every key not yet retired is published at
    /// /oauth/jwks (public parts only) and accepted when it verifies a token, so keys can be rotated without a gap.
    /// </summary>
    public static class OidcSigningKeys
    {
        public const int MinimumKeySizeBits = 2048;
        public const string Algorithm = SecurityAlgorithms.RsaSha256;

        private static readonly object Gate = new();
        private static string _cachedFingerprint;
        private static (IReadOnlyList<OidcSigningKey> Keys, IReadOnlyList<string> Problems) _cached;

        /// <summary>The usable keys and a description of every entry that is not usable (never the key material).</summary>
        public static (IReadOnlyList<OidcSigningKey> Keys, IReadOnlyList<string> Problems) Load(OidcSettings settings)
        {
            var entries = settings?.SigningKeys ?? new List<OidcSigningKeySettings>();
            var fingerprint = Fingerprint(entries);
            lock (Gate)
            {
                if (fingerprint == _cachedFingerprint)
                    return _cached;
            }

            var keys = new List<OidcSigningKey>();
            var problems = new List<string>();
            var seen = new HashSet<string>(StringComparer.Ordinal);
            for (var i = 0; i < entries.Count; i++)
            {
                var entry = entries[i];
                var name = string.IsNullOrWhiteSpace(entry?.Kid) ? $"SigningKeys[{i}]" : $"signing key '{entry.Kid}'";
                if (entry == null || string.IsNullOrWhiteSpace(entry.Kid)) { problems.Add($"{name} has no Kid."); continue; }
                if (!seen.Add(entry.Kid)) { problems.Add($"{name} is listed twice."); continue; }
                if (string.IsNullOrWhiteSpace(entry.PrivateKeyPem)) { problems.Add($"{name} has no PrivateKeyPem."); continue; }
                if (entry.NotBefore.HasValue && entry.RetireAfter.HasValue && entry.RetireAfter.Value <= entry.NotBefore.Value)
                { problems.Add($"{name} retires before it may sign (RetireAfter is not after NotBefore)."); continue; }

                var rsa = RSA.Create();
                try
                {
                    rsa.ImportFromPem(entry.PrivateKeyPem);
                    // A PEM holding only a public key imports too; it cannot sign.
                    rsa.ExportParameters(true);
                }
                catch (Exception ex) when (ex is ArgumentException or CryptographicException)
                {
                    rsa.Dispose();
                    problems.Add($"{name}: PrivateKeyPem is not an RSA private key in PEM form.");
                    continue;
                }
                if (rsa.KeySize < MinimumKeySizeBits)
                {
                    problems.Add($"{name} is {rsa.KeySize} bits; at least {MinimumKeySizeBits} are needed.");
                    rsa.Dispose();
                    continue;
                }
                keys.Add(new OidcSigningKey(entry.Kid, rsa, ToUtc(entry.NotBefore), ToUtc(entry.RetireAfter)));
            }

            var loaded = ((IReadOnlyList<OidcSigningKey>)keys, (IReadOnlyList<string>)problems);
            lock (Gate)
            {
                _cachedFingerprint = fingerprint;
                _cached = loaded;
            }
            return loaded;
        }

        /// <summary>The key that signs now: of the keys whose NotBefore has passed, the newest. Null when there is none.</summary>
        public static OidcSigningKey Signer(OidcSettings settings, DateTime utcNow)
            => Load(settings).Keys.Where(k => k.CanSign(utcNow)).OrderByDescending(k => k.NotBefore ?? DateTime.MinValue).FirstOrDefault();

        /// <summary>The keys published and accepted now: every usable key that is not retired, including one whose NotBefore is
        /// still ahead (published early so clients have it before it signs).</summary>
        public static IReadOnlyList<OidcSigningKey> Published(OidcSettings settings, DateTime utcNow)
            => Load(settings).Keys.Where(k => !k.IsRetired(utcNow)).ToList();

        /// <summary>The key set document (RFC 7517): for each published key only kty, use, alg, kid, n and e.</summary>
        public static object KeySet(OidcSettings settings, DateTime utcNow) => new
        {
            keys = Published(settings, utcNow).Select(k => new
            {
                kty = "RSA",
                use = "sig",
                alg = Algorithm,
                kid = k.Kid,
                n = Base64UrlEncoder.Encode(k.Modulus),
                e = Base64UrlEncoder.Encode(k.Exponent),
            }).ToArray()
        };

        /// <summary>
        /// Why an enabled instance cannot serve OAuth now, or null when it can: the issuer must be configured (an absolute https URL,
        /// or http on a loopback host, with no query or fragment; it is never taken from the request) and a key must be able to sign.
        /// </summary>
        public static string ConfigurationError(OidcSettings settings, DateTime utcNow)
        {
            var issuerProblem = OidcIssuer.Problem(settings?.Issuer);
            if (issuerProblem != null)
                return issuerProblem;
            if (Signer(settings, utcNow) == null)
            {
                var problems = Load(settings).Problems;
                return "OASIS.Security.Oidc.SigningKeys has no RSA key that can sign now (at least " + MinimumKeySizeBits + " bits, NotBefore passed, not retired)." +
                       (problems.Count > 0 ? " " + string.Join(" ", problems) : "");
            }
            return null;
        }

        private static DateTime? ToUtc(DateTime? value)
            => value.HasValue ? (value.Value.Kind == DateTimeKind.Unspecified ? DateTime.SpecifyKind(value.Value, DateTimeKind.Utc) : value.Value.ToUniversalTime()) : null;

        /// <summary>A hash of the settings, so a changed list is read again; the key material itself is not kept in it.</summary>
        private static string Fingerprint(IReadOnlyList<OidcSigningKeySettings> entries)
        {
            var text = new StringBuilder();
            foreach (var entry in entries)
                text.Append(entry?.Kid).Append('\n').Append(entry?.PrivateKeyPem).Append('\n')
                    .Append(entry?.NotBefore?.ToString("O")).Append('\n').Append(entry?.RetireAfter?.ToString("O")).Append('\u0001');
            return Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(text.ToString())));
        }
    }

    /// <summary>The issuer of this instance: OASIS.Security.Oidc.Issuer only, never the request's Host (which the client or a proxy
    /// sets, X-Forwarded-Host included).</summary>
    public static class OidcIssuer
    {
        /// <summary>The configured issuer without a trailing slash, or null when it is not usable.</summary>
        public static string Resolve(OidcSettings settings)
            => Problem(settings?.Issuer) == null ? settings.Issuer.Trim().TrimEnd('/') : null;

        /// <summary>Why the issuer is not usable, or null.</summary>
        public static string Problem(string issuer)
        {
            if (string.IsNullOrWhiteSpace(issuer))
                return "OASIS.Security.Oidc.Issuer is empty. Set it to this instance's public URL (for example https://api.web4.oasisomniverse.one); it is never taken from the request.";
            if (!Uri.TryCreate(issuer.Trim(), UriKind.Absolute, out var uri) || !string.IsNullOrEmpty(uri.Query) || !string.IsNullOrEmpty(uri.Fragment) ||
                !string.IsNullOrEmpty(uri.UserInfo) || !(uri.Scheme == Uri.UriSchemeHttps || (uri.Scheme == Uri.UriSchemeHttp && uri.IsLoopback)))
                return "OASIS.Security.Oidc.Issuer must be an absolute https URL (http only on a loopback host) with no query or fragment.";
            return null;
        }
    }
}
