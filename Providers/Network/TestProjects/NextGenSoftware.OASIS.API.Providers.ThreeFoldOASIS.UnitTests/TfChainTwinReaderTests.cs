using System;
using System.Text;
using Xunit;

namespace NextGenSoftware.OASIS.API.Providers.ThreeFoldOASIS.UnitTests
{
    /// <summary>Hashers and SCALE decoding checked against published vectors (RFC 7693 and Substrate's System.Account key).</summary>
    public class TfChainTwinReaderTests
    {
        [Fact]
        public void Blake2b512MatchesRfc7693Vector()
        {
            Assert.Equal("ba80a53f981c4d0d6a2797b69f12f6e94c212f14685ac4b74b12bb6fdbffa2d17d87c5392aab792dc252d5de4533cc9518d38aa8dbf1925ab92386edd4009923",
                Convert.ToHexString(Blake2b.Hash(Encoding.ASCII.GetBytes("abc"), 64)).ToLowerInvariant());
        }

        [Fact]
        public void Twox128MatchesSubstrateSystemAccountPrefix()
        {
            Assert.Equal("26aa394eea5630e07c48ae0c9558cef7", Convert.ToHexString(TfChainTwinReader.Twox128(Encoding.UTF8.GetBytes("System"))).ToLowerInvariant());
            Assert.Equal("b99d880ec681799c0cf30e8886371da9", Convert.ToHexString(TfChainTwinReader.Twox128(Encoding.UTF8.GetBytes("Account"))).ToLowerInvariant());
        }

        [Fact]
        public void DecodesTwinStruct()
        {
            var bytes = new System.Collections.Generic.List<byte> { 7, 0, 0, 0 };
            for (int i = 0; i < 32; i++) bytes.Add((byte)i);
            bytes.Add(1); bytes.Add(3 << 2); bytes.AddRange(Encoding.UTF8.GetBytes("r.x"));
            bytes.Add(1 << 2); bytes.AddRange(new byte[] { 5, 0, 0, 0 }); bytes.Add(2 << 2); bytes.AddRange(new byte[] { 9, 9 });
            bytes.Add(0);
            var twin = TfChainTwinReader.DecodeTwin(bytes.ToArray());
            Assert.Equal(7u, twin.Id);
            Assert.Equal("r.x", twin.Relay);
            Assert.Single(twin.Entities);
            Assert.Equal(5u, twin.Entities[0].EntityId);
            Assert.Null(twin.Pk);
        }
    }
}
