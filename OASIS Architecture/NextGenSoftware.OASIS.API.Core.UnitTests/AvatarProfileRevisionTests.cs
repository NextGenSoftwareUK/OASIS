using System;
using NextGenSoftware.OASIS.API.Core.Interfaces.Providers;
using Xunit;

namespace NextGenSoftware.OASIS.API.Core.UnitTests;

/// <summary>A row saved before revisions existed is the explicit unversioned state (0, empty), not an error.</summary>
public class AvatarProfileRevisionTests
{
    [Fact]
    public void UnversionedMarkerIsAcceptedAndIdentified()
    {
        var marker = new AvatarProfileRevision(0, Guid.Empty);
        Assert.True(marker.IsUnversioned);
        Assert.Equal(0, marker.Version);
        Assert.Equal(Guid.Empty, marker.VersionId);
        Assert.True(AvatarProfileRevision.Unversioned.IsUnversioned);
    }

    [Theory]
    [InlineData(1, "00000000-0000-0000-0000-000000000000")]
    [InlineData(-1, "00000000-0000-0000-0000-000000000000")]
    [InlineData(-1, "5b0f3a52-62b6-4f4b-8d77-3d9a5f1a7e10")]
    public void EveryOtherInvalidCombinationIsStillRejected(int version, string id) =>
        Assert.Throws<ArgumentException>(() => new AvatarProfileRevision(version, Guid.Parse(id)));

    [Theory]
    [InlineData(0, "00000000-0000-0000-0000-000000000000")]
    [InlineData(3, "00000000-0000-0000-0000-000000000000")]
    [InlineData(-2, "5b0f3a52-62b6-4f4b-8d77-3d9a5f1a7e10")]
    public void LegacyStoredRowsMapOntoTheUnversionedMarker(int version, string id)
    {
        var revision = AvatarProfileRevision.From(version, Guid.Parse(id));
        Assert.True(revision.IsUnversioned);
        Assert.True(AvatarProfileRevision.Unversioned.Matches(version, Guid.Parse(id)));
    }

    [Fact]
    public void ARealRevisionKeepsItsPairAndOnlyMatchesItself()
    {
        var id = Guid.NewGuid();
        var revision = AvatarProfileRevision.From(4, id);
        Assert.False(revision.IsUnversioned);
        Assert.True(revision.Matches(4, id));
        Assert.False(revision.Matches(4, Guid.NewGuid()));
        Assert.False(revision.Matches(5, id));
        Assert.False(AvatarProfileRevision.Unversioned.Matches(4, id));
    }

    [Fact]
    public void FirstSaveOfAnUnversionedRowIsTheOriginWithNoPreviousVersion()
    {
        var origin = AvatarProfileRevision.Unversioned;
        Assert.Equal(1, origin.NextVersion);
        Assert.Equal(Guid.Empty, origin.PreviousVersionIdForNextSave);
        var id = Guid.NewGuid();
        var later = AvatarProfileRevision.From(2, id);
        Assert.Equal(3, later.NextVersion);
        Assert.Equal(id, later.PreviousVersionIdForNextSave);
    }
}
