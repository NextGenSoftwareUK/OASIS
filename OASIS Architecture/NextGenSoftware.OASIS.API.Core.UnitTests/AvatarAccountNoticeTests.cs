using NextGenSoftware.OASIS.API.Core.Helpers;
using NextGenSoftware.OASIS.API.Core.Holons;
using NextGenSoftware.OASIS.API.Core.Managers;
using NextGenSoftware.OASIS.API.Core.Objects;
using NextGenSoftware.OASIS.API.DNA;

namespace NextGenSoftware.OASIS.API.Core.UnitTests;

/// <summary>A new password ends the other sessions, and a new email address is reported to the old one.</summary>
public sealed class AvatarAccountNoticeTests
{
    private static AvatarManager Manager()
    {
        var dna = new OASISDNA { OASIS = new NextGenSoftware.OASIS.API.DNA.OASIS { Security = new SecuritySettings() } };
        return new AvatarManager(null, dna, new ProviderManager(null, dna));
    }

    private static Avatar Account() => new()
    {
        Id = Guid.NewGuid(), Password = BCrypt.Net.BCrypt.HashPassword("made up", 4),
        RefreshTokens = new()
        {
            new RefreshToken { Token = "mine", Expires = DateTime.UtcNow.AddDays(1) },
            new RefreshToken { Token = "theirs", Expires = DateTime.UtcNow.AddDays(1) }
        }
    };

    private static bool Works(Avatar account, string token) => account.RefreshTokens.Single(t => t.Token == token).IsActive;

    [Fact]
    public void ANewPasswordKeepsOnlyTheCallersSession()
    {
        var account = Account();
        string stored = account.Password;
        account.Password = "another made up one";
        Manager().EndOtherSessionsIfPasswordChanged(account, stored, AvatarSessionIdentity.Create(account.Id, "mine"));
        Assert.True(Works(account, "mine"));
        Assert.False(Works(account, "theirs"));
    }

    [Fact]
    public void ANewPasswordSetForSomeoneElseEndsAllTheirSessions()
    {
        var account = Account();
        string stored = account.Password;
        account.Password = "another made up one";
        Manager().EndOtherSessionsIfPasswordChanged(account, stored);
        Assert.False(Works(account, "mine"));
        Assert.False(Works(account, "theirs"));
    }

    [Theory]
    [InlineData(null)]
    [InlineData("made up")]
    public void NoSessionEndsWhenThePasswordDoesNotChange(string? sent)
    {
        var account = Account();
        string stored = account.Password;
        if (sent != null) account.Password = sent;
        Manager().EndOtherSessionsIfPasswordChanged(account, stored);
        Assert.True(Works(account, "mine"));
        Assert.True(Works(account, "theirs"));
    }

    [Fact]
    public async Task TheNoticeGoesToTheOldAddressOnly()
    {
        var sent = new List<string>();
        var manager = Manager();
        manager.SendAccountNotice = (to, _, _) => { sent.Add(to); return Task.CompletedTask; };
        await manager.NotifyEmailChangedAsync("old@example.test", "new@example.test");
        await manager.NotifyEmailChangedAsync("same@example.test", "SAME@example.test");
        await manager.NotifyEmailChangedAsync(null, "new@example.test");
        Assert.Equal(new[] { "old@example.test" }, sent);
    }

    [Fact]
    public async Task ANoticeThatCannotBeSentDoesNotFailTheChange()
    {
        var manager = Manager();
        manager.SendAccountNotice = (_, _, _) => Task.FromException(new InvalidOperationException("no mail"));
        await manager.NotifyEmailChangedAsync("old@example.test", "new@example.test");
    }
}
