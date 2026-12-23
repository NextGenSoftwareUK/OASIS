using System.Globalization;
using NextGenSoftware.OASIS.API.Core.Holons;
using NextGenSoftware.OASIS.API.Core.Managers;

namespace NextGenSoftware.OASIS.API.Core.UnitTests;

/// <summary>An access token issued before the avatar's revocation cutoff (set by a password reset) is no longer valid.</summary>
public class AccessTokenRevocationCutoffTests
{
    private const string CutoffKey = "oasis_session_revoked_before_utc";
    private static readonly DateTime Cutoff = new(2026, 12, 21, 10, 0, 0, 600, DateTimeKind.Utc);

    private static Avatar WithCutoff(string? value) => new()
    {
        Id = Guid.NewGuid(),
        MetaData = value == null ? new Dictionary<string, object>() : new Dictionary<string, object> { [CutoffKey] = value }
    };

    private static string Utc(DateTime value) => value.ToString("O", CultureInfo.InvariantCulture);

    [Fact]
    public void ATokenIsValidWhenTheAvatarHasNoCutoff()
    {
        Assert.False(AvatarManager.AccessTokenIssuedBeforeRevocation(WithCutoff(null), Cutoff.AddDays(-1)));
        Assert.False(AvatarManager.AccessTokenIssuedBeforeRevocation(new Avatar { MetaData = null }, null));
        Assert.False(AvatarManager.AccessTokenIssuedBeforeRevocation(null, Cutoff));
    }

    [Fact]
    public void ATokenIssuedInAnEarlierSecondIsRevoked()
        => Assert.True(AvatarManager.AccessTokenIssuedBeforeRevocation(WithCutoff(Utc(Cutoff)), Cutoff.AddSeconds(-1).AddMilliseconds(-600)));

    [Fact]
    public void ATokenIssuedInTheCutoffSecondOrLaterIsValid()
    {
        // `iat` has whole-second resolution: a sign-in in the same second as the reset must still work.
        var avatar = WithCutoff(Utc(Cutoff));
        Assert.False(AvatarManager.AccessTokenIssuedBeforeRevocation(avatar, Cutoff.AddMilliseconds(-600)));
        Assert.False(AvatarManager.AccessTokenIssuedBeforeRevocation(avatar, Cutoff.AddSeconds(5)));
    }

    [Theory]
    [InlineData("not-a-date")]
    [InlineData("2026-12-21T10:00:00.0000000")]       // no UTC marker
    [InlineData("2026-12-21T10:00:00.0000000+01:00")] // an offset, not UTC
    public void AnUnreadableCutoffRevokesEveryToken(string cutoff)
        => Assert.True(AvatarManager.AccessTokenIssuedBeforeRevocation(WithCutoff(cutoff), Cutoff.AddYears(1)));

    [Fact]
    public void ATokenWithNoIssueTimeIsRevokedWhenACutoffExists()
        => Assert.True(AvatarManager.AccessTokenIssuedBeforeRevocation(WithCutoff(Utc(Cutoff)), null));
}
