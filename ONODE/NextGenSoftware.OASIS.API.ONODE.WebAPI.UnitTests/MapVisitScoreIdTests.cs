using System;
using NextGenSoftware.OASIS.API.ONODE.Core.Managers;
using Xunit;

namespace NextGenSoftware.OASIS.API.ONODE.WebAPI.UnitTests;

/// <summary>A map visit score record's id comes from its own record-id key, so rotating the JWT secret never changes it.</summary>
public class MapVisitScoreIdTests
{
    private static readonly Guid Avatar = Guid.NewGuid(), Location = Guid.NewGuid();

    [Fact]
    public void TheSameKeyAvatarAndLocationGiveTheSameId()
        => Assert.Equal(MapManager.MapVisitScoreId("record-key-one", Avatar, Location), MapManager.MapVisitScoreId("record-key-one", Avatar, Location));

    [Fact]
    public void AnotherKeyAvatarOrLocationGivesAnotherId()
    {
        var id = MapManager.MapVisitScoreId("record-key-one", Avatar, Location);
        Assert.NotEqual(id, MapManager.MapVisitScoreId("record-key-two", Avatar, Location));
        Assert.NotEqual(id, MapManager.MapVisitScoreId("record-key-one", Guid.NewGuid(), Location));
        Assert.NotEqual(id, MapManager.MapVisitScoreId("record-key-one", Avatar, Guid.NewGuid()));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("  ")]
    public void NoRecordIdKeyMeansNoId(string? key)
        => Assert.Throws<InvalidOperationException>(() => MapManager.MapVisitScoreId(key!, Avatar, Location));
}
