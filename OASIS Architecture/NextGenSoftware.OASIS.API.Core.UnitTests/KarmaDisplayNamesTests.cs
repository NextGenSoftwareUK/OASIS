using System;
using System.Linq;
using NextGenSoftware.OASIS.API.Core.Enums;
using Xunit;

namespace NextGenSoftware.OASIS.API.Core.UnitTests;

public class KarmaDisplayNamesTests
{
    [Fact]
    public void EveryKarmaTypeHasADisplayName()
    {
        var expected = Enum.GetNames(typeof(KarmaTypePositive)).Concat(Enum.GetNames(typeof(KarmaTypeNegative))).Distinct().ToArray();
        var all = KarmaDisplayNames.All();
        Assert.Equal(expected.Length, all.Count);
        foreach (var name in expected)
        {
            Assert.True(all.TryGetValue(name, out var display), name);
            Assert.False(string.IsNullOrWhiteSpace(display), name);
            Assert.DoesNotContain("  ", display);
        }
    }

    [Fact]
    public void TyposAreFixedInDisplayButNotInTheEnumName()
    {
        Assert.Equal("Our World Be A Team Player", KarmaDisplayNames.Of(KarmaTypePositive.OurWorlBeATeamPlayer));
        Assert.Equal("OurWorlBeATeamPlayer", KarmaTypePositive.OurWorlBeATeamPlayer.ToString());
        Assert.DoesNotContain("Worl ", string.Join(" ", KarmaDisplayNames.All().Values) + " ");
        Assert.DoesNotContain("Physcially", string.Join(" ", KarmaDisplayNames.All().Values));
    }

    [Fact]
    public void AcronymsAndOAppStayReadable()
    {
        Assert.Equal("Contributing To The OASIS With PR", KarmaDisplayNames.Of(KarmaTypePositive.ContributingToTheOASISWithPR));
        Assert.Equal("Create Benevolent OApp", KarmaDisplayNames.Of(KarmaTypePositive.CreateBenevolentOApp));
        Assert.Equal("Place Benevolent Geo NFT", KarmaDisplayNames.Of(KarmaTypePositive.PlaceBenevolentGeoNFT));
    }
}
