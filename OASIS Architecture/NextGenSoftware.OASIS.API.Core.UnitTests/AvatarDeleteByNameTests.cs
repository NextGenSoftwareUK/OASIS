using NextGenSoftware.OASIS.API.Core.Enums;
using NextGenSoftware.OASIS.API.Core.Helpers;
using NextGenSoftware.Utilities;
using Xunit;

namespace NextGenSoftware.OASIS.API.Core.UnitTests;

/// <summary>A username can belong to a different avatar on another store, so a delete by name must reach replicas by id.</summary>
public class AvatarDeleteByNameTests
{
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task DeletingByUsernameLeavesAnotherAvatarWithThatNameOnAReplica(bool useAsync)
    {
        var primary = new PasswordResetRig();
        var other = new PasswordResetRig();                       // another avatar, also called "holder"
        primary.AddProvider(ProviderType.SQLLiteDBOASIS, other);
        primary.Routing.IsAutoReplicationEnabled = true;
        Assert.False(primary.Routing.SetAndReplaceAutoReplicationListForProviders(
            new[] { new EnumValue<ProviderType>(ProviderType.SQLLiteDBOASIS) }).IsError);

        var result = useAsync
            ? await primary.Manager.DeleteAvatarByUsernameAsync("holder")
            : primary.Manager.DeleteAvatarByUsername("holder");

        Assert.True(result.Result, result.Message);
        Assert.NotEqual(default, primary.Stored.DeletedDate);
        Assert.Equal(default, other.Stored.DeletedDate);
    }
}
