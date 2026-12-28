using NextGenSoftware.OASIS.API.Core.Enums;
using NextGenSoftware.OASIS.API.DNA;

namespace NextGenSoftware.OASIS.OASISBootLoader.UnitTests;

public class OChainAnchorProviderTests
{
    private static OASISDNA Dna(bool enabled, bool anchoring) => new()
    {
        OASIS = new NextGenSoftware.OASIS.API.DNA.OASIS
        {
            OChain = new OChainSettings
            {
                Enabled = enabled,
                Anchoring = new OChainAnchoringSettings { Enabled = anchoring, Providers = { "SolanaOASIS", "SolanaOASIS", "NotAProvider", "PolygonOASIS" } }
            }
        }
    };

    [Fact]
    public void EachNamedChainIsRegisteredOnceWhileAnchoringIsOn()
        => Assert.Equal(new[] { ProviderType.SolanaOASIS, ProviderType.PolygonOASIS }, OASISBootLoader.OChainAnchorProviders(Dna(true, true)));

    [Theory]
    [InlineData(false, true)]
    [InlineData(true, false)]
    public void NothingIsRegisteredWhileOChainOrAnchoringIsOff(bool enabled, bool anchoring)
        => Assert.Empty(OASISBootLoader.OChainAnchorProviders(Dna(enabled, anchoring)));

    [Fact]
    public void ADnaWithoutTheSectionRegistersNothing()
    {
        Assert.Empty(OASISBootLoader.OChainAnchorProviders(null!));
        Assert.Empty(OASISBootLoader.OChainAnchorProviders(new OASISDNA { OASIS = new NextGenSoftware.OASIS.API.DNA.OASIS() }));
    }
}
