using System.Net;
using Microsoft.AspNetCore.Http;
using NextGenSoftware.OASIS.API.ONODE.WebAPI.Controllers;
using NextGenSoftware.OASIS.API.ONODE.WebAPI.Security;
using Xunit;

namespace NextGenSoftware.OASIS.API.ONODE.WebAPI.UnitTests;

/// <summary>ONET key compare and registration-cap source.</summary>
public class OnetRegistrationHelpersTests
{
    // The source the registration cap counts: the one client address every WebAPI surface reads.
    private static string SourceOf(IPAddress address)
    {
        var context = new DefaultHttpContext();
        context.Connection.RemoteIpAddress = address;
        return NextGenSoftware.OASIS.API.Core.Services.Hosting.ClientAddress.Of(context);
    }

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
        Assert.Equal(SourceOf(plain), SourceOf(plain.MapToIPv6()));
        Assert.Equal("203.0.113.7", SourceOf(plain.MapToIPv6()));
        Assert.Null(SourceOf(null));
        Assert.Equal("2001:db8::1", SourceOf(IPAddress.Parse("2001:db8::1")));
    }
}
