#if NETSTANDARD2_1 || PORTABLE_INTEROP_TEST
using System;
using System.Security.Cryptography;
using Org.BouncyCastle.Asn1.Sec;
using Org.BouncyCastle.Crypto;
using Org.BouncyCastle.Crypto.Digests;
using Org.BouncyCastle.Crypto.Generators;
using Org.BouncyCastle.Crypto.Parameters;
using Org.BouncyCastle.Crypto.Signers;
using Org.BouncyCastle.Pkcs;
using Org.BouncyCastle.Security;
using Org.BouncyCastle.X509;

namespace NextGenSoftware.OASIS.Edge.NearbySync
{
    // Unity Mono lacks the platform ECDsa implementation. Keep the existing
    // P-256 SPKI, PKCS#8 and fixed-width IEEE P1363 wire formats.
    internal sealed class PortableSigningKey : IDisposable
    {
        private ECPrivateKeyParameters _private;
        private ECPublicKeyParameters _public;

        private PortableSigningKey(ECPublicKeyParameters key, ECPrivateKeyParameters secret = null)
        {
            if (key == null || !SecObjectIdentifiers.SecP256r1.Equals(key.PublicKeyParamSet))
                throw new CryptographicException("Expected a named P-256 key.");
            _public = key;
            _private = secret;
        }

        internal static PortableSigningKey Private(byte[] encoded)
        {
            if (encoded == null)
            {
                var generator = new ECKeyPairGenerator();
                generator.Init(new ECKeyGenerationParameters(SecObjectIdentifiers.SecP256r1, new SecureRandom()));
                var pair = generator.GenerateKeyPair();
                return new PortableSigningKey((ECPublicKeyParameters)pair.Public, (ECPrivateKeyParameters)pair.Private);
            }
            var secret = PrivateKeyFactory.CreateKey(encoded) as ECPrivateKeyParameters;
            if (secret == null || !SecObjectIdentifiers.SecP256r1.Equals(secret.PublicKeyParamSet))
                throw new CryptographicException("Expected a named P-256 key.");
            var point = secret.Parameters.G.Multiply(secret.D).Normalize();
            return new PortableSigningKey(new ECPublicKeyParameters("EC", point, secret.PublicKeyParamSet), secret);
        }

        internal static PortableSigningKey Public(byte[] encoded) =>
            new PortableSigningKey(PublicKeyFactory.CreateKey(encoded) as ECPublicKeyParameters);

        internal byte[] ExportSubjectPublicKeyInfo() =>
            SubjectPublicKeyInfoFactory.CreateSubjectPublicKeyInfo(_public).GetDerEncoded();

        internal byte[] ExportPkcs8PrivateKey() =>
            PrivateKeyInfoFactory.CreatePrivateKeyInfo(_private).GetDerEncoded();

        private ISigner Prepare(byte[] data, HashAlgorithmName algorithm, bool sign)
        {
            if (_public == null) throw new ObjectDisposedException(nameof(PortableSigningKey));
            if (algorithm != HashAlgorithmName.SHA256) throw new CryptographicException();
            var signer = new DsaDigestSigner(new ECDsaSigner(), new Sha256Digest(), PlainDsaEncoding.Instance);
            signer.Init(sign, sign ? (ICipherParameters)_private : _public);
            signer.BlockUpdate(data, 0, data.Length);
            return signer;
        }

        internal byte[] SignData(byte[] data, HashAlgorithmName algorithm) =>
            Prepare(data, algorithm, true).GenerateSignature();

        internal bool VerifyData(byte[] data, byte[] signature, HashAlgorithmName algorithm) =>
            signature != null && signature.Length == 64 && Prepare(data, algorithm, false).VerifySignature(signature);

        public void Dispose()
        {
            _private = null;
            _public = null;
        }
    }
}
#endif
