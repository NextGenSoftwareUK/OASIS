using System;
using NextGenSoftware.OASIS.API.Core.Holons;
using NextGenSoftware.OASIS.API.Core.Interfaces;
using NextGenSoftware.OASIS.API.ONODE.WebAPI.Helpers;
using NextGenSoftware.OASIS.Common;
using Xunit;

namespace NextGenSoftware.OASIS.API.ONODE.WebAPI.UnitTests;

public sealed class OwnAvatarReplyTests
{
    [Fact]
    public void TheOwnerAndAWizardGetTheAvatar_AndOthersGetTheMissingReply()
    {
        var owner = Guid.NewGuid();
        var found = new OASISResult<IAvatar>(new NextGenSoftware.OASIS.API.Core.Holons.Avatar { Id = owner });

        Assert.Same(found, OwnAvatarReply.For(found, owner, false));
        Assert.Same(found, OwnAvatarReply.For(found, Guid.NewGuid(), true));

        var other = OwnAvatarReply.For(found, Guid.NewGuid(), false);
        var missing = OwnAvatarReply.For(new OASISResult<IAvatar> { IsError = true, Message = "none" }, owner, false);
        Assert.Null(other.Result);
        Assert.Equal(missing.Message, other.Message);
    }
}
