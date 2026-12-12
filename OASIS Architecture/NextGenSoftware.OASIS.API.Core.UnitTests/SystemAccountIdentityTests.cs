using System;
using NextGenSoftware.OASIS.API.Core.Managers;
using Xunit;

namespace NextGenSoftware.OASIS.API.Core.UnitTests;

public class SystemAccountIdentityTests
{
    [Fact]
    public void EveryBootDerivesTheSameSystemAccountIdForAnEmail()
    {
        var first = AvatarManager.SystemAccountId("system@example.com");
        Assert.NotEqual(Guid.Empty, first);
        Assert.Equal(first, AvatarManager.SystemAccountId(" System@Example.com "));
        Assert.NotEqual(first, AvatarManager.SystemAccountId("other@example.com"));
    }
}
