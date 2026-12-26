using System.Linq;
using Newtonsoft.Json;
using NextGenSoftware.OASIS.API.DNA;
using Xunit;

namespace NextGenSoftware.OASIS.API.Core.UnitTests;

/// <summary>The origins Stripe may send a subscriber back to are the DNA list as written, not the list plus the built-in ones.</summary>
public class SubscriptionReturnOriginsDnaTests
{
    [Fact]
    public void AConfiguredListReplacesTheBuiltInOrigins()
    {
        var config = JsonConvert.DeserializeObject<SubscriptionConfig>("{\"AllowedReturnOrigins\":[\"https://only.example\"]}")!;

        Assert.Equal(new[] { "https://only.example" }, config.AllowedReturnOrigins);
    }

    [Fact]
    public void WithNoListTheBuiltInOriginsApply()
    {
        var config = JsonConvert.DeserializeObject<SubscriptionConfig>("{}")!;

        Assert.Contains("https://oportal.oasisomniverse.one", config.AllowedReturnOrigins);
        Assert.DoesNotContain("https://dev.oportal.oasisomniverse.one", config.AllowedReturnOrigins);
    }

    [Fact]
    public void TheDevelopmentDnaListsTheDevPortal()
    {
        string path = System.IO.Path.GetFullPath(System.IO.Path.Combine(System.AppContext.BaseDirectory, "..", "..", "..", "..",
            "NextGenSoftware.OASIS.API.DNA", "OASIS_DNA.Development.json"));
        var dna = JsonConvert.DeserializeObject<OASISDNA>(System.IO.File.ReadAllText(path))!;

        Assert.Contains("https://dev.oportal.oasisomniverse.one", dna.OASIS.SubscriptionConfig.AllowedReturnOrigins);
        Assert.Equal(dna.OASIS.SubscriptionConfig.AllowedReturnOrigins.Count, dna.OASIS.SubscriptionConfig.AllowedReturnOrigins.Distinct().Count());
    }
}
