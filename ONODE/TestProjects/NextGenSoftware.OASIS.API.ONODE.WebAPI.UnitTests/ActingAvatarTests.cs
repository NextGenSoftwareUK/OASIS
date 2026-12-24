using System;
using System.Threading.Tasks;
using FluentAssertions;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Logging.Abstractions;
using NextGenSoftware.OASIS.API.Core.Enums;
using NextGenSoftware.OASIS.API.Core.Holons;
using NextGenSoftware.OASIS.API.Core.Managers.Bridge.DTOs;
using NextGenSoftware.OASIS.API.Core.Objects.NFT.Request;
using NextGenSoftware.OASIS.API.ONODE.WebAPI.Controllers;
using NextGenSoftware.Utilities;
using Xunit;

namespace NextGenSoftware.OASIS.API.ONODE.WebAPI.UnitTests
{
    using Avatar = NextGenSoftware.OASIS.API.Core.Holons.Avatar; // not the gRPC message of the same name

    /// <summary>A write names the signed-in avatar, whatever the request body says. What the manager does next, with no
    /// storage behind it here, is not the point.</summary>
    public class ActingAvatarTests
    {
        private static Avatar Caller() => new() { Id = Guid.NewGuid(), AvatarType = new EnumValue<AvatarType>(AvatarType.User) };

        [Fact]
        public async Task CollectingAnNftCollectsItForTheCaller()
        {
            var controller = new NftController { ControllerContext = new ControllerContext { HttpContext = new DefaultHttpContext() } };
            var caller = Caller();
            controller.Avatar = caller;
            var request = new CollectGeoNFTRequest { CollectedByAvatarId = Guid.NewGuid() };

            await Record.ExceptionAsync(() => controller.CollectNFTAsync(request));

            request.CollectedByAvatarId.Should().Be(caller.Id);
        }

        [Fact]
        public async Task AViewingKeyRecordNamesTheCaller()
        {
            var http = new DefaultHttpContext();
            var caller = Caller();
            http.Items["Avatar"] = caller;
            var controller = new BridgeController(NullLogger<BridgeController>.Instance) { ControllerContext = new ControllerContext { HttpContext = http } };
            var entry = new ViewingKeyAuditEntry { UserId = Guid.NewGuid() };

            await Record.ExceptionAsync(() => controller.RecordViewingKey(entry));

            entry.UserId.Should().Be(caller.Id);
        }
    }
}
