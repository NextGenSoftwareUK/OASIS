using System;
using System.Collections.Generic;
using System.Linq;
using NextGenSoftware.OASIS.API.Core.Configuration;
using NextGenSoftware.OASIS.API.Core.Helpers;
using NextGenSoftware.OASIS.API.Core.Holons;
using NextGenSoftware.OASIS.API.Core.Interfaces;
using NextGenSoftware.OASIS.API.Core.Objects;
using NextGenSoftware.OASIS.API.DNA;
using Xunit;

namespace NextGenSoftware.OASIS.API.Core.UnitTests;

public sealed class AccountSessionMergeTests
{
    private static RefreshToken Token(string value, DateTime? revoked = null, DateTime? created = null) => new RefreshToken
    {
        Token = value, Created = created ?? DateTime.UtcNow.AddMinutes(-5), Expires = DateTime.UtcNow.AddDays(1), Revoked = revoked
    };

    private static Avatar Account(params RefreshToken[] tokens) => new Avatar
    { Id = Guid.NewGuid(), IsActive = true, RefreshTokens = tokens.ToList() };

    [Fact]
    public void ARevokedSessionStaysRevokedAndANewOneIsCarried()
    {
        var source = Account(Token("ended", DateTime.UtcNow), Token("new"));
        var target = Account(Token("ended"));

        Assert.True(AccountSessionMerge.Merge(source, target, addSessions: true));
        Assert.NotNull(target.RefreshTokens.Single(token => token.Token == "ended").Revoked);
        Assert.Contains(target.RefreshTokens, token => token.Token == "new");
    }

    [Fact]
    public void AnOlderCopyNeverRestoresARevokedSession()
    {
        var source = Account(Token("ended"));
        var target = Account(Token("ended", DateTime.UtcNow));

        Assert.False(AccountSessionMerge.Merge(source, target, addSessions: true));
        Assert.NotNull(target.RefreshTokens.Single().Revoked);
    }

    [Fact]
    public void NoSessionIsAddedToAnInactiveAccount()
    {
        var target = Account();
        target.IsActive = false;

        Assert.False(AccountSessionMerge.Merge(Account(Token("new")), target, addSessions: true));
        Assert.Empty(target.RefreshTokens);
    }

    [Fact]
    public void RemovalsReachACopyWithoutReplacingItsOtherValues()
    {
        var main = Account(Token("ended", DateTime.UtcNow));
        main.IsActive = false;
        main.Password = "main";
        var copy = Account(Token("ended"));
        copy.Password = "copy";

        Assert.True(AccountSessionMerge.MergeRemovals(main, copy));
        Assert.False(copy.IsActive);
        Assert.NotNull(copy.RefreshTokens.Single().Revoked);
        Assert.Equal("copy", copy.Password);
    }

    [Fact]
    public void OnlyAPrivateStoreCanQueueAccounts()
    {
        Assert.True(typeof(IPrivateAccountStore).IsAssignableFrom(typeof(IAccountReplicationStore)));
        Assert.False(AccountReplication.MayHoldAccounts(null));
    }

    [Fact]
    public void AccountReplicationIsOffByDefault()
    {
        var dna = new OASISDNA { OASIS = new NextGenSoftware.OASIS.API.DNA.OASIS
            { HyperDriveMode = HyperDriveModes.V2, OASISHyperDriveConfig = new OASISHyperDriveConfig() } };

        Assert.False(AccountReplication.IsSwitchedOn(dna));
        dna.OASIS.OASISHyperDriveConfig.ReplicateAccountsDurably = true;
        Assert.True(AccountReplication.IsSwitchedOn(dna));
    }
}
