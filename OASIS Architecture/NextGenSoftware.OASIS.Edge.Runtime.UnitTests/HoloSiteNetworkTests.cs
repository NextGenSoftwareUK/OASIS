using NextGenSoftware.OASIS.Edge.Runtime.Holochain;
using Xunit;

public class HoloSiteNetworkTests
{
    [Fact]
    public void SiteNetworkUsesEmbeddedConductorAndRequiresBothServices()
    {
        var options = new HolochainAndroidRuntimeOptions();
        const string bootstrap = "https://bootstrap.camp.example:4443";
        const string relay = "https://relay.camp.example/";
        Assert.True(options.TryUseSiteNetwork(bootstrap, relay));
        Assert.False(options.PreferSharedRuntime);
        foreach (var bad in new[] { "", "http://camp.example", "https://localhost",
            "https://name@camp.example", "https://camp.example/path", "https://camp.example/?test" })
        {
            Assert.False(options.TryUseSiteNetwork(bad, bootstrap));
            Assert.False(options.TryUseSiteNetwork(relay, bad));
            Assert.Equal(bootstrap, options.BootstrapUrl);
            Assert.Equal(relay, options.RelayUrl);
        }
    }
}
