using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using NextGenSoftware.OASIS.API.DNA;
using NextGenSoftware.OASIS.API.Core.Interfaces;
using NextGenSoftware.OASIS.API.Core.Security.Mfa;
using NextGenSoftware.OASIS.Common;
using Xunit;

namespace NextGenSoftware.OASIS.API.Core.UnitTests;

public sealed class MfaTests
{
    private sealed class MemoryStore : IMfaStore
    {
        public int Calls; public readonly Dictionary<Guid, MfaRecord> Records = new(); public readonly Dictionary<string, MfaChallenge> Challenges = new(); public readonly List<MfaEvent> Events = new();
        /// <summary>While set, a record read returns what was stored at the moment of the read only once the gate opens, as a
        /// database read whose answer arrives after other requests have written.</summary>
        public Task Gate = Task.CompletedTask;
        /// <summary>Each operation runs as one step, as a database applies a single-document update, because requests released
        /// together by <see cref="Gate"/> continue on several threads at once.</summary>
        private readonly object _sync = new();
        private T Atomic<T>(Func<T> step) { lock (_sync) { Calls++; return step(); } }
        private Task Atomic(Action step) { lock (_sync) { Calls++; step(); } return Task.CompletedTask; }
        public async Task<MfaRecord> GetAsync(Guid id, CancellationToken c) { var snapshot = Atomic(() => Records.TryGetValue(id, out var r) ? Clone(r) : null); await Gate; return snapshot; }
        public Task SaveAsync(MfaRecord r, CancellationToken c) => Atomic(() => { var copy = Clone(r); if (Records.TryGetValue(r.AvatarId, out var had)) copy.LastStep = Math.Max(copy.LastStep, had.LastStep); Records[r.AvatarId] = copy; });
        public Task DeleteAsync(Guid id, CancellationToken c) => Atomic(() => { Records.Remove(id); });
        public Task SaveChallengeAsync(MfaChallenge ch, CancellationToken c) => Atomic(() => { Challenges[ch.Id] = ch; });
        public Task<MfaChallenge> GetChallengeAsync(string id, CancellationToken c) => Task.FromResult(Atomic(() => Challenges.TryGetValue(id, out var ch) ? ch : null));
        public Task<int> AddChallengeAttemptAsync(string id, CancellationToken c) => Task.FromResult(Atomic(() => Challenges.TryGetValue(id, out var ch) ? ++ch.Attempts : 0));
        public Task<bool> ConsumeChallengeAsync(string id, CancellationToken c) => Task.FromResult(Atomic(() => Challenges.Remove(id)));
        public Task<bool> ClaimStepAsync(Guid id, long step, CancellationToken c) => Task.FromResult(Atomic(() => { if (!Records.TryGetValue(id, out var r) || r.LastStep >= step) return false; r.LastStep = step; return true; }));
        public Task<bool> ClaimRecoveryCodeAsync(Guid id, string hash, CancellationToken c) => Task.FromResult(Atomic(() => Records.TryGetValue(id, out var r) && r.RecoveryHashes.Remove(hash)));
        public Task<int> AddFailedCodeAsync(Guid id, CancellationToken c) => Task.FromResult(Atomic(() => Records.TryGetValue(id, out var r) ? ++r.FailedCount : 0));
        public Task LockUntilAsync(Guid id, DateTime until, CancellationToken c) => Atomic(() => { if (Records.TryGetValue(id, out var r) && (r.LockedUntil == null || r.LockedUntil < until)) r.LockedUntil = until; });
        public Task ClearFailuresAsync(Guid id, DateTime now, CancellationToken c) => Atomic(() => { if (Records.TryGetValue(id, out var r)) { r.FailedCount = 0; r.LockedUntil = null; r.UpdatedAt = now; } });
        public Task AddEventAsync(MfaEvent e, CancellationToken c) => Atomic(() => { Events.Add(e); });
        public Task<IReadOnlyList<MfaEvent>> GetEventsAsync(Guid id, int l, CancellationToken c) => Task.FromResult<IReadOnlyList<MfaEvent>>(Atomic(() => Events.Where(e => e.AvatarId == id).ToList()));
        private static MfaRecord Clone(MfaRecord r) => new() { AvatarId = r.AvatarId, Enabled = r.Enabled, SecretCipher = r.SecretCipher, PendingSecretCipher = r.PendingSecretCipher, RecoveryHashes = r.RecoveryHashes.ToList(), LastStep = r.LastStep, FailedCount = r.FailedCount, LockedUntil = r.LockedUntil, UpdatedAt = r.UpdatedAt };
    }

    private static readonly Guid Avatar = Guid.NewGuid();
    private DateTime _now = new DateTime(2026, 11, 12, 10, 0, 0, DateTimeKind.Utc);

    private (MfaService Service, MemoryStore Store, MfaSettings Settings) Make(Action<MfaSettings> configure = null)
    {
        var settings = new MfaSettings { Enabled = true };
        configure?.Invoke(settings);
        var store = new MemoryStore();
        return (new MfaService(() => settings, store, "unit-test-secret", () => _now), store, settings);
    }

    private static byte[] SecretOf(string base32) => Totp.Base32Decode(base32);
    private string CodeNow(string base32) => Totp.Code(SecretOf(base32), Totp.Step(_now, 30));

    private async Task<(MfaService, MemoryStore, string Secret, List<string> Recovery)> Enrolled(Action<MfaSettings> configure = null)
    {
        var (service, store, _) = Make(configure);
        var enrolment = await service.BeginEnrolAsync(Avatar, "alice");
        var recovery = await service.ConfirmEnrolAsync(Avatar, CodeNow(enrolment.Secret));
        _now = _now.AddSeconds(31); // the enrolment code's step is used; move on
        return (service, store, enrolment.Secret, recovery);
    }

    // RFC 6238 Appendix B (SHA-1, secret "12345678901234567890", 8 digits)
    [Theory]
    [InlineData(59L, "94287082")]
    [InlineData(1111111109L, "07081804")]
    [InlineData(1234567890L, "89005924")]
    [InlineData(20000000000L, "65353130")]
    public void TotpMatchesTheRfc6238TestVectors(long seconds, string expected)
        => Assert.Equal(expected, Totp.Code(Encoding.ASCII.GetBytes("12345678901234567890"), seconds / 30, 8));

    [Fact] public void Base32RoundTrips() { var s = Totp.NewSecret(); Assert.Equal(s, Totp.Base32Decode(Totp.Base32Encode(s))); }

    [Fact]
    public async Task WhenOffNoSecondStepIsNeededAndTheStoreIsNeverTouched()
    {
        var store = new MemoryStore();
        var service = new MfaService(() => new MfaSettings(), store, "x");
        Assert.False(new MfaSettings().Enabled);
        Assert.False(await service.NeedsSecondStepAsync(Avatar, "app"));
        Assert.False((await service.VerifyAsync("anything", "123456", null)).Success);
        Assert.Equal(0, store.Calls);
    }

    [Fact]
    public async Task AvatarsWithoutMfaSignInExactlyAsBefore()
    {
        var (service, store, _) = Make();
        Assert.False(await service.NeedsSecondStepAsync(Avatar, "app"));
        Assert.Empty(store.Challenges);
    }

    [Fact]
    public async Task AppListLimitsWhichAppsAskForTheSecondStep()
    {
        var (service, _, secret, _) = await Enrolled(s => s.Apps = new() { "piper" });
        Assert.True(await service.NeedsSecondStepAsync(Avatar, "piper"));
        Assert.False(await service.NeedsSecondStepAsync(Avatar, "other"));
    }

    [Fact]
    public async Task EnrolConfirmThenChallengeVerifyIssuesAnIdentityOnce()
    {
        var (service, store, secret, recovery) = await Enrolled();
        Assert.Equal(10, recovery.Count);
        Assert.True(await service.NeedsSecondStepAsync(Avatar, null));
        var token = await service.CreateChallengeAsync(Avatar, "1.1.1.1");
        var ok = await service.VerifyAsync(token, CodeNow(secret), null);
        Assert.True(ok.Success); Assert.Equal(Avatar, ok.AvatarId);
        Assert.False((await service.VerifyAsync(token, CodeNow(secret), null)).Success); // challenge is single use
    }

    [Fact]
    public async Task SecretIsEncryptedAtRestAndRecoveryCodesAreHashed()
    {
        var (_, store, secret, recovery) = await Enrolled();
        var record = store.Records[Avatar];
        Assert.DoesNotContain(secret, record.SecretCipher);
        Assert.All(recovery, code => Assert.DoesNotContain(record.RecoveryHashes, h => h.Contains(code.Replace("-", ""))));
    }

    [Fact]
    public async Task WrongCodeFailsAndExpiredChallengeFails()
    {
        var (service, _, secret, _) = await Enrolled();
        var token = await service.CreateChallengeAsync(Avatar, null);
        Assert.False((await service.VerifyAsync(token, "000000", null)).Success);
        _now = _now.AddSeconds(301);
        Assert.False((await service.VerifyAsync(token, CodeNow(secret), null)).Success);
    }

    [Fact]
    public async Task ReusingACodeInTheSameStepIsReplayAndRejected()
    {
        var (service, _, secret, _) = await Enrolled();
        var code = CodeNow(secret);
        var t1 = await service.CreateChallengeAsync(Avatar, null);
        Assert.True((await service.VerifyAsync(t1, code, null)).Success);
        var t2 = await service.CreateChallengeAsync(Avatar, null);
        Assert.False((await service.VerifyAsync(t2, code, null)).Success);
    }

    [Fact]
    public async Task ChallengeDiesAfterTooManyWrongCodes()
    {
        var (service, store, secret, _) = await Enrolled(s => { s.MaxChallengeAttempts = 3; s.MaxFailedCodes = 99; });
        var token = await service.CreateChallengeAsync(Avatar, null);
        for (var i = 0; i < 3; i++) Assert.False((await service.VerifyAsync(token, "000000", null)).Success);
        Assert.False((await service.VerifyAsync(token, CodeNow(secret), null)).Success); // even the right code now
    }

    [Fact]
    public async Task ParallelWrongCodesCannotCheckMoreCodesThanTheChallengeAllows()
    {
        var (service, store, _, _) = await Enrolled(s => { s.MaxChallengeAttempts = 3; s.MaxFailedCodes = 99; });
        var token = await service.CreateChallengeAsync(Avatar, null);
        var gate = new TaskCompletionSource();
        store.Gate = gate.Task;
        var guesses = Enumerable.Range(0, 10).Select(i => service.VerifyAsync(token, (100000 + i).ToString(), null)).ToList();
        gate.SetResult();
        var results = await Task.WhenAll(guesses);

        Assert.DoesNotContain(results, r => r.Success);
        Assert.Equal(3, store.Events.Count(e => e.Kind == "verify-failed"));
        Assert.Equal(3, store.Records[Avatar].FailedCount);
    }

    [Fact]
    public async Task ParallelWrongCodesOnSeveralChallengesAreAllCountedTowardTheCooldown()
    {
        var (service, store, _, _) = await Enrolled(s => { s.MaxFailedCodes = 4; s.CooldownSeconds = 60; });
        var tokens = new List<string>();
        for (var i = 0; i < 6; i++) tokens.Add(await service.CreateChallengeAsync(Avatar, null));
        var gate = new TaskCompletionSource();
        store.Gate = gate.Task;
        var guesses = tokens.Select(token => service.VerifyAsync(token, "000000", null)).ToList();
        gate.SetResult();
        await Task.WhenAll(guesses);

        Assert.Equal(6, store.Records[Avatar].FailedCount);
        Assert.True(store.Records[Avatar].LockedUntil > _now);
    }

    [Fact]
    public async Task ACodeUsedOnTwoChallengesAtOnceSignsInOnlyOnce()
    {
        var (service, store, secret, _) = await Enrolled();
        var code = CodeNow(secret);
        var t1 = await service.CreateChallengeAsync(Avatar, null);
        var t2 = await service.CreateChallengeAsync(Avatar, null);
        var gate = new TaskCompletionSource();
        store.Gate = gate.Task;
        var both = new[] { service.VerifyAsync(t1, code, null), service.VerifyAsync(t2, code, null) };
        gate.SetResult();

        Assert.Single(await Task.WhenAll(both), r => r.Success);
    }

    [Fact]
    public async Task ARecoveryCodeUsedOnTwoChallengesAtOnceSignsInOnlyOnce()
    {
        var (service, store, _, recovery) = await Enrolled();
        var t1 = await service.CreateChallengeAsync(Avatar, null);
        var t2 = await service.CreateChallengeAsync(Avatar, null);
        var gate = new TaskCompletionSource();
        store.Gate = gate.Task;
        var both = new[] { service.VerifyAsync(t1, null, recovery[0]), service.VerifyAsync(t2, null, recovery[0]) };
        gate.SetResult();

        Assert.Single(await Task.WhenAll(both), r => r.Success);
        Assert.Equal(recovery.Count - 1, store.Records[Avatar].RecoveryHashes.Count);
    }

    [Fact]
    public async Task WithoutAnEncryptionSecretNothingIsEnrolled()
    {
        // An empty Security.SecretKey would give every node the same, public key for the stored secrets.
        foreach (var missing in new[] { null, "", "  " })
        {
            var service = new MfaService(() => new MfaSettings { Enabled = true }, new MemoryStore(), missing, () => _now);
            var error = await Assert.ThrowsAsync<InvalidOperationException>(() => service.BeginEnrolAsync(Avatar, "alice"));
            Assert.Contains("SecretKey", error.Message);
        }
    }

    [Fact]
    public async Task AvatarCooldownStartsAfterRepeatedWrongCodesAndEnds()
    {
        var (service, _, secret, _) = await Enrolled(s => { s.MaxFailedCodes = 2; s.CooldownSeconds = 60; s.MaxChallengeAttempts = 99; });
        var token = await service.CreateChallengeAsync(Avatar, null);
        await service.VerifyAsync(token, "000000", null); await service.VerifyAsync(token, "000000", null);
        var locked = await service.VerifyAsync(token, CodeNow(secret), null);
        Assert.False(locked.Success); Assert.Contains("Too many", locked.Error);
        _now = _now.AddSeconds(61);
        Assert.True((await service.VerifyAsync(token, CodeNow(secret), null)).Success);
    }

    [Fact]
    public async Task RecoveryCodeWorksOnceAndOnlyOnce()
    {
        var (service, _, _, recovery) = await Enrolled();
        var t1 = await service.CreateChallengeAsync(Avatar, null);
        var first = await service.VerifyAsync(t1, null, recovery[0]);
        Assert.True(first.Success); Assert.True(first.UsedRecoveryCode);
        var t2 = await service.CreateChallengeAsync(Avatar, null);
        Assert.False((await service.VerifyAsync(t2, null, recovery[0])).Success);
        Assert.True((await service.VerifyAsync(t2, null, recovery[1])).Success);
    }

    [Fact]
    public async Task DisableNeedsACodeAndRespectsTypesThatCannotDisable()
    {
        var (service, store, secret, _) = await Enrolled();
        await Assert.ThrowsAsync<UnauthorizedAccessException>(() => service.DisableAsync(Avatar, "000000", null, false));
        await Assert.ThrowsAsync<InvalidOperationException>(() => service.DisableAsync(Avatar, CodeNow(secret), null, true));
        await service.DisableAsync(Avatar, CodeNow(secret), null, false);
        Assert.False(store.Records.ContainsKey(Avatar));
        Assert.False(await service.NeedsSecondStepAsync(Avatar, null));
    }

    [Fact]
    public async Task AdministratorResetIsAuditedWithTheAdministratorId()
    {
        var (service, store, _, _) = await Enrolled();
        var wizard = Guid.NewGuid();
        await service.ResetAsync(Avatar, wizard);
        Assert.False(store.Records.ContainsKey(Avatar));
        var e = store.Events.Last(x => x.Kind == "reset");
        Assert.Equal(wizard, e.ActorId); Assert.Equal(Avatar, e.AvatarId);
    }

    [Fact]
    public async Task EventsAreRecordedAndNeverContainSecretsOrCodes()
    {
        var (service, store, secret, recovery) = await Enrolled();
        var token = await service.CreateChallengeAsync(Avatar, null);
        await service.VerifyAsync(token, "000000", null);
        var kinds = store.Events.Select(e => e.Kind).ToList();
        Assert.Contains("enrol-started", kinds); Assert.Contains("enrol-confirmed", kinds); Assert.Contains("verify-failed", kinds);
        var text = string.Join("|", store.Events.Select(e => e.Detail));
        Assert.DoesNotContain(secret, text); Assert.DoesNotContain(token, text);
    }

    [Fact]
    public async Task RegeneratingRecoveryCodesInvalidatesTheOldOnes()
    {
        var (service, _, secret, recovery) = await Enrolled();
        var fresh = await service.RegenerateRecoveryCodesAsync(Avatar, CodeNow(secret));
        var token = await service.CreateChallengeAsync(Avatar, null);
        Assert.False((await service.VerifyAsync(token, null, recovery[0])).Success);
        Assert.True((await service.VerifyAsync(token, null, fresh[0])).Success);
    }

    [Fact] public void DnaDefaultsAreOff() { var s = new MfaSettings(); Assert.False(s.Enabled); Assert.Empty(s.Apps); Assert.Empty(s.AvatarTypesThatCannotDisable); Assert.Equal(6, s.CodeDigits); }

    [Fact]
    public void AHostThatCannotAskForTheCodeRefusesAPendingSecondStep()
    {
        var challenge = new OASISResult<IAvatar>
        {
            Result = new Holons.Avatar { Id = Avatar, MetaData = new Dictionary<string, object> { [AvatarSecondFactor.RequiredKey] = true, [AvatarSecondFactor.ChallengeKey] = "challenge" } }
        };

        var refused = AvatarSecondFactor.RefuseChallenge(challenge, "STAR beam-in");

        Assert.True(refused.IsError);
        Assert.Null(refused.Result);
        Assert.Contains("second sign-in step", refused.Message);
        Assert.Contains("STAR beam-in", refused.Message);
    }

    [Fact]
    public void ASignInWithoutASecondStepIsLeftAsItIs()
    {
        var avatar = new Holons.Avatar { Id = Avatar, JwtToken = "jwt" };
        var signedIn = AvatarSecondFactor.RefuseChallenge(new OASISResult<IAvatar> { Result = avatar }, "STAR beam-in");
        Assert.False(signedIn.IsError);
        Assert.Same(avatar, signedIn.Result);

        var failed = AvatarSecondFactor.RefuseChallenge(new OASISResult<IAvatar> { IsError = true, Message = "wrong password" }, "STAR beam-in");
        Assert.True(failed.IsError);
        Assert.Equal("wrong password", failed.Message);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    public async Task WhenAppsAreListedARequestWithoutAVerifiedAppStillNeedsTheSecondStep(string appId)
    {
        // The app id is only ever a verified one (the host sets it after checking the app's key). Nothing the client sends
        // can take a sign-in out of the second step, so a request with no verified app is treated like a listed app.
        var (service, _, _, _) = await Enrolled(s => s.Apps = new() { "piper" });
        Assert.True(await service.NeedsSecondStepAsync(Avatar, appId));
    }

    [Fact]
    public async Task AttemptsAndLockoutsBelongToTheAvatarWhateverAppIdTheRequestCarries()
    {
        var (service, store, secret, _) = await Enrolled(s => { s.MaxFailedCodes = 3; s.CooldownSeconds = 60; s.MaxChallengeAttempts = 99; s.Apps = new() { "piper", "other" }; });
        var token = await service.CreateChallengeAsync(Avatar, null);
        var before = OASISRequestContext.AppId;
        try
        {
            foreach (var appId in new[] { "piper", "other", null })
            {
                OASISRequestContext.AppId = appId;
                Assert.False((await service.VerifyAsync(token, "000000", null)).Success);
            }
            OASISRequestContext.AppId = "piper";
            var locked = await service.VerifyAsync(token, CodeNow(secret), null);
            Assert.False(locked.Success);
            Assert.Contains("Too many", locked.Error);
        }
        finally { OASISRequestContext.AppId = before; }

        // One record per avatar holds the secret, the counter and the lock; none of the stored shapes carries an app.
        Assert.Equal(new[] { Avatar }, store.Records.Keys.ToArray());
        Assert.DoesNotContain(typeof(MfaRecord).GetProperties(), p => p.Name.Contains("App", StringComparison.OrdinalIgnoreCase));
        Assert.DoesNotContain(typeof(MfaChallenge).GetProperties(), p => p.Name.Contains("App", StringComparison.OrdinalIgnoreCase));
        Assert.DoesNotContain(typeof(MfaEvent).GetProperties(), p => p.Name.Contains("App", StringComparison.OrdinalIgnoreCase));
    }
}
