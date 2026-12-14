using System;
using System.Linq;
using Xunit;

namespace NextGenSoftware.OASIS.API.ONODE.Core.UnitTests;

/// <summary>
/// Ipfs.Core's Base58 calls SimpleBase.Base58.Bitcoin. If the output folder carries an Ipfs.Core build
/// compiled against another SimpleBase generation than the SimpleBase that is loaded, that call throws
/// MissingFieldException at runtime. These tests call it for real so a version mismatch cannot return.
/// </summary>
public class IpfsBase58BindingTests
{
    [Fact]
    public void ToBase58EncodesTheKnownBitcoinVector()
        => Assert.Equal("StV1DL6CwTryKyV", Ipfs.Base58.ToBase58(System.Text.Encoding.ASCII.GetBytes("hello world")));

    [Fact]
    public void FromBase58RoundTripsEveryLengthUpToThirtyTwoBytes()
    {
        var random = new Random(58);
        foreach (var length in Enumerable.Range(1, 32))
        {
            var bytes = new byte[length];
            random.NextBytes(bytes);
            bytes[0] |= 1;
            Assert.Equal(bytes, Ipfs.Base58.FromBase58(Ipfs.Base58.ToBase58(bytes)));
        }
    }

    [Fact]
    public void LoadedIpfsCoreAndSimpleBaseComeFromOneBuild()
    {
        var ipfs = typeof(Ipfs.Base58).Assembly;
        var simpleBase = typeof(SimpleBase.Base58).Assembly;
        Assert.Equal(simpleBase.GetName().Version, ipfs.GetReferencedAssemblies().Single(a => a.Name == "SimpleBase").Version);
    }
}
