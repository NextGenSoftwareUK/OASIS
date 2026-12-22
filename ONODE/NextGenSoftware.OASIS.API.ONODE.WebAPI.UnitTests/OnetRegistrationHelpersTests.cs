using System.Net;
using NextGenSoftware.OASIS.API.ONODE.WebAPI.Controllers;
using Xunit;

namespace NextGenSoftware.OASIS.API.ONODE.WebAPI.UnitTests;

/// <summary>ONET key compare and registration-cap source.</summary>
public class OnetRegistrationHelpersTests
{
    [Fact]
    public void TheConfiguredKeyMatches() => Assert.True(ONETController.KeysMatch("onet-key-1", "onet-key-1"));

    [Theory]
    [InlineData("onet-key-2")]
    [InlineData("onet-key-")]
    [InlineData("onet-key-10")]
    [InlineData("ONET-KEY-1")]
    [InlineData("")]
    public void AnyOtherKeyIsRefused(string supplied) => Assert.False(ONETController.KeysMatch(supplied, "onet-key-1"));

    [Fact]
    public void AnIPv4MappedAddressAndItsIPv4FormShareOneSource()
    {
        var plain = IPAddress.Parse("203.0.113.7");
        Assert.Equal(ONETController.SourceOf(plain), ONETController.SourceOf(plain.MapToIPv6()));
        Assert.Equal("203.0.113.7", ONETController.SourceOf(plain.MapToIPv6()));
        Assert.Equal(string.Empty, ONETController.SourceOf(null));
        Assert.Equal("2001:db8::1", ONETController.SourceOf(IPAddress.Parse("2001:db8::1")));
    }
}
