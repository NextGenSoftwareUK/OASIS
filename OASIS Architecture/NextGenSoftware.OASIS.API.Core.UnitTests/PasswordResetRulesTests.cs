using System.Globalization;
using NextGenSoftware.OASIS.API.Core.Enums;
using NextGenSoftware.OASIS.API.Core.Helpers;
using NextGenSoftware.OASIS.API.Core.Holons;
using NextGenSoftware.OASIS.API.Core.Interfaces;
using NextGenSoftware.OASIS.API.Core.Managers;
using NextGenSoftware.OASIS.API.Core.Objects;
using NextGenSoftware.OASIS.Common;
using NextGenSoftware.Utilities;
using Xunit;

namespace NextGenSoftware.OASIS.API.Core.UnitTests;

/// <summary>
/// The reset rules that hold whatever a caller writes or the node is configured with: the cooldown comes from the stored
/// expiry alone, only the reset flow writes the reset fields, a node without an Email section still answers, the account
/// work runs on the provider of the request and is bounded, an unknown account is a normal (unlogged) answer on the real
/// Legacy load path, the default link is a checked https page, search results carry no reset state and stored times are
/// read as UTC whatever their kind.
/// </summary>
[Xunit.Collection("EmailManager")] // EmailManager is static: these must not run in parallel
public class PasswordResetRulesTests
{
    private const string IssuedKey = "oasis_password_reset_issued_utc";

    // ── The cooldown comes from the protected expiry, never from MetaData ─────────────────────────────

    [Theory, InlineData(true), InlineData(false)]
    public async Task AFutureIssueTimeInMetaDataDoesNotBlockAReset(bool useAsync)
    {
        var rig = new PasswordResetRig();
        await rig.RequestTokenAsync(useAsync: useAsync);

        // Three minutes later the account holder's REST update (a MetaData merge, which keeps the stored token) writes an
        // issue time fifty years ahead. The cooldown is over, so a new request is served.
        rig.Edit(avatar =>
        {
            avatar.ResetTokenExpires = DateTime.UtcNow.AddMinutes(60 - 3);
            avatar.MetaData[IssuedKey] = DateTime.UtcNow.AddYears(50).ToString("O", CultureInfo.InvariantCulture);
        });

        await rig.RequestTokenAsync(useAsync: useAsync);

        Assert.Equal(2, rig.Mails.Count);
    }

    [Theory, InlineData(true), InlineData(false)]
    public async Task AGarbageIssueTimeInMetaDataDoesNotDisableTheCooldown(bool useAsync)
    {
        var rig = new PasswordResetRig();
        string first = await rig.RequestTokenAsync(useAsync: useAsync);
        rig.Edit(avatar => avatar.MetaData[IssuedKey] = "not a time");

        var again = await rig.ForgotAsync(useAsync);

        Assert.False(again.IsError);
        Assert.Single(rig.Mails);
        Assert.False(rig.Manager.ValidateResetToken(first).IsError);
        Assert.False(rig.Stored.MetaData.ContainsKey(IssuedKey) && rig.Stored.MetaData[IssuedKey]?.ToString() != "not a time");
    }

    [Theory, InlineData(true), InlineData(false)]
    public async Task TheCooldownRunsFromTheExpiryMinusTheLifetime(bool useAsync)
    {
        var rig = new PasswordResetRig();
        await rig.RequestTokenAsync(useAsync: useAsync);

        // Issued one minute ago: still held back.
        rig.Edit(avatar => avatar.ResetTokenExpires = DateTime.UtcNow.AddMinutes(60 - 1));
        await rig.ForgotAsync(useAsync);
        Assert.Single(rig.Mails);

        // Issued three minutes ago: a new token is sent.
        rig.Edit(avatar => avatar.ResetTokenExpires = DateTime.UtcNow.AddMinutes(60 - 3));
        await rig.RequestTokenAsync(useAsync: useAsync);
        Assert.Equal(2, rig.Mails.Count);
    }

    [Theory, InlineData(true), InlineData(false)]
    public async Task AnExpiryLaterThanAFreshTokensNeverBlocksARequest(bool useAsync)
    {
        var rig = new PasswordResetRig();
        rig.Edit(avatar =>
        {
            avatar.ResetToken = PasswordResetRig.Sha256Hex("forged");
            avatar.ResetTokenExpires = DateTime.UtcNow.AddDays(10);
        });

        string token = await rig.RequestTokenAsync(useAsync: useAsync);

        Assert.Single(rig.Mails);
        Assert.False(rig.Manager.ValidateResetToken(token).IsError);
        Assert.True(rig.Manager.ValidateResetToken("forged").IsError);
    }

    // ── Only the reset flow writes the reset fields ──────────────────────────────────────────────────

    [Theory, InlineData(true), InlineData(false)]
    public async Task ASaveCannotSetResetFieldsOnAnAccountWithNoPendingReset(bool useAsync)
    {
        var rig = new PasswordResetRig();
        IAvatar edited = rig.Stored;
        edited.ResetToken = PasswordResetRig.Sha256Hex("chosen-token");
        edited.ResetTokenExpires = DateTime.UtcNow.AddMinutes(30);

        var saved = useAsync ? await rig.Manager.SaveAvatarAsync(edited) : rig.Manager.SaveAvatar(edited);

        Assert.False(saved.IsError, saved.Message);
        Assert.Null(rig.Stored.ResetToken);
        Assert.Null(rig.Stored.ResetTokenExpires);
        Assert.True(rig.Manager.ValidateResetToken("chosen-token").IsError);
        Assert.True((await rig.ResetAsync(useAsync, "chosen-token", null, "a-new-password-1")).IsError);
        Assert.True(rig.StoredPasswordIs(PasswordResetRig.Password));
    }

    [Theory, InlineData(true), InlineData(false)]
    public async Task ASaveThatCarriesNoResetFieldsKeepsAPendingReset(bool useAsync)
    {
        var rig = new PasswordResetRig();
        string token = await rig.RequestTokenAsync(useAsync: useAsync);
        string storedHash = rig.Stored.ResetToken!;

        // A client rebuilt the avatar from a reply, and replies never carry the reset fields.
        IAvatar rebuilt = rig.Stored;
        rebuilt.FirstName = "Renamed";
        rebuilt.ResetToken = null;
        rebuilt.ResetTokenExpires = null;
        var saved = useAsync ? await rig.Manager.SaveAvatarAsync(rebuilt) : rig.Manager.SaveAvatar(rebuilt);

        Assert.False(saved.IsError, saved.Message);
        Assert.Equal("Renamed", rig.Stored.FirstName);
        Assert.Equal(storedHash, rig.Stored.ResetToken);
        Assert.False(rig.Manager.ValidateResetToken(token).IsError);
    }

    private const string CutoffKey = "oasis_session_revoked_before_utc";

    [Theory, InlineData(true), InlineData(false)]
    public async Task ASaveCannotForgeTheSessionRevocationCutoff(bool useAsync)
    {
        var rig = new PasswordResetRig();
        IAvatar edited = rig.Stored;
        edited.MetaData[CutoffKey] = DateTime.UtcNow.AddYears(1).ToString("O", CultureInfo.InvariantCulture);

        var saved = useAsync ? await rig.Manager.SaveAvatarAsync(edited) : rig.Manager.SaveAvatar(edited);

        Assert.False(saved.IsError, saved.Message);
        Assert.False(rig.Stored.MetaData.ContainsKey(CutoffKey));
    }

    [Theory, InlineData(true), InlineData(false)]
    public async Task ASaveCannotChangeOrClearAStoredSessionRevocationCutoff(bool useAsync)
    {
        var rig = new PasswordResetRig();
        string cutoff = DateTime.UtcNow.AddHours(-1).ToString("O", CultureInfo.InvariantCulture);
        rig.Edit(avatar => avatar.MetaData[CutoffKey] = cutoff);

        IAvatar changed = rig.Stored;
        changed.MetaData[CutoffKey] = DateTime.UtcNow.AddYears(1).ToString("O", CultureInfo.InvariantCulture);
        Assert.False((useAsync ? await rig.Manager.SaveAvatarAsync(changed) : rig.Manager.SaveAvatar(changed)).IsError);
        Assert.Equal(cutoff, rig.Stored.MetaData[CutoffKey]?.ToString());

        IAvatar cleared = rig.Stored;
        cleared.MetaData.Remove(CutoffKey);
        Assert.False((useAsync ? await rig.Manager.SaveAvatarAsync(cleared) : rig.Manager.SaveAvatar(cleared)).IsError);
        Assert.Equal(cutoff, rig.Stored.MetaData[CutoffKey]?.ToString());
    }

    [Theory, InlineData(true), InlineData(false)]
    public async Task AResetSaveRemovesTheUnusedIssueTimeKey(bool useAsync)
    {
        var rig = new PasswordResetRig();
        rig.Edit(avatar => avatar.MetaData[IssuedKey] = DateTime.UtcNow.ToString("O", CultureInfo.InvariantCulture));

        await rig.RequestTokenAsync(useAsync: useAsync);

        Assert.False(rig.Stored.MetaData.ContainsKey(IssuedKey));
    }

    [Theory, InlineData(true), InlineData(false)]
    public async Task ASaveCannotReplaceOrExtendAPendingReset(bool useAsync)
    {
        var rig = new PasswordResetRig();
        string token = await rig.RequestTokenAsync(useAsync: useAsync);
        IAvatar before = rig.Stored;

        IAvatar edited = rig.Stored;
        edited.FirstName = "Renamed";
        edited.ResetToken = PasswordResetRig.Sha256Hex("chosen-token");
        edited.ResetTokenExpires = DateTime.UtcNow.AddDays(10);
        var saved = useAsync ? await rig.Manager.SaveAvatarAsync(edited) : rig.Manager.SaveAvatar(edited);

        Assert.False(saved.IsError, saved.Message);
        Assert.Equal("Renamed", rig.Stored.FirstName);
        Assert.Equal(before.ResetToken, rig.Stored.ResetToken);
        Assert.Equal(before.ResetTokenExpires, rig.Stored.ResetTokenExpires);
        Assert.False(rig.Manager.ValidateResetToken(token).IsError);
        Assert.True(rig.Manager.ValidateResetToken("chosen-token").IsError);
    }

    [Theory, InlineData(true), InlineData(false)]
    public async Task ANewAvatarIsSavedWithoutAnyResetFieldsItCarries(bool useAsync)
    {
        var rig = new PasswordResetRig();
        var fresh = new Avatar
        {
            Id = Guid.NewGuid(), Email = "fresh@example.invalid", Username = "fresh", FirstName = "Fre", LastName = "Sh",
            Password = "fixture-password-2", AvatarType = new EnumValue<AvatarType>(AvatarType.User), CreatedDate = DateTime.UtcNow,
            ResetToken = PasswordResetRig.Sha256Hex("chosen-token"), ResetTokenExpires = DateTime.UtcNow.AddMinutes(30)
        };

        var saved = useAsync ? await rig.Manager.SaveAvatarAsync(fresh) : rig.Manager.SaveAvatar(fresh);

        Assert.False(saved.IsError, saved.Message);
        IAvatar? stored = rig.StoredById(fresh.Id);
        Assert.NotNull(stored);
        Assert.Null(stored!.ResetToken);
        Assert.Null(stored.ResetTokenExpires);
    }

    // ── A DNA with no Email section ──────────────────────────────────────────────────────────────────

    [Theory, InlineData(true), InlineData(false)]
    public async Task ForgotPasswordAnswersOnANodeWithNoEmailSection(bool useAsync)
    {
        var rig = new PasswordResetRig(configureDna: dna => dna.OASIS.Email = null);

        // No list approves no return page ...
        var refused = await rig.ForgotAsync(useAsync, PasswordResetRig.Email, "https://oportal.oasisomniverse.one/reset-password.html");
        Assert.True(refused.IsError);
        Assert.Equal(PasswordResetRig.UnapprovedReturnUrlMessage, refused.Message);
        Assert.Empty(rig.Mails);

        // ... and the default page comes from the live OASIS site.
        string token = await rig.RequestTokenAsync(useAsync: useAsync);
        Assert.All(PasswordResetRig.LinksFrom(rig.Mails[0].Html), link =>
            Assert.Equal("https://oportal.oasisomniverse.one/reset-password.html?token=" + Uri.EscapeDataString(token), link));
    }

    // ── The account work: the provider of the request, a bound, and a way to wait for it ─────────────

    [Fact]
    public async Task TheAccountWorkRunsOnTheProviderOfTheRequest()
    {
        // The node's own provider holds no account; the account is on the provider this request activated.
        var node = new PasswordResetRig(storeAccount: false) { WorkStartGate = new(TaskCreationOptions.RunContinuationsAsynchronously) };
        var holder = new PasswordResetRig();
        IOASISStorageProvider requested = node.AddProvider(ProviderType.SQLLiteDBOASIS, holder);
        Assert.False(node.Routing.SetAndActivateCurrentStorageProvider(requested).IsError);

        var reply = await node.Manager.ForgotPasswordAsync(PasswordResetRig.Email);

        // Another request switches the node back before the work runs.
        Assert.False(node.Routing.SetAndActivateCurrentStorageProvider(node.Provider).IsError);
        node.WorkStartGate.TrySetResult(true);
        await node.SettleAsync();

        Assert.False(reply.IsError, reply.Message);
        Assert.Single(node.Mails);
        Assert.Equal(PasswordResetRig.Sha256Hex(PasswordResetRig.TokenFrom(node.Mails[0].Html)), holder.Stored.ResetToken);
    }

    [Fact]
    public async Task RequestsBeyondTheLimitAreDroppedWithTheSameReplyAndNoEmailInTheLog()
    {
        const int limit = 32; // AvatarManager.MaxPendingPasswordResets
        var rig = new PasswordResetRig { WorkStartGate = new(TaskCreationOptions.RunContinuationsAsynchronously) };
        var replies = new List<OASISResult<string>>();

        using (var log = PasswordResetRig.CaptureErrors())
        {
            for (int i = 0; i < limit + 1; i++)
                replies.Add(await rig.Manager.ForgotPasswordAsync($"nobody-{i}@example.invalid"));

            rig.WorkStartGate.TrySetResult(true);
            await rig.SettleAsync();

            Assert.Contains(log.Lines, line => line.Contains("request was dropped", StringComparison.Ordinal));
            Assert.DoesNotContain(log.Lines, line => line.Contains(PasswordResetRig.Email, StringComparison.OrdinalIgnoreCase));
        }

        Assert.Equal(limit, rig.EmailLookups);
        Assert.True(AvatarManager.DroppedPasswordResetCount >= 1);
        Assert.All(replies, reply =>
        {
            Assert.False(reply.IsError);
            Assert.Equal(replies[0].Message, reply.Message);
            Assert.Equal(replies[0].Result, reply.Result);
        });

        // Once the work has finished there is room again.
        rig.WorkStartGate = null;
        await rig.ForgotAsync(true);
        Assert.Equal(limit + 1, rig.EmailLookups);
    }

    [Fact]
    public async Task OneAddressTakesOneSlotSoItCannotCrowdOutARealRequest()
    {
        const int limit = 32; // AvatarManager.MaxPendingPasswordResets
        var rig = new PasswordResetRig { WorkStartGate = new(TaskCreationOptions.RunContinuationsAsynchronously) };

        for (int i = 0; i < limit; i++)
            await rig.Manager.ForgotPasswordAsync("invented@example.invalid");
        await rig.Manager.ForgotPasswordAsync(PasswordResetRig.Email);

        rig.WorkStartGate.TrySetResult(true);
        await rig.SettleAsync();

        Assert.Equal(2, rig.EmailLookups);       // the invented address once, the real account once
        Assert.Single(rig.Mails);
    }

    [Fact]
    public async Task AStepThatHangsFreesItsSlot()
    {
        var rig = new PasswordResetRig(runWorkInline: false) { EmailLookupGate = new(TaskCreationOptions.RunContinuationsAsynchronously) };
        rig.Manager.PasswordResetWorkTimeout = TimeSpan.FromMilliseconds(200);

        using var log = PasswordResetRig.CaptureErrors();
        await rig.Manager.ForgotPasswordAsync(PasswordResetRig.Email);

        Assert.Equal(0, await rig.Manager.DrainPendingPasswordResetsAsync(TimeSpan.FromSeconds(10)));
        Assert.Contains(log.Lines, line => line.Contains("did not finish within", StringComparison.Ordinal));
        rig.EmailLookupGate.TrySetResult(true);
    }

    [Fact]
    public async Task StoppingWaitsForPendingWorkAndCountsWhatItAbandons()
    {
        var rig = new PasswordResetRig(runWorkInline: false) { EmailLookupGate = new(TaskCreationOptions.RunContinuationsAsynchronously) };
        await rig.Manager.ForgotPasswordAsync(PasswordResetRig.Email);

        using (var log = PasswordResetRig.CaptureErrors())
        {
            Assert.Equal(1, await rig.Manager.DrainPendingPasswordResetsAsync(TimeSpan.FromMilliseconds(150)));
            Assert.Contains(log.Lines, line => line.Contains("1 reset request(s)", StringComparison.Ordinal));
        }

        Task<int> drain = rig.Manager.DrainPendingPasswordResetsAsync(TimeSpan.FromSeconds(30));
        rig.EmailLookupGate.TrySetResult(true);
        Assert.Equal(0, await drain);
        Assert.Single(rig.Mails);
    }

    [Fact]
    public async Task AHostStopWaitsForEveryManagersPendingWork()
    {
        var first = new PasswordResetRig(runWorkInline: false) { EmailLookupGate = new(TaskCreationOptions.RunContinuationsAsynchronously) };
        var second = new PasswordResetRig(runWorkInline: false) { EmailLookupGate = new(TaskCreationOptions.RunContinuationsAsynchronously) };
        await first.Manager.ForgotPasswordAsync(PasswordResetRig.Email);
        await second.Manager.ForgotPasswordAsync(PasswordResetRig.Email);

        Task<int> stopping = AvatarManager.DrainPendingPasswordResetsForProcessAsync(TimeSpan.FromSeconds(30));
        Assert.NotSame(stopping, await Task.WhenAny(stopping, Task.Delay(200)));
        first.EmailLookupGate.TrySetResult(true);
        second.EmailLookupGate.TrySetResult(true);

        Assert.Equal(0, await stopping);
        Assert.Single(first.Mails);
        Assert.Single(second.Mails);
    }

    [Fact]
    public async Task InProcessCallersCanWaitForThePendingResetEmail()
    {
        var rig = new PasswordResetRig(runWorkInline: false) { EmailLookupGate = new(TaskCreationOptions.RunContinuationsAsynchronously) };
        await rig.Manager.ForgotPasswordAsync(PasswordResetRig.Email);

        Task waiting = rig.Manager.WaitForPendingPasswordResetsAsync();
        Assert.NotSame(waiting, await Task.WhenAny(waiting, Task.Delay(200)));
        Assert.Empty(rig.Mails);

        rig.EmailLookupGate.TrySetResult(true);
        Assert.Same(waiting, await Task.WhenAny(waiting, Task.Delay(TimeSpan.FromSeconds(30))));
        Assert.Single(rig.Mails);
        Assert.True(rig.Manager.WaitForPendingPasswordResetsAsync().IsCompleted);
    }

    // ── A missing avatar on the real Legacy load path ────────────────────────────────────────────────

    public static TheoryData<string, bool> Lookups => new()
    {
        { "id", true }, { "id", false }, { "email", true }, { "email", false }, { "username", true }, { "username", false }
    };

    private static async Task<OASISResult<IAvatar>> LookUpMissing(PasswordResetRig rig, string by, bool useAsync) => by switch
    {
        "id" => useAsync ? await rig.Manager.LoadAvatarAsync(Guid.NewGuid()) : rig.Manager.LoadAvatar(Guid.NewGuid()),
        "email" => useAsync ? await rig.Manager.LoadAvatarByEmailAsync("nobody@example.invalid") : rig.Manager.LoadAvatarByEmail("nobody@example.invalid"),
        _ => useAsync ? await rig.Manager.LoadAvatarAsync("nobody") : rig.Manager.LoadAvatar("nobody")
    };

    [Theory, MemberData(nameof(Lookups))]
    public async Task AMissingAvatarIsReportedAsRecordNotFound(string by, bool useAsync)
    {
        // The Mongo answer (no avatar, RecordNotFound) and a plain empty answer both mean the avatar does not exist.
        foreach (Func<OASISResult<IAvatar>> miss in new Func<OASISResult<IAvatar>>[]
                 {
                     () => new OASISResult<IAvatar> { ErrorCode = OASISResultErrorCodes.RecordNotFound },
                     () => new OASISResult<IAvatar>(),
                     () => new OASISResult<IAvatar> { IsError = true, ErrorCode = OASISResultErrorCodes.RecordNotFound, Message = "Avatar not found." }
                 })
        {
            var rig = new PasswordResetRig { MissAnswer = miss };
            var result = await LookUpMissing(rig, by, useAsync);

            Assert.True(result.IsError);
            Assert.Null(result.Result);
            Assert.Equal(OASISResultErrorCodes.RecordNotFound, result.ErrorCode);
        }
    }

    [Theory, MemberData(nameof(Lookups))]
    public async Task AProviderFailureIsNotReportedAsRecordNotFound(string by, bool useAsync)
    {
        var rig = new PasswordResetRig { MissAnswer = () => new OASISResult<IAvatar> { IsError = true, Message = "fixture store refused the connection" } };
        var result = await LookUpMissing(rig, by, useAsync);

        Assert.True(result.IsError);
        Assert.NotEqual(OASISResultErrorCodes.RecordNotFound, result.ErrorCode);
    }

    [Theory, InlineData(true), InlineData(false)]
    public async Task AnUnknownEmailIsANormalAnswerAndIsNotLogged(bool useAsync)
    {
        string unknown = $"nobody-{Guid.NewGuid():N}@example.invalid";
        var rig = new PasswordResetRig();

        using var log = PasswordResetRig.CaptureErrors();
        var reply = await rig.ForgotAsync(useAsync, unknown);

        Assert.False(reply.IsError);
        Assert.Empty(rig.Mails);
        Assert.DoesNotContain(log.Lines, line => line.Contains(unknown, StringComparison.OrdinalIgnoreCase));
    }

    [Theory, InlineData(true), InlineData(false)]
    public async Task AFailedLookupIsLoggedWithoutTheEmailAddress(bool useAsync)
    {
        string email = $"holder-{Guid.NewGuid():N}@example.invalid";
        var rig = new PasswordResetRig { EmailLookupFailure = "fixture store refused the connection" };

        using var log = PasswordResetRig.CaptureErrors();
        await rig.ForgotAsync(useAsync, email);

        var resetLines = log.Lines.Where(line => line.StartsWith("Forgot password:", StringComparison.Ordinal)).ToList();
        Assert.Contains(resetLines, line => line.Contains("lookup failed", StringComparison.Ordinal));
        Assert.DoesNotContain(resetLines, line => line.Contains(email, StringComparison.OrdinalIgnoreCase));
    }

    // ── The default link ─────────────────────────────────────────────────────────────────────────────

    [Theory]
    [InlineData("https://oasisweb4.one/#", "https://oasisweb4.one/reset-password.html")]       // the STAR template DNAs
    [InlineData("https://oportal.oasisomniverse.one", "https://oportal.oasisomniverse.one/reset-password.html")]
    [InlineData("https://Portal.Example.org/some/page?x=1#top", "https://portal.example.org/reset-password.html")]
    [InlineData("https://portal.example.org/", "https://portal.example.org/reset-password.html")]
    [InlineData(" https://portal.example.org ", "https://portal.example.org/reset-password.html")]
    public async Task TheDefaultLinkIsTheSitesHostPlusTheResetPage(string site, string page)
    {
        var rig = new PasswordResetRig(email => email.OASISWebSiteURL = site);
        string token = await rig.RequestTokenAsync();

        Assert.All(PasswordResetRig.LinksFrom(rig.Mails[0].Html), link => Assert.Equal(page + "?token=" + Uri.EscapeDataString(token), link));
    }

    [Theory]
    [InlineData("http://localhost:3000")]
    [InlineData("http://portal.example.org")]
    [InlineData("https://portal.example.org:8443")]
    [InlineData("https://portal.example.org:443")]
    [InlineData("https://user@portal.example.org")]
    [InlineData("https://%70ortal.example.org")]
    [InlineData("javascript:alert(1)")]
    [InlineData("not a web address")]
    public async Task AnUnusableSiteSendsNoEmailButGivesTheSameReply(string site)
    {
        var rig = new PasswordResetRig(email => email.OASISWebSiteURL = site);
        var expected = await new PasswordResetRig().ForgotAsync(true);

        using var log = PasswordResetRig.CaptureErrors();
        var reply = await rig.ForgotAsync(true);

        Assert.Equal(expected.IsError, reply.IsError);
        Assert.Equal(expected.Message, reply.Message);
        Assert.Equal(expected.Result, reply.Result);
        Assert.Empty(rig.Mails);
        Assert.Null(rig.Stored.ResetToken);
        Assert.Contains(log.Lines, line => line.Contains("OASISWebSiteURL", StringComparison.Ordinal));
    }

    // ── Search results ───────────────────────────────────────────────────────────────────────────────

    [Fact]
    public void SearchResultsCarryNoPendingReset()
    {
        var avatar = new Avatar
        {
            Id = Guid.NewGuid(), Email = "found@example.invalid", Username = "found",
            ResetToken = PasswordResetRig.Sha256Hex("token"), ResetTokenExpires = DateTime.UtcNow.AddMinutes(30)
        };

        IAvatar copy = SearchResultRedaction.Avatar(avatar);

        Assert.Null(copy.ResetToken);
        Assert.Null(copy.ResetTokenExpires);
        Assert.NotNull(avatar.ResetTokenExpires); // the provider's own object is not changed
    }

    // ── Stored times are read as UTC whatever their kind ─────────────────────────────────────────────

    private static DateTime AsKind(DateTime utc, DateTimeKind kind)
        => kind == DateTimeKind.Local ? utc.ToLocalTime() : DateTime.SpecifyKind(utc, kind);

    [Theory]
    [InlineData(DateTimeKind.Local, true)]
    [InlineData(DateTimeKind.Local, false)]
    [InlineData(DateTimeKind.Unspecified, true)]
    [InlineData(DateTimeKind.Unspecified, false)]
    public async Task AnExpiryOfAnyKindIsReadAsUtcByTheCheckAndTheReset(DateTimeKind kind, bool useAsync)
    {
        var rig = new PasswordResetRig();
        string token = await rig.RequestTokenAsync(useAsync: useAsync);

        rig.Edit(avatar => avatar.ResetTokenExpires = AsKind(DateTime.UtcNow.AddMinutes(-1), kind));
        Assert.True(rig.Manager.ValidateResetToken(token).IsError);
        Assert.True((await rig.ResetAsync(useAsync, token, null, "a-new-password-1")).IsError);

        rig.Edit(avatar => avatar.ResetTokenExpires = AsKind(DateTime.UtcNow.AddMinutes(30), kind));
        Assert.False(rig.Manager.ValidateResetToken(token).IsError);
        Assert.False((await rig.ResetAsync(useAsync, token, null, "a-new-password-1")).IsError);
    }

    [Theory]
    [InlineData(DateTimeKind.Local)]
    [InlineData(DateTimeKind.Unspecified)]
    public async Task TheCooldownReadsAnExpiryOfAnyKindAsUtc(DateTimeKind kind)
    {
        var rig = new PasswordResetRig();
        await rig.RequestTokenAsync();

        rig.Edit(avatar => avatar.ResetTokenExpires = AsKind(DateTime.UtcNow.AddMinutes(60 - 1), kind));
        await rig.ForgotAsync(true);
        Assert.Single(rig.Mails);

        rig.Edit(avatar => avatar.ResetTokenExpires = AsKind(DateTime.UtcNow.AddMinutes(60 - 3), kind));
        await rig.RequestTokenAsync();
        Assert.Equal(2, rig.Mails.Count);
    }

    [Fact]
    public void AsUtcConvertsLocalAndTreatsUnspecifiedAsUtc()
    {
        var utc = new DateTime(2026, 6, 1, 12, 0, 0, DateTimeKind.Utc);

        Assert.Equal(utc, AvatarManager.AsUtc(utc));
        Assert.Equal(DateTimeKind.Utc, AvatarManager.AsUtc(DateTime.SpecifyKind(utc, DateTimeKind.Unspecified)).Kind);
        Assert.Equal(utc, AvatarManager.AsUtc(DateTime.SpecifyKind(utc, DateTimeKind.Unspecified)));
        Assert.Equal(utc, AvatarManager.AsUtc(utc.ToLocalTime()));
        Assert.Equal(DateTimeKind.Utc, AvatarManager.AsUtc(utc.ToLocalTime()).Kind);
    }
}
