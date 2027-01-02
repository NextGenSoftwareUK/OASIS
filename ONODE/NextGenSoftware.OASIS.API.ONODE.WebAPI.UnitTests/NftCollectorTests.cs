using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using NextGenSoftware.OASIS.API.Core.Enums;
using NextGenSoftware.OASIS.API.Core.Holons;
using NextGenSoftware.OASIS.API.Core.Objects.NFT.Request;
using NextGenSoftware.OASIS.API.ONODE.WebAPI.Helpers;
using NextGenSoftware.Utilities;
using Xunit;

namespace NextGenSoftware.OASIS.API.ONODE.WebAPI.UnitTests;

using Avatar = NextGenSoftware.OASIS.API.Core.Holons.Avatar;

public sealed class NftCollectorTests
{
    private static Avatar Caller(AvatarType type) => new() { Id = Guid.NewGuid(), AvatarType = new EnumValue<AvatarType>(type) };

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public void AnOrdinaryAccountAlwaysCollectsForItself(bool namesAnother)
    {
        var caller = Caller(AvatarType.User);
        var request = new CollectGeoNFTRequest { CollectedByAvatarId = namesAnother ? Guid.NewGuid() : caller.Id };

        var result = NftCollector.Set(request, caller);

        Assert.False(result.IsError, result.Message);
        Assert.Equal(caller.Id, request.CollectedByAvatarId);
    }

    [Fact]
    public void AnOrdinaryAccountThatNamesNobodyCollectsForItself()
    {
        var caller = Caller(AvatarType.User);
        var request = new CollectGeoNFTRequest();

        Assert.False(NftCollector.Set(request, caller).IsError);
        Assert.Equal(caller.Id, request.CollectedByAvatarId);
    }

    [Fact]
    public void AWizardMayCollectForAnotherAvatar()
    {
        var target = Guid.NewGuid();
        var request = new CollectGeoNFTRequest { CollectedByAvatarId = target };

        Assert.False(NftCollector.Set(request, Caller(AvatarType.Wizard)).IsError);
        Assert.Equal(target, request.CollectedByAvatarId);
    }

    [Fact]
    public void AWizardThatNamesNobodyCollectsForItself()
    {
        var caller = Caller(AvatarType.Wizard);
        var request = new CollectGeoNFTRequest();

        Assert.False(NftCollector.Set(request, caller).IsError);
        Assert.Equal(caller.Id, request.CollectedByAvatarId);
    }

    [Fact]
    public void NobodySignedInIsRefused()
    {
        var target = Guid.NewGuid();
        var request = new CollectGeoNFTRequest { CollectedByAvatarId = target };

        Assert.True(NftCollector.Set(request, null).IsError);
        Assert.Equal(target, request.CollectedByAvatarId);
    }
}
