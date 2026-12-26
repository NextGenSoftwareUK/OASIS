using System.Collections.Generic;
using NextGenSoftware.OASIS.API.ONODE.WebAPI.Controllers;
using Xunit;

namespace NextGenSoftware.OASIS.API.ONODE.WebAPI.UnitTests;

/// <summary>A profile update may not write the metadata keys the server keeps for itself (the "oasis_" prefix).</summary>
public class ReservedProfileMetaDataTests
{
    [Theory]
    [InlineData("oasis_session_revoked_before")]
    [InlineData("OASIS_linked_google")]
    public void AReservedKeyIsFound(string key)
    {
        Assert.Equal(key, AvatarProfileController.ReservedMetaDataKey(new Dictionary<string, object> { ["theme"] = "dark", [key] = "x" }));
    }

    [Fact]
    public void OrdinaryKeysAndNoMetadataAreAccepted()
    {
        Assert.Null(AvatarProfileController.ReservedMetaDataKey(new Dictionary<string, object> { ["theme"] = "dark", ["my_oasis_note"] = "x" }));
        Assert.Null(AvatarProfileController.ReservedMetaDataKey(null));
    }
}
