using System.Collections.Generic;
using Microsoft.Extensions.Configuration;
using NextGenSoftware.OASIS.API.ONODE.WebAPI.Services.Subscription;
using Xunit;

namespace NextGenSoftware.OASIS.API.ONODE.WebAPI.UnitTests.Subscription;

/// <summary>A return address is only accepted when a browser reads it the same way the check did.</summary>
public class StripeReturnUrlTests
{
    private static IConfiguration Config() => new ConfigurationBuilder()
        .AddInMemoryCollection(new Dictionary<string, string> { ["STRIPE_RETURN_ORIGINS"] = "https://portal.example" }).Build();

    [Theory]
    [InlineData("https://portal.example/subscription", false, true)]
    [InlineData("https://other.example/subscription", false, false)]
    [InlineData("/subscription", true, true)]
    [InlineData("/subscription", false, false)]
    [InlineData("//other.example/subscription", true, false)]
    [InlineData("/\tother.example", true, false)]
    [InlineData("/\r\n/other.example", true, false)]
    [InlineData("https://portal.example/a\tb", false, false)]
    [InlineData("https://portal.example/a\u0000b", false, false)]
    [InlineData("/a\\b", true, false)]
    public void OnlyAnAllowedAddressWithNoControlCharactersIsAccepted(string url, bool allowRelative, bool expected) =>
        Assert.Equal(expected, SubscriptionStripeConfiguration.IsAllowedReturnUrl(Config(), url, allowRelative));
}
