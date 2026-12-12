using System;
using System.Numerics;
using System.Security.Cryptography;

namespace NextGenSoftware.OASIS.API.Providers.PolygonIDOASIS
{
    /// <summary>
    /// iden3 Baby Jubjub keys as used by Polygon ID (Privado ID) identities: the same derivation as
    /// circomlibjs eddsa.prv2pub and go-iden3-crypto babyjub.PrivateKey.Public:
    /// BLAKE-512(private key), prune the first 32 bytes, read little-endian, shift right 3, multiply Base8.
    /// Spec: https://github.com/iden3/iden3-docs/blob/master/source/iden3_repos/research/publications/zkproof-standards-workshop-2/baby-jubjub/baby-jubjub.rst
    /// </summary>
    public static class BabyJubJub
    {
        public static readonly BigInteger P = BigInteger.Parse("21888242871839275222246405745257275088548364400416034343698204186575808495617");
        static readonly BigInteger A = 168700, D = 168696;
        public static readonly (BigInteger X, BigInteger Y) Base8 = (
            BigInteger.Parse("5299619240641551281634865583518297030282874472190772894086521144482721001553"),
            BigInteger.Parse("16950150798460657717958625567821834550301663161624707787222815936182638968203"));

        public static byte[] NewPrivateKey() => RandomNumberGenerator.GetBytes(32);

        public static (BigInteger X, BigInteger Y) PublicKey(byte[] privateKey)
        {
            if (privateKey == null || privateKey.Length != 32) throw new ArgumentException("Baby Jubjub private key must be 32 bytes.");
            byte[] h = Blake512.Hash(privateKey);
            h[0] &= 0xF8; h[31] &= 0x7F; h[31] |= 0x40;
            var s = new BigInteger(h.AsSpan(0, 32), isUnsigned: true, isBigEndian: false) >> 3;
            return Mul(Base8, s);
        }

        /// <summary>iden3 compressed form: Y little-endian, top bit set when X is "negative" (X &gt; P/2).</summary>
        public static byte[] Compress((BigInteger X, BigInteger Y) pt)
        {
            var buf = new byte[32];
            pt.Y.TryWriteBytes(buf, out _, isUnsigned: true, isBigEndian: false);
            if (pt.X > P >> 1) buf[31] |= 0x80;
            return buf;
        }

        public static bool OnCurve((BigInteger X, BigInteger Y) pt)
        {
            var x2 = pt.X * pt.X % P; var y2 = pt.Y * pt.Y % P;
            return Mod(A * x2 + y2 - 1 - D * x2 % P * y2) == 0;
        }

        static (BigInteger, BigInteger) Add((BigInteger X, BigInteger Y) p, (BigInteger X, BigInteger Y) q)
        {
            var t = D * p.X % P * q.X % P * p.Y % P * q.Y % P;
            var x = Mod((p.X * q.Y + p.Y * q.X) % P * Inv(1 + t));
            var y = Mod((p.Y * q.Y - A * p.X % P * q.X) % P * Inv(Mod(1 - t)));
            return (x, y);
        }

        static (BigInteger, BigInteger) Mul((BigInteger, BigInteger) pt, BigInteger s)
        {
            (BigInteger, BigInteger) r = (0, 1), e = pt;
            while (s > 0) { if (!s.IsEven) r = Add(r, e); e = Add(e, e); s >>= 1; }
            return r;
        }

        static BigInteger Mod(BigInteger v) { v %= P; return v < 0 ? v + P : v; }
        static BigInteger Inv(BigInteger v) => BigInteger.ModPow(Mod(v), P - 2, P);
    }

    /// <summary>BLAKE-512 (the SHA-3 finalist, 16 rounds; not BLAKE2b), as iden3 uses for key pruning.</summary>
    public static class Blake512
    {
        static readonly ulong[] IV = { 0x6A09E667F3BCC908, 0xBB67AE8584CAA73B, 0x3C6EF372FE94F82B, 0xA54FF53A5F1D36F1,
                                       0x510E527FADE682D1, 0x9B05688C2B3E6C1F, 0x1F83D9ABFB41BD6B, 0x5BE0CD19137E2179 };
        static readonly ulong[] C = { 0x243F6A8885A308D3, 0x13198A2E03707344, 0xA4093822299F31D0, 0x082EFA98EC4E6C89,
                                      0x452821E638D01377, 0xBE5466CF34E90C6C, 0xC0AC29B7C97C50DD, 0x3F84D5B5B5470917,
                                      0x9216D5D98979FB1B, 0xD1310BA698DFB5AC, 0x2FFD72DBD01ADFB7, 0xB8E1AFED6A267E96,
                                      0xBA7C9045F12C7F99, 0x24A19947B3916CF7, 0x0801F2E2858EFC16, 0x636920D871574E69 };
        static readonly byte[,] S = {
            {0,1,2,3,4,5,6,7,8,9,10,11,12,13,14,15},{14,10,4,8,9,15,13,6,1,12,0,2,11,7,5,3},
            {11,8,12,0,5,2,15,13,10,14,3,6,7,1,9,4},{7,9,3,1,13,12,11,14,2,6,5,10,4,0,15,8},
            {9,0,5,7,2,4,10,15,14,1,11,12,6,8,3,13},{2,12,6,10,0,11,8,3,4,13,7,5,15,14,1,9},
            {12,5,1,15,14,13,4,10,0,7,6,3,9,2,8,11},{13,11,7,14,12,1,3,9,5,0,15,4,8,6,2,10},
            {6,15,14,9,11,3,0,8,12,2,13,7,1,4,10,5},{10,2,8,4,7,6,1,5,15,11,9,14,3,12,13,0}};

        public static byte[] Hash(ReadOnlySpan<byte> data)
        {
            var h = (ulong[])IV.Clone();
            ulong bits = (ulong)data.Length * 8;
            int full = data.Length / 128;
            for (int i = 0; i < full; i++) Compress(h, data.Slice(i * 128, 128), (ulong)(i + 1) * 1024);
            int rem = data.Length - full * 128;
            var block = new byte[rem > 111 ? 256 : 128];
            data.Slice(full * 128).CopyTo(block);
            block[rem] = 0x80;
            block[block.Length - 17] |= 0x01;
            for (int i = 0; i < 8; i++) block[block.Length - 1 - i] = (byte)(bits >> (8 * i));
            if (block.Length == 128) Compress(h, block, rem == 0 ? 0 : bits);
            else { Compress(h, block.AsSpan(0, 128), bits); Compress(h, block.AsSpan(128), 0); }
            var outp = new byte[64];
            for (int i = 0; i < 8; i++) for (int j = 0; j < 8; j++) outp[i * 8 + j] = (byte)(h[i] >> (56 - 8 * j));
            return outp;
        }

        static ulong R(ulong x, int n) => (x >> n) | (x << (64 - n));

        static void Compress(ulong[] h, ReadOnlySpan<byte> block, ulong t)
        {
            var m = new ulong[16];
            for (int i = 0; i < 16; i++) for (int j = 0; j < 8; j++) m[i] = (m[i] << 8) | block[i * 8 + j];
            var v = new ulong[16];
            for (int i = 0; i < 8; i++) { v[i] = h[i]; v[i + 8] = C[i]; }
            v[12] ^= t; v[13] ^= t;
            for (int r = 0; r < 16; r++)
            {
                int s = r % 10;
                void G(int a, int b, int c, int d, int i)
                {
                    int x = S[s, 2 * i], y = S[s, 2 * i + 1];
                    v[a] += v[b] + (m[x] ^ C[y]); v[d] = R(v[d] ^ v[a], 32); v[c] += v[d]; v[b] = R(v[b] ^ v[c], 25);
                    v[a] += v[b] + (m[y] ^ C[x]); v[d] = R(v[d] ^ v[a], 16); v[c] += v[d]; v[b] = R(v[b] ^ v[c], 11);
                }
                G(0, 4, 8, 12, 0); G(1, 5, 9, 13, 1); G(2, 6, 10, 14, 2); G(3, 7, 11, 15, 3);
                G(0, 5, 10, 15, 4); G(1, 6, 11, 12, 5); G(2, 7, 8, 13, 6); G(3, 4, 9, 14, 7);
            }
            for (int i = 0; i < 8; i++) h[i] ^= v[i] ^ v[i + 8];
        }
    }
}
