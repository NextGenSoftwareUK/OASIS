using Moq;
using NextGenSoftware.OASIS.API.Core.Interfaces.NFT.GeoSpatialNFT;
using NextGenSoftware.OASIS.API.Core.Objects.NFT;

namespace NextGenSoftware.OASIS.API.Core.UnitTests;

/// <summary>A GeoNFT can be collected only by a caller who says where it is and is within the placement's radius.</summary>
public sealed class GeoNFTCollectLocationTests
{
    private static IWeb4GeoSpatialNFT Placement(double lat, double lon)
    {
        var nft = new Mock<IWeb4GeoSpatialNFT>();
        nft.SetupGet(p => p.Lat).Returns(lat);
        nft.SetupGet(p => p.Long).Returns(lon);
        return nft.Object;
    }

    [Fact]
    public void A_position_on_the_placement_is_accepted()
        => Assert.Null(GeoNFTCollectionPolicy.CheckCollectLocation(Placement(51.5, -0.12), 51.5, -0.12));

    [Fact]
    public void A_position_just_inside_the_radius_is_accepted()
        // 0.0003 degrees of latitude is about 33 m.
        => Assert.Null(GeoNFTCollectionPolicy.CheckCollectLocation(Placement(51.5, -0.12), 51.5003, -0.12));

    [Fact]
    public void A_position_outside_the_radius_is_refused_with_the_distance()
    {
        // 0.001 degrees of latitude is about 111 m.
        string reason = GeoNFTCollectionPolicy.CheckCollectLocation(Placement(51.5, -0.12), 51.501, -0.12);
        Assert.NotNull(reason);
        Assert.Contains("within 50m", reason);
    }

    [Theory]
    [InlineData(null, null)]
    [InlineData(51.5, null)]
    [InlineData(null, -0.12)]
    public void A_missing_position_is_refused(double? lat, double? lon)
        => Assert.Contains("required", GeoNFTCollectionPolicy.CheckCollectLocation(Placement(51.5, -0.12), lat, lon));

    [Theory]
    [InlineData(91.0, 0.0)]
    [InlineData(0.0, 181.0)]
    [InlineData(double.NaN, 0.0)]
    public void An_impossible_position_is_refused(double lat, double lon)
        => Assert.Contains("between", GeoNFTCollectionPolicy.CheckCollectLocation(Placement(0, 0), lat, lon));
}
