using System;
using System.Collections.Generic;
using NextGenSoftware.OASIS.API.Core.Enums;
using NextGenSoftware.OASIS.API.Core.Holons;
using NextGenSoftware.OASIS.API.ONODE.WebAPI.Helpers;
using Xunit;

namespace NextGenSoftware.OASIS.API.ONODE.WebAPI.UnitTests;

/// <summary>A GraphQL or gRPC update keeps every field it did not send.</summary>
public class SentHolonFieldsTests
{
    private static Holon Stored() => new()
    {
        Id = Guid.NewGuid(), Name = "old", Description = "kept", HolonType = HolonType.Park, ParentHolonId = Guid.NewGuid(),
        CreatedByAvatarId = Guid.NewGuid(), IsActive = true, MetaData = new Dictionary<string, object> { ["k"] = "v" }
    };

    [Fact]
    public void UnsentFieldsAreKept()
    {
        var stored = Stored();
        var (parent, owner) = (stored.ParentHolonId, stored.CreatedByAvatarId);
        var updated = SentHolonFields.Apply(stored, "new", "", "");

        Assert.Equal("new", updated.Name);
        Assert.Equal("kept", updated.Description);
        Assert.Equal(HolonType.Park, updated.HolonType);
        Assert.Equal(parent, updated.ParentHolonId);
        Assert.Equal(owner, updated.CreatedByAvatarId);
        Assert.True(updated.IsActive);
        Assert.Equal("v", updated.MetaData["k"]);
    }

    [Theory]
    [InlineData("All")]
    [InlineData("not-a-type")]
    [InlineData("987654")]
    public void AnUnusableTypeLeavesTheStoredOne(string type)
        => Assert.Equal(HolonType.Park, SentHolonFields.Apply(Stored(), "", "", type).HolonType);
}
