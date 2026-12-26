using NextGenSoftware.OASIS.API.Core.Holons;
using NextGenSoftware.OASIS.API.Core.Managers;

namespace NextGenSoftware.OASIS.API.Core.UnitTests;

// A background job has no request, so it has no caller. When it carries out something an avatar already authorised
// (a paid order, for example) it names that avatar explicitly with OASISCallerIdentity.ActFor, and acts for nobody else.
[Collection(ProcessCallerIdentityCollection.Name)]
public sealed class CallerIdentityActForTests
{
    [Fact]
    public void AJobActsOnlyForTheAvatarItNamesAndOnlyInsideTheScope()
    {
        using var scope = new SignedInAvatarScope();
        var buyer = Guid.NewGuid();
        var someoneElse = new Avatar { Id = Guid.NewGuid(), Username = "signed-in-last" };
        SignedInAvatarScope.SignIn(someoneElse);

        Assert.True(WalletManager.RequireCallerAvatar(buyer).IsError, "with no request, a job has no caller");
        using (OASISCallerIdentity.ActFor(buyer))
        {
            Assert.Equal(buyer, OASISCallerIdentity.CurrentAvatarId);
            Assert.False(WalletManager.RequireCallerAvatar(buyer).IsError);
            Assert.Equal(WalletManager.SigningKeyAccessDeniedErrorCode, WalletManager.RequireCallerAvatar(someoneElse.Id).ErrorCode);
        }
        Assert.Null(OASISCallerIdentity.CurrentAvatarId);
        Assert.True(WalletManager.RequireCallerAvatar(buyer).IsError, "the job's caller ends with its scope");
    }

    [Fact]
    public void AFlowThatActsForOneAvatarCannotSwitchToAnother()
    {
        using var scope = new SignedInAvatarScope();
        var requestAvatar = Guid.NewGuid();
        OASISRequestContext.CurrentAvatarId = requestAvatar;

        Assert.Throws<InvalidOperationException>(() => OASISCallerIdentity.ActFor(Guid.NewGuid()));
        Assert.Equal(requestAvatar, OASISCallerIdentity.CurrentAvatarId);
        using (OASISCallerIdentity.ActFor(requestAvatar))
            Assert.Equal(requestAvatar, OASISCallerIdentity.CurrentAvatarId);
        Assert.Equal(requestAvatar, OASISCallerIdentity.CurrentAvatarId);
    }

    [Fact]
    public void AJobMustNameAnAvatar()
    {
        using var scope = new SignedInAvatarScope();
        Assert.Throws<ArgumentException>(() => OASISCallerIdentity.ActFor(Guid.Empty));
        Assert.Null(OASISCallerIdentity.CurrentAvatarId);
    }
}
