using Newtonsoft.Json;
using NextGenSoftware.OASIS.API.DNA;
using NextGenSoftware.OASIS.API.ONODE.WebAPI.Services.Oidc;

namespace NextGenSoftware.OASIS.API.ONODE.WebAPI.UnitTests;

/// <summary>
/// The OIDC lists in the DNA are replaced by a configured list, never appended to the defaults, so a deployment can narrow or
/// clear them; and no hub origin is allowed unless a deployment names one.
/// </summary>
public sealed class OidcDnaSettingsTests
{
    private static OidcSettings Load(string oidcJson)
        => JsonConvert.DeserializeObject<OASISDNA>("{ \"OASIS\": { \"Security\": { \"Oidc\": " + oidcJson + " } } }")!.OASIS.Security.Oidc;

    [Fact]
    public void No_hub_origin_is_allowed_by_default()
    {
        Assert.Empty(new OidcSettings().HubOrigins);
        Assert.Empty(Load("{ }").HubOrigins);
    }

    [Fact]
    public void An_empty_hub_origin_list_in_the_DNA_clears_it()
    {
        Assert.Empty(Load("{ \"HubOrigins\": [] }").HubOrigins);
    }

    [Fact]
    public void A_configured_hub_origin_list_is_exactly_that_list()
    {
        Assert.Equal(new[] { "https://signin.example" }, Load("{ \"HubOrigins\": [ \"https://signin.example\" ] }").HubOrigins);
    }

    [Fact]
    public void Configured_clients_and_redirect_uris_are_exactly_the_configured_lists()
    {
        var oidc = Load("{ \"Clients\": [ { \"ClientId\": \"a\", \"RedirectUris\": [ \"https://a.example/cb\" ] } ] }");

        var client = Assert.Single(oidc.Clients);
        Assert.Equal(new[] { "https://a.example/cb" }, client.RedirectUris);
    }

    [Theory]
    [InlineData("https://signin.example", true)]
    [InlineData("https://signin.example:8443", true)]
    [InlineData("http://localhost:5173", true)]
    [InlineData("https://signin.example/", false)]       // a trailing slash is not an origin
    [InlineData("https://signin.example/hub", false)]
    [InlineData("https://signin.example?x=1", false)]
    [InlineData("http://signin.example", false)]         // http only on a loopback host
    [InlineData("https://user@signin.example", false)]
    [InlineData("*", false)]
    [InlineData("", false)]
    public void Only_exact_https_or_loopback_origins_are_usable(string origin, bool usable)
    {
        Assert.Equal(usable, OidcHubOrigins.IsUsableOrigin(origin));
        Assert.Equal(usable ? 0 : 1, OidcHubOrigins.Validate(new OidcSettings { HubOrigins = new() { origin } }).Count);
    }
}
