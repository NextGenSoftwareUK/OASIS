using System;
using NextGenSoftware.OASIS.API.Core.Enums;
using NextGenSoftware.OASIS.API.Core.Interfaces;
using NextGenSoftware.OASIS.API.Core.Objects.NFT.Request;
using NextGenSoftware.OASIS.Common;

namespace NextGenSoftware.OASIS.API.ONODE.WebAPI.Helpers
{
    /// <summary>
    /// Whose inventory a collected NFT goes into, on REST, GraphQL and gRPC alike: the signed-in avatar's. Only a Wizard
    /// may name another avatar.
    /// </summary>
    internal static class NftCollector
    {
        internal static OASISResult<bool> Set(CollectGeoNFTRequest request, IAvatar caller)
        {
            if (request == null)
                return new OASISResult<bool> { IsError = true, Message = "Request body is required." };
            if (caller == null || caller.Id == Guid.Empty)
                return new OASISResult<bool> { IsError = true, Message = "An authenticated avatar is required to collect an NFT." };
            if (caller.AvatarType?.Value != AvatarType.Wizard || request.CollectedByAvatarId == Guid.Empty)
                request.CollectedByAvatarId = caller.Id;
            return new OASISResult<bool> { Result = true };
        }
    }
}
