extern alias BouncyCastleCryptography;
using System;
using System.Buffers.Binary;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using BouncyCastleCryptography::Org.BouncyCastle.Asn1.Sec;
using BouncyCastleCryptography::Org.BouncyCastle.Math;

namespace NextGenSoftware.OASIS.API.Providers.FlowOASIS
{
    /// <summary>SLIP-0010 hierarchical derivation on NIST P-256, as Flow wallets use for ECDSA_P256 keys.</summary>
    internal static class FlowHdKey
    {
        private const uint Hardened = 0x80000000;
        private static readonly P256 Curve = new();

        /// <summary>Flow's registered BIP-44 coin type is 539: m/44'/539'/0'/0/0.</summary>
        internal static readonly uint[] FlowPath = { 44 | Hardened, 539 | Hardened, Hardened, 0, 0 };

        internal static byte[] Derive(byte[] seed, params uint[] path)
        {
            var material = HMACSHA512.HashData(Encoding.ASCII.GetBytes("Nist256p1 seed"), seed);
            while (!Curve.IsValid(Left(material))) material = HMACSHA512.HashData(Encoding.ASCII.GetBytes("Nist256p1 seed"), material);
            var (key, chain) = (Left(material), material.AsSpan(32).ToArray());
            foreach (var index in path)
            {
                var data = new byte[37];
                if (index >= Hardened) key.CopyTo(data, 1);
                else Curve.CompressedPublicKey(key).CopyTo(data, 0);
                BinaryPrimitives.WriteUInt32BigEndian(data.AsSpan(33), index);
                while (true)
                {
                    material = HMACSHA512.HashData(chain, data);
                    if (Curve.TryAdd(Left(material), key, out var child)) { key = child; chain = material.AsSpan(32).ToArray(); break; }
                    data[0] = 1;
                    material.AsSpan(32).CopyTo(data.AsSpan(1));
                    BinaryPrimitives.WriteUInt32BigEndian(data.AsSpan(33), index);
                }
            }
            return key;
        }

        /// <summary>The 64-byte X||Y public key hex that Flow account creation expects.</summary>
        internal static string PublicKeyHex(byte[] privateKey) =>
            Convert.ToHexString(Curve.PublicKey(privateKey, compressed: false).Skip(1).ToArray()).ToLowerInvariant();

        private static byte[] Left(byte[] material) => material.AsSpan(0, 32).ToArray();

        private sealed class P256
        {
            private readonly BouncyCastleCryptography::Org.BouncyCastle.Asn1.X9.X9ECParameters _p256 = SecNamedCurves.GetByName("secp256r1");

            private static BigInteger Number(byte[] bytes) => new(1, bytes);

            internal bool IsValid(byte[] key) => Number(key).SignValue != 0 && Number(key).CompareTo(_p256.N) < 0;

            internal byte[] PublicKey(byte[] key, bool compressed) => _p256.G.Multiply(Number(key)).Normalize().GetEncoded(compressed);

            internal byte[] CompressedPublicKey(byte[] key) => PublicKey(key, compressed: true);

            internal bool TryAdd(byte[] tweak, byte[] parent, out byte[] child)
            {
                var sum = Number(tweak).Add(Number(parent)).Mod(_p256.N);
                child = null;
                if (Number(tweak).CompareTo(_p256.N) >= 0 || sum.SignValue == 0) return false;
                var bytes = sum.ToByteArrayUnsigned();
                child = new byte[32];
                bytes.CopyTo(child, 32 - bytes.Length);
                return true;
            }
        }
    }
}
