using NextGenSoftware.OASIS.API.Core.Helpers;
using NextGenSoftware.OASIS.API.Core.Interfaces;
using NextGenSoftware.OASIS.Common;
using Xunit;

namespace NextGenSoftware.OASIS.API.Core.UnitTests;

/// <summary>
/// The forgot-password and reset flow end to end through the real AvatarManager (see <see cref="PasswordResetRig"/>): one
/// reply for every email, the account work after the reply, a per-account cooldown, only the token's hash stored, a token
/// that works once for an hour, one validity rule, no old-password check and the password rule on every surface.
/// </summary>
[Xunit.Collection("EmailManager")] // EmailManager is static: these must not run in parallel
public class PasswordResetFlowTests
{
    // The key an earlier version kept the issue time under; the cooldown no longer reads or writes any MetaData.
    private const string IssuedKey = "oasis_password_reset_issued_utc";

    [Theory, InlineData(true), InlineData(false)]
    public async Task ForgotPasswordGivesTheSameReplyWhetherOrNotTheAccountExists(bool useAsync)
    {
        var known = new PasswordResetRig();
        var knownReply = await known.ForgotAsync(useAsync);

        var unknown = new PasswordResetRig();
        var unknownReply = await unknown.ForgotAsync(useAsync, "nobody@example.invalid");

        var failing = new PasswordResetRig { EmailLookupFailure = "fixture store refused the connection" };
        var failingReply = await failing.ForgotAsync(useAsync);

        Assert.False(knownReply.IsError, knownReply.Message);
        Assert.Single(known.Mails);
        Assert.Empty(unknown.Mails);
        Assert.Empty(failing.Mails);

        foreach (var reply in new[] { unknownReply, failingReply })
        {
            Assert.Equal(knownReply.IsError, reply.IsError);
            Assert.Equal(knownReply.Message, reply.Message);
            Assert.Equal(knownReply.Result, reply.Result);
            Assert.Equal(knownReply.DetailedMessage, reply.DetailedMessage);
            Assert.Equal(knownReply.ErrorCode, reply.ErrorCode);
            Assert.Null(reply.Exception);
        }

        Assert.DoesNotContain("fixture", failingReply.Message ?? "", StringComparison.OrdinalIgnoreCase);
    }

    [Theory, InlineData(true), InlineData(false)]
    public async Task ForgotPasswordRepliesBeforeTheAccountIsLookedUp(bool useAsync)
    {
        // The manager's own background runner: the reply must not wait for the lookup, so its timing cannot show whether
        // the account exists.
        var rig = new PasswordResetRig(runWorkInline: false) { EmailLookupGate = new(TaskCreationOptions.RunContinuationsAsynchronously) };
        Task<bool> mail = rig.MailSent.Task;

        try
        {
            Task<OASISResult<string>> call = useAsync
                ? rig.Manager.ForgotPasswordAsync(PasswordResetRig.Email)
                : Task.Run(() => rig.Manager.ForgotPassword(PasswordResetRig.Email));

            Assert.Same(call, await Task.WhenAny(call, Task.Delay(TimeSpan.FromSeconds(5))));
            Assert.False((await call).IsError, (await call).Message);
            Assert.Empty(rig.Mails);
        }
        finally
        {
            rig.EmailLookupGate.TrySetResult(true);
        }

        Assert.Same(mail, await Task.WhenAny(mail, Task.Delay(TimeSpan.FromSeconds(30))));
        Assert.Single(rig.Mails);
    }

    [Fact]
    public async Task RepeatRequestsWithinTwoMinutesNeitherReplaceTheTokenNorSendMail()
    {
        var rig = new PasswordResetRig();
        var firstReply = await rig.ForgotAsync(true);
        Assert.Single(rig.Mails);
        string first = PasswordResetRig.TokenFrom(rig.Mails[0].Html);
        string storedFirst = rig.Stored.ResetToken;
        DateTime? expiresFirst = rig.Stored.ResetTokenExpires;

        var again = await rig.ForgotAsync(true);
        var andAgain = await rig.ForgotAsync(false);

        Assert.Single(rig.Mails);
        Assert.Equal(storedFirst, rig.Stored.ResetToken);
        Assert.Equal(expiresFirst, rig.Stored.ResetTokenExpires);
        foreach (var reply in new[] { again, andAgain })
        {
            Assert.Equal(firstReply.IsError, reply.IsError);
            Assert.Equal(firstReply.Message, reply.Message);
            Assert.Equal(firstReply.Result, reply.Result);
        }
        Assert.False(rig.Manager.ValidateResetToken(first).IsError);

        // Once the cooldown has passed (the token was issued three minutes ago), a request replaces the token and the earlier
        // one stops working.
        rig.Edit(avatar => avatar.ResetTokenExpires = DateTime.UtcNow.AddMinutes(60 - 3));
        string second = await rig.RequestTokenAsync();

        Assert.Equal(2, rig.Mails.Count);
        Assert.NotEqual(first, second);
        Assert.True(rig.Manager.ValidateResetToken(first).IsError);
        Assert.False(rig.Manager.ValidateResetToken(second).IsError);
    }

    [Fact]
    public async Task OnlyTheHashOfTheTokenIsStoredAndTheLinkCarriesOnlyTheToken()
    {
        var rig = new PasswordResetRig();
        string token = await rig.RequestTokenAsync("https://oportal.oasisomniverse.one/reset-password.html");
        IAvatar stored = rig.Stored;

        Assert.Equal(PasswordResetRig.Sha256Hex(token), stored.ResetToken);
        Assert.DoesNotContain(token, stored.ResetToken);
        Assert.Equal(PasswordResetRig.Email, rig.Mails[0].To);
        Assert.All(PasswordResetRig.LinksFrom(rig.Mails[0].Html), link =>
            Assert.Equal("https://oportal.oasisomniverse.one/reset-password.html?token=" + Uri.EscapeDataString(token), link));
        Assert.DoesNotContain(stored.ResetToken, rig.Mails[0].Html);
    }

    [Fact]
    public void TheTokenHashIsTheLowercaseSha256HexAndComparesInConstantTime()
    {
        Assert.Equal(PasswordResetRig.Sha256Hex("a token"), PasswordResetTokenHash.Of("a token"));
        Assert.Null(PasswordResetTokenHash.Of(null));
        Assert.Null(PasswordResetTokenHash.Of(""));
        Assert.True(PasswordResetTokenHash.Matches(PasswordResetTokenHash.Of("a token"), PasswordResetTokenHash.Of("a token")));
        Assert.False(PasswordResetTokenHash.Matches(PasswordResetTokenHash.Of("a token"), PasswordResetTokenHash.Of("b token")));
        Assert.False(PasswordResetTokenHash.Matches(null, null));
        Assert.False(PasswordResetTokenHash.Matches("", ""));
        Assert.False(PasswordResetTokenHash.Matches("abc", "abcd"));
    }

    [Theory, InlineData(true), InlineData(false)]
    public async Task AResetTokenWorksOnceAndForOneHour(bool useAsync)
    {
        var rig = new PasswordResetRig();
        DateTime before = DateTime.UtcNow;
        string token = await rig.RequestTokenAsync(useAsync: useAsync);
        DateTime after = DateTime.UtcNow;

        DateTime expires = rig.Stored.ResetTokenExpires!.Value;
        Assert.InRange(expires, before.AddMinutes(60), after.AddMinutes(60));

        var reset = await rig.ResetAsync(useAsync, token, null, "a-new-password-1");
        Assert.False(reset.IsError, reset.Message);
        Assert.True(rig.StoredPasswordIs("a-new-password-1"));
        Assert.Null(rig.Stored.ResetToken);
        Assert.Null(rig.Stored.ResetTokenExpires);

        var reused = await rig.ResetAsync(useAsync, token, null, "a-new-password-2");
        Assert.True(reused.IsError);
        Assert.Equal(PasswordResetRig.InvalidTokenMessage, reused.Message);
        Assert.True(rig.StoredPasswordIs("a-new-password-1"));

        // An expired token is refused by both the check and the reset.
        string next = await rig.RequestTokenAsync(useAsync: useAsync);
        rig.Edit(avatar => avatar.ResetTokenExpires = DateTime.UtcNow.AddSeconds(-1));

        var validated = rig.Manager.ValidateResetToken(next);
        Assert.True(validated.IsError);
        Assert.Equal(PasswordResetRig.InvalidTokenMessage, validated.Message);
        var expired = await rig.ResetAsync(useAsync, next, null, "a-new-password-3");
        Assert.True(expired.IsError);
        Assert.Equal(PasswordResetRig.InvalidTokenMessage, expired.Message);
        Assert.True(rig.StoredPasswordIs("a-new-password-1"));
    }

    [Theory, InlineData(true), InlineData(false)]
    public async Task AResetTokenWithNoExpiryIsRefusedByTheCheckAndTheReset(bool useAsync)
    {
        var rig = new PasswordResetRig();
        string token = await rig.RequestTokenAsync();
        rig.Edit(avatar => avatar.ResetTokenExpires = null);

        var validated = rig.Manager.ValidateResetToken(token);
        Assert.True(validated.IsError);
        Assert.Equal(PasswordResetRig.InvalidTokenMessage, validated.Message);

        var reset = await rig.ResetAsync(useAsync, token, null, "a-new-password-1");
        Assert.True(reset.IsError);
        Assert.Equal(PasswordResetRig.InvalidTokenMessage, reset.Message);
        Assert.True(rig.StoredPasswordIs(PasswordResetRig.Password));
    }

    [Theory, InlineData(true), InlineData(false)]
    public async Task EveryUnusableTokenGetsTheSameMessageWithNoProviderText(bool useAsync)
    {
        var rig = new PasswordResetRig();
        await rig.RequestTokenAsync();

        foreach (string? token in new[] { "not-a-token", "", null })
        {
            Assert.Equal(PasswordResetRig.InvalidTokenMessage, rig.Manager.ValidateResetToken(token!).Message);
            Assert.Equal(PasswordResetRig.InvalidTokenMessage, (await rig.ResetAsync(useAsync, token, null, "a-new-password-1")).Message);
        }

        rig.ResetLookupFailure = "fixture store refused the connection";
        var validated = rig.Manager.ValidateResetToken("any-token");
        var reset = await rig.ResetAsync(useAsync, "any-token", null, "a-new-password-1");

        foreach (var reply in new[] { validated, reset })
        {
            Assert.True(reply.IsError);
            Assert.Equal(PasswordResetRig.InvalidTokenMessage, reply.Message);
            Assert.DoesNotContain("fixture", reply.DetailedMessage ?? "", StringComparison.OrdinalIgnoreCase);
            Assert.Null(reply.Exception);
        }

        Assert.True(rig.StoredPasswordIs(PasswordResetRig.Password));
    }

    [Theory]
    [InlineData("password", true)]
    [InlineData("password", false)]
    [InlineData("email", true)]
    [InlineData("email", false)]
    public async Task ChangingThePasswordOrEmailCancelsAPendingReset(string change, bool useAsync)
    {
        var rig = new PasswordResetRig();
        string token = await rig.RequestTokenAsync();

        IAvatar edited = rig.Stored;
        if (change == "password")
            edited.Password = "another-password-2";
        else
            edited.Email = "moved@example.invalid";

        var saved = useAsync ? await rig.Manager.SaveAvatarAsync(edited) : rig.Manager.SaveAvatar(edited);
        Assert.False(saved.IsError, saved.Message);

        Assert.Null(rig.Stored.ResetToken);
        Assert.Null(rig.Stored.ResetTokenExpires);
        Assert.True(rig.Manager.ValidateResetToken(token).IsError);
        Assert.True((await rig.ResetAsync(useAsync, token, null, "a-new-password-1")).IsError);
    }

    [Theory, InlineData(true), InlineData(false)]
    public async Task AnyOtherProfileSaveKeepsThePendingReset(bool useAsync)
    {
        var rig = new PasswordResetRig();
        string token = await rig.RequestTokenAsync();

        IAvatar edited = rig.Stored;
        edited.FirstName = "Renamed";
        var saved = useAsync ? await rig.Manager.SaveAvatarAsync(edited) : rig.Manager.SaveAvatar(edited);
        Assert.False(saved.IsError, saved.Message);

        Assert.Equal(PasswordResetRig.Sha256Hex(token), rig.Stored.ResetToken);
        Assert.False(rig.Manager.ValidateResetToken(token).IsError);
    }

    [Theory, InlineData(true), InlineData(false)]
    public async Task TheOldPasswordIsNotCheckedOnAReset(bool useAsync)
    {
        var rig = new PasswordResetRig();
        string token = await rig.RequestTokenAsync();

        var reset = await rig.ResetAsync(useAsync, token, "not-the-old-password", "a-new-password-1");

        Assert.False(reset.IsError, reset.Message);
        Assert.True(rig.StoredPasswordIs("a-new-password-1"));
    }

    [Theory]
    [InlineData("abc", true)]
    [InlineData("12345", false)]
    [InlineData("", true)]
    [InlineData("     ", false)]
    [InlineData(null, true)]
    public async Task AResetNeedsAPasswordOfAtLeastSixCharacters(string? newPassword, bool useAsync)
    {
        var rig = new PasswordResetRig();
        string token = await rig.RequestTokenAsync();

        var refused = await rig.ResetAsync(useAsync, token, null, newPassword);

        Assert.True(refused.IsError);
        Assert.Contains("6 characters", refused.Message);
        Assert.True(rig.StoredPasswordIs(PasswordResetRig.Password));
        Assert.False(rig.Manager.ValidateResetToken(token).IsError);

        var accepted = await rig.ResetAsync(useAsync, token, null, "abcdef");
        Assert.False(accepted.IsError, accepted.Message);
        Assert.True(rig.StoredPasswordIs("abcdef"));
    }

    [Theory, InlineData(true), InlineData(false)]
    public async Task AResetEndsEveryEarlierSession(bool useAsync)
    {
        var rig = new PasswordResetRig();
        string token = await rig.RequestTokenAsync();

        var reset = await rig.ResetAsync(useAsync, token, null, "a-new-password-1");

        Assert.False(reset.IsError, reset.Message);
        Assert.All(rig.Stored.RefreshTokens, refresh => Assert.False(refresh.IsActive));
        Assert.True(rig.Stored.MetaData.ContainsKey("oasis_session_revoked_before_utc"));
        Assert.False(rig.Stored.MetaData.ContainsKey(IssuedKey));
    }
}
