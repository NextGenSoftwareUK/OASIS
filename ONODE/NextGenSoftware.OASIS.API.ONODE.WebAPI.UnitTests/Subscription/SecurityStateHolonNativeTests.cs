using NextGenSoftware.OASIS.API.ONODE.WebAPI.Services.AccessLog;
using NextGenSoftware.OASIS.API.ONODE.WebAPI.Services.Mfa;
using NextGenSoftware.OASIS.API.ONODE.WebAPI.Services.Purge;
using NextGenSoftware.OASIS.API.ONODE.WebAPI.Services.Seal;
using NextGenSoftware.OASIS.API.ONODE.WebAPI.Services.Subscription.Ledger;

namespace NextGenSoftware.OASIS.API.ONODE.WebAPI.UnitTests.Subscription;

/// <summary>The MFA, access-log, version-purge and sealed-history stores on real holons (the disposable replica set CI provides).
/// They skip locally when SUBSCRIPTION_TEST_MONGODB_URI is not set.</summary>
public sealed class SecurityStateHolonNativeTests
{
    private static readonly DateTime Now = new(2026, 12, 20, 12, 0, 0, DateTimeKind.Utc);

    // ------------------------------------------------------------------ MFA

    [OurWorldNativeFact] public async Task MfaRecordRoundTripsUpdatesAndDeletes()
    {
        await using var ledger = await TestLedger.Create("mfa_record");
        var store = new MongoMfaStore(ledger.Store);
        var avatar = Guid.NewGuid();
        Assert.Null(await store.GetAsync(avatar, default));
        await store.SaveAsync(new MfaRecord { AvatarId = avatar, Enabled = false, PendingSecretCipher = "pending", RecoveryHashes = { "a", "b" }, LastStep = 41, FailedCount = 2, LockedUntil = Now, UpdatedAt = Now }, default);
        var saved = await store.GetAsync(avatar, default);
        Assert.Equal("pending", saved.PendingSecretCipher); Assert.Null(saved.SecretCipher); Assert.Equal(new[] { "a", "b" }, saved.RecoveryHashes);
        Assert.Equal(41, saved.LastStep); Assert.Equal(2, saved.FailedCount); Assert.Equal(Now, saved.LockedUntil); Assert.Equal(Now, saved.UpdatedAt);
        // A second save replaces the whole record (upsert), it never duplicates it.
        await store.SaveAsync(new MfaRecord { AvatarId = avatar, Enabled = true, SecretCipher = "secret", LastStep = 42, UpdatedAt = Now.AddMinutes(1) }, default);
        var replaced = await store.GetAsync(avatar, default);
        Assert.True(replaced.Enabled); Assert.Equal("secret", replaced.SecretCipher); Assert.Null(replaced.PendingSecretCipher); Assert.Empty(replaced.RecoveryHashes); Assert.Null(replaced.LockedUntil);
        Assert.Equal(1, await ledger.Count(LedgerKinds.AvatarMfa));
        await store.DeleteAsync(avatar, default);
        await store.DeleteAsync(avatar, default); // deleting nothing is not an error
        Assert.Null(await store.GetAsync(avatar, default));
        Assert.Equal(0, await ledger.Count(LedgerKinds.AvatarMfa));
    }

    [OurWorldNativeFact] public async Task ConcurrentChallengeAttemptsNeverLoseAnIncrement()
    {
        await using var ledger = await TestLedger.Create("mfa_attempts");
        var store = new MongoMfaStore(ledger.Store);
        await store.SaveChallengeAsync(new MfaChallenge { Id = "c1", AvatarId = Guid.NewGuid(), ExpiresAt = Now.AddMinutes(5), IpAddress = "1.2.3.4" }, default);
        var counts = await Task.WhenAll(Enumerable.Range(0, 8).Select(_ => store.AddChallengeAttemptAsync("c1", default)));
        Assert.Equal(Enumerable.Range(1, 8), counts.OrderBy(x => x));
        Assert.Equal(8, (await store.GetChallengeAsync("c1", default)).Attempts);
        Assert.Equal(0, await store.AddChallengeAttemptAsync("missing", default));
        Assert.Null(await store.GetChallengeAsync("missing", default));
    }

    [OurWorldNativeFact] public async Task AChallengeIsConsumedByExactlyOneCaller()
    {
        await using var ledger = await TestLedger.Create("mfa_consume");
        var store = new MongoMfaStore(ledger.Store);
        var avatar = Guid.NewGuid();
        await store.SaveChallengeAsync(new MfaChallenge { Id = "once", AvatarId = avatar, ExpiresAt = Now.AddMinutes(5) }, default);
        var read = await store.GetChallengeAsync("once", default);
        Assert.Equal(avatar, read.AvatarId); Assert.Equal(Now.AddMinutes(5), read.ExpiresAt); Assert.Equal(0, read.Attempts);
        var results = await Task.WhenAll(Enumerable.Range(0, 8).Select(_ => store.ConsumeChallengeAsync("once", default)));
        Assert.Equal(1, results.Count(r => r));
        Assert.False(await store.ConsumeChallengeAsync("once", default));
        Assert.Null(await store.GetChallengeAsync("once", default));
    }

    [OurWorldNativeFact] public async Task EventsComeBackNewestFirstPerAvatarAndLimited()
    {
        await using var ledger = await TestLedger.Create("mfa_events");
        var store = new MongoMfaStore(ledger.Store);
        var avatar = Guid.NewGuid(); var other = Guid.NewGuid(); var actor = Guid.NewGuid();
        for (var i = 0; i < 5; i++)
            await store.AddEventAsync(new MfaEvent { Timestamp = Now.AddMinutes(i), AvatarId = avatar, ActorId = actor, Kind = "verify-success", Detail = i == 2 ? null : "d" + i }, default);
        await store.AddEventAsync(new MfaEvent { Timestamp = Now, AvatarId = other, ActorId = other, Kind = "disabled" }, default);
        var events = await store.GetEventsAsync(avatar, 3, default);
        Assert.Equal(new[] { Now.AddMinutes(4), Now.AddMinutes(3), Now.AddMinutes(2) }, events.Select(e => e.Timestamp));
        Assert.All(events, e => { Assert.Equal(avatar, e.AvatarId); Assert.Equal(actor, e.ActorId); });
        Assert.Null(events[2].Detail); Assert.Equal("d4", events[0].Detail);
        Assert.Single(await store.GetEventsAsync(other, 50, default));
    }

    [OurWorldNativeFact] public async Task RetentionRemovesExpiredChallengesAndOldEventsOnly()
    {
        await using var ledger = await TestLedger.Create("mfa_retention");
        var store = new MongoMfaStore(ledger.Store);
        var avatar = Guid.NewGuid();
        await store.SaveChallengeAsync(new MfaChallenge { Id = "expired", AvatarId = avatar, ExpiresAt = Now.AddSeconds(-1) }, default);
        await store.SaveChallengeAsync(new MfaChallenge { Id = "live", AvatarId = avatar, ExpiresAt = Now.AddMinutes(5) }, default);
        await store.AddEventAsync(new MfaEvent { Timestamp = Now.AddDays(-731), AvatarId = avatar, ActorId = avatar, Kind = "old" }, default);
        await store.AddEventAsync(new MfaEvent { Timestamp = Now.AddDays(-729), AvatarId = avatar, ActorId = avatar, Kind = "recent" }, default);
        Assert.Equal(2, await store.PurgeExpiredAsync(Now, 730, 500, default));
        Assert.Null(await store.GetChallengeAsync("expired", default));
        Assert.NotNull(await store.GetChallengeAsync("live", default));
        Assert.Equal("recent", Assert.Single(await store.GetEventsAsync(avatar, 50, default)).Kind);
        Assert.Equal(0, await store.PurgeExpiredAsync(Now, 730, 500, default));
    }

    [OurWorldNativeFact] public async Task RetentionOfZeroDaysKeepsEventsForeverAndEachPassIsBounded()
    {
        await using var ledger = await TestLedger.Create("mfa_retention_bound");
        var store = new MongoMfaStore(ledger.Store);
        var avatar = Guid.NewGuid();
        for (var i = 0; i < 5; i++)
        {
            await store.SaveChallengeAsync(new MfaChallenge { Id = "e" + i, AvatarId = avatar, ExpiresAt = Now.AddSeconds(-i - 1) }, default);
            await store.AddEventAsync(new MfaEvent { Timestamp = Now.AddYears(-10).AddMinutes(i), AvatarId = avatar, ActorId = avatar, Kind = "old" }, default);
        }
        Assert.Equal(2, await store.PurgeExpiredAsync(Now, 0, 2, default)); // two challenges only; events kept forever
        Assert.Equal(5, (await store.GetEventsAsync(avatar, 50, default)).Count);
        Assert.Equal(3, await ledger.Count(LedgerKinds.AvatarMfaChallenges));
        Assert.Equal(4, await store.PurgeExpiredAsync(Now, 1, 2, default)); // two challenges + two oldest events
        Assert.Equal(1, await ledger.Count(LedgerKinds.AvatarMfaChallenges));
        Assert.Equal(3, await ledger.Count(LedgerKinds.AvatarMfaEvents));
    }

    [OurWorldNativeFact] public async Task MfaRetentionWorkerIsInertWhileMfaIsOffAndPurgesInBoundedCyclesWhenOn()
    {
        await using var ledger = await TestLedger.Create("mfa_worker");
        var store = new MongoMfaStore(ledger.Store);
        await store.SaveChallengeAsync(new MfaChallenge { Id = "expired", AvatarId = Guid.NewGuid(), ExpiresAt = Now.AddSeconds(-1) }, default);
        var settings = new NextGenSoftware.OASIS.API.DNA.MfaSettings { Enabled = false };
        var worker = new MfaRetentionHostedService(store, () => settings, Microsoft.Extensions.Logging.Abstractions.NullLogger<MfaRetentionHostedService>.Instance, () => Now);
        Assert.Equal(0, await worker.RunCycleAsync(default));
        Assert.Equal(1, await ledger.Count(LedgerKinds.AvatarMfaChallenges));
        settings.Enabled = true;
        Assert.Equal(1, await worker.RunCycleAsync(default));
        Assert.Equal(0, await ledger.Count(LedgerKinds.AvatarMfaChallenges));
    }

    [OurWorldNativeFact] public async Task MfaServiceRunsEnrolmentAndASingleUseChallengeOnTheHolonStore()
    {
        await using var ledger = await TestLedger.Create("mfa_service");
        var settings = new NextGenSoftware.OASIS.API.DNA.MfaSettings { Enabled = true };
        var service = new MfaService(() => settings, new MongoMfaStore(ledger.Store), "unit-test-secret-unit-test-secret", () => Now);
        var avatar = Guid.NewGuid();
        Assert.False((await service.StatusAsync(avatar)).Enabled);
        var enrol = await service.BeginEnrolAsync(avatar, "someone");
        var code = Totp.Code(Totp.Base32Decode(enrol.Secret), Totp.Step(Now, settings.TimeStepSeconds), settings.CodeDigits);
        var recovery = await service.ConfirmEnrolAsync(avatar, code);
        Assert.NotEmpty(recovery);
        Assert.True((await service.StatusAsync(avatar)).Enabled);
        Assert.True(await service.NeedsSecondStepAsync(avatar, null));
        var token = await service.CreateChallengeAsync(avatar, "1.2.3.4");
        var wrong = await service.VerifyAsync(token, "000000", null);
        Assert.False(wrong.Success);
        var verified = await service.VerifyAsync(token, null, recovery[0]);
        Assert.True(verified.Success); Assert.True(verified.UsedRecoveryCode); Assert.Equal(avatar, verified.AvatarId);
        Assert.False((await service.VerifyAsync(token, null, recovery[1])).Success); // the challenge is gone: single use
        Assert.False((await service.VerifyAsync(await service.CreateChallengeAsync(avatar, null), null, recovery[0])).Success); // a used recovery code is gone
        Assert.Contains(await service.EventsAsync(avatar, 50), e => e.Kind == "verify-failed");
        Assert.Contains(await service.EventsAsync(avatar, 50), e => e.Kind == "recovery-used");
    }

    // ------------------------------------------------------------ access log

    private static AccessLogEvent Event(Guid avatar, DateTime at, params Guid[] holons) =>
        new() { Timestamp = at, AvatarId = avatar, AppId = "app", Operation = "LoadHolon", HolonType = "Holon", HolonIds = holons.ToList(), TotalCount = holons.Length, IpAddress = "9.9.9.9" };

    [OurWorldNativeFact] public async Task AccessLogBatchesAreQueriedByHolonAndAvatarNewestFirstWithPaging()
    {
        await using var ledger = await TestLedger.Create("accesslog_query");
        var store = new MongoAccessLogStore(ledger.Store);
        var avatar = Guid.NewGuid(); var other = Guid.NewGuid(); var shared = Guid.NewGuid(); var solo = Guid.NewGuid();
        var batch = Enumerable.Range(0, 6).Select(i => Event(avatar, Now.AddMinutes(i), shared, i == 5 ? solo : Guid.NewGuid())).ToList();
        batch.Add(Event(other, Now.AddMinutes(10), shared));
        await store.InsertAsync(batch, default);
        var byHolon = await store.QueryByHolonAsync(shared, 100, 0, default);
        Assert.Equal(7, byHolon.Count);
        Assert.Equal(Now.AddMinutes(10), byHolon[0].Timestamp);
        Assert.Equal(byHolon.Select(e => e.Timestamp).OrderByDescending(t => t), byHolon.Select(e => e.Timestamp));
        var pageOne = await store.QueryByAvatarAsync(avatar, 4, 0, default);
        var pageTwo = await store.QueryByAvatarAsync(avatar, 4, 4, default);
        Assert.Equal(4, pageOne.Count); Assert.Equal(2, pageTwo.Count);
        Assert.Equal(6, pageOne.Concat(pageTwo).Select(e => e.Id).Distinct().Count());
        var onlyOne = Assert.Single(await store.QueryByHolonAsync(solo, 10, 0, default));
        Assert.Equal(new[] { shared, solo }, onlyOne.HolonIds); Assert.Equal("9.9.9.9", onlyOne.IpAddress); Assert.Equal("app", onlyOne.AppId);
        Assert.Empty(await store.QueryByHolonAsync(Guid.NewGuid(), 10, 0, default));
    }

    [OurWorldNativeFact] public async Task AccessLogBatchIsAllOrNothing()
    {
        await using var ledger = await TestLedger.Create("accesslog_atomic");
        var store = new MongoAccessLogStore(ledger.Store);
        var avatar = Guid.NewGuid();
        var first = Event(avatar, Now, Guid.NewGuid());
        await store.InsertAsync(new[] { first }, default);
        // A batch that repeats a stored id cannot commit, so none of its other events may appear.
        var fresh = Event(avatar, Now.AddMinutes(1), Guid.NewGuid());
        await Assert.ThrowsAnyAsync<Exception>(() => store.InsertAsync(new[] { fresh, first }, default));
        Assert.Equal(1, await ledger.Count(LedgerKinds.AccessLogEvents));
    }

    [OurWorldNativeFact] public async Task AccessLogRetentionPassRemovesOnlyOldEventsAndIsBounded()
    {
        await using var ledger = await TestLedger.Create("accesslog_retention");
        var store = new MongoAccessLogStore(ledger.Store);
        var avatar = Guid.NewGuid();
        await store.InsertAsync(Enumerable.Range(0, 5).Select(i => Event(avatar, Now.AddDays(-400).AddMinutes(i), Guid.NewGuid())).Append(Event(avatar, Now.AddDays(-1), Guid.NewGuid())).ToList(), default);
        Assert.Equal(3, await store.PurgeOlderThanAsync(Now.AddDays(-365), 3, default));
        Assert.Equal(2, await store.PurgeOlderThanAsync(Now.AddDays(-365), 3, default));
        Assert.Equal(0, await store.PurgeOlderThanAsync(Now.AddDays(-365), 3, default));
        Assert.Single(await store.QueryByAvatarAsync(avatar, 50, 0, default));
        await Assert.ThrowsAsync<ArgumentOutOfRangeException>(() => store.PurgeOlderThanAsync(Now, 0, default));
    }

    [OurWorldNativeFact] public async Task AccessLogServiceRetentionRunsThroughTheHolonStore()
    {
        await using var ledger = await TestLedger.Create("accesslog_service");
        var store = new MongoAccessLogStore(ledger.Store);
        var settings = new NextGenSoftware.OASIS.API.DNA.AccessLogSettings { Enabled = true, RetentionDays = 30 };
        var service = new AccessLogService(() => settings, store, () => Now);
        var avatar = Guid.NewGuid();
        await store.InsertAsync(new[] { Event(avatar, Now.AddDays(-31), Guid.NewGuid()), Event(avatar, Now.AddDays(-2), Guid.NewGuid()) }, default);
        Assert.Equal(1, await service.PurgeExpiredAsync());
        Assert.Single(await service.ForAvatarAsync(avatar, 50, 0));
    }

    // --------------------------------------------------------------- purge

    [OurWorldNativeFact] public async Task PurgeScheduleHoldAndPurgedKeepEachOthersFields()
    {
        await using var ledger = await TestLedger.Create("purge_entries");
        var store = new MongoHolonPurgeStore(ledger.Store);
        var holon = Guid.NewGuid(); var owner = Guid.NewGuid(); var admin = Guid.NewGuid();
        Assert.Null(await store.GetAsync(holon, default));
        await store.SetHoldAsync(holon, owner, true, "case 7", admin, Now, default);
        var held = await store.GetAsync(holon, default);
        Assert.True(held.Hold); Assert.Equal("case 7", held.HoldReason); Assert.Equal(admin, held.HoldByAvatarId); Assert.Equal(Now, held.HoldAtUtc);
        Assert.Equal("none", held.Status); Assert.Equal(owner, held.OwnerAvatarId);
        // Scheduling never clears a hold already on the holon.
        await store.SchedulePendingAsync(new HolonPurgeEntry { HolonId = holon, OwnerAvatarId = owner, AppId = "app", DeletedDateUtc = Now, PurgeAfterUtc = Now.AddDays(30) }, default);
        var scheduled = await store.GetAsync(holon, default);
        Assert.Equal("pending", scheduled.Status); Assert.True(scheduled.Hold); Assert.Equal("app", scheduled.AppId); Assert.Equal(Now.AddDays(30), scheduled.PurgeAfterUtc);
        // Releasing the hold on an existing entry changes only the hold fields (owner and status are set on insert only).
        await store.SetHoldAsync(holon, Guid.NewGuid(), false, null, admin, Now.AddHours(1), default);
        var released = await store.GetAsync(holon, default);
        Assert.False(released.Hold); Assert.Equal("", released.HoldReason); Assert.Equal("pending", released.Status); Assert.Equal(owner, released.OwnerAvatarId);
        await store.MarkPurgedAsync(holon, owner, Now.AddDays(31), 4, default);
        var purged = await store.GetAsync(holon, default);
        Assert.Equal("purged", purged.Status); Assert.Equal(4, purged.VersionsRemoved); Assert.Equal(Now.AddDays(31), purged.PurgedAtUtc); Assert.Null(purged.PurgeAfterUtc);
        Assert.Equal(1, await ledger.Count(LedgerKinds.HolonPurge));
    }

    [OurWorldNativeFact] public async Task PurgeMarkPurgedCreatesTheEntryWhenNoneExistsAndCancelOnlyAffectsPending()
    {
        await using var ledger = await TestLedger.Create("purge_cancel");
        var store = new MongoHolonPurgeStore(ledger.Store);
        var owner = Guid.NewGuid(); var direct = Guid.NewGuid(); var pending = Guid.NewGuid(); var done = Guid.NewGuid();
        await store.MarkPurgedAsync(direct, owner, Now, 2, default);
        Assert.Equal("purged", (await store.GetAsync(direct, default)).Status);
        await store.CancelAsync(Guid.NewGuid(), "nothing there", default);
        Assert.Equal(1, await ledger.Count(LedgerKinds.HolonPurge)); // a cancel never creates an entry
        await store.SchedulePendingAsync(new HolonPurgeEntry { HolonId = pending, OwnerAvatarId = owner, PurgeAfterUtc = Now }, default);
        await store.CancelAsync(pending, "restored", default);
        var cancelled = await store.GetAsync(pending, default);
        Assert.Equal("cancelled", cancelled.Status); Assert.Equal("restored", cancelled.CancelReason);
        await store.MarkPurgedAsync(done, owner, Now, 1, default);
        await store.CancelAsync(done, "too late", default);
        Assert.Equal("purged", (await store.GetAsync(done, default)).Status);
        // Scheduling again clears the cancel reason.
        await store.SchedulePendingAsync(new HolonPurgeEntry { HolonId = pending, OwnerAvatarId = owner, PurgeAfterUtc = Now }, default);
        Assert.Null((await store.GetAsync(pending, default)).CancelReason);
    }

    [OurWorldNativeFact] public async Task PurgeListDueReturnsOnlyPendingDueEntriesOldestFirstAndBounded()
    {
        await using var ledger = await TestLedger.Create("purge_due");
        var store = new MongoHolonPurgeStore(ledger.Store);
        var owner = Guid.NewGuid();
        var ids = Enumerable.Range(0, 5).Select(_ => Guid.NewGuid()).ToArray();
        for (var i = 0; i < 4; i++) await store.SchedulePendingAsync(new HolonPurgeEntry { HolonId = ids[i], OwnerAvatarId = owner, PurgeAfterUtc = Now.AddHours(-i) }, default);
        await store.SchedulePendingAsync(new HolonPurgeEntry { HolonId = ids[4], OwnerAvatarId = owner, PurgeAfterUtc = Now.AddHours(1) }, default); // not due yet
        await store.SetHoldAsync(Guid.NewGuid(), owner, true, "held only", owner, Now, default);                                                       // never scheduled
        await store.MarkPurgedAsync(Guid.NewGuid(), owner, Now, 1, default);                                                                            // already purged
        await store.CancelAsync(ids[1], "cancelled", default);
        var due = await store.ListDueAsync(Now, 10, default);
        Assert.Equal(new[] { ids[3], ids[2], ids[0] }, due.Select(e => e.HolonId));
        Assert.Equal(new[] { ids[3], ids[2] }, (await store.ListDueAsync(Now, 2, default)).Select(e => e.HolonId));
        Assert.Single(await store.ListDueAsync(Now, 0, default)); // a limit below one still returns one
    }

    [OurWorldNativeFact] public async Task PurgeAuditIsInsertOnlyAndKeepsTheStoreLists()
    {
        await using var ledger = await TestLedger.Create("purge_audit");
        var store = new MongoHolonPurgeStore(ledger.Store);
        var record = new HolonPurgeAuditRecord { HolonId = Guid.NewGuid(), PurgedAtUtc = Now, ByAvatarId = Guid.Empty, Trigger = null, AppId = "app", VersionsRemoved = 3,
            StoresPurged = { "MongoDBOASIS" }, StoresNotPurged = { "Other" } };
        await store.WriteAuditAsync(record, default);
        await store.WriteAuditAsync(record, default); // the same purge written twice is two audit rows, never a conflict
        var rows = await ledger.All(LedgerKinds.HolonPurgeAudit);
        Assert.Equal(2, rows.Count);
        Assert.All(rows, r => { Assert.Equal(record.HolonId, r.HolonId); Assert.Equal("", r.Trigger); Assert.Equal(new[] { "MongoDBOASIS" }, r.StoresPurged); Assert.Equal(new[] { "Other" }, r.StoresNotPurged); Assert.Equal(3, r.VersionsRemoved); });
        Assert.Equal(2, rows.Select(r => r.Id).Distinct().Count());
    }

    [OurWorldNativeFact] public async Task AvatarPurgeChoicesAreStoredListedAndClearedWhenEmpty()
    {
        await using var ledger = await TestLedger.Create("purge_choices");
        var store = new MongoHolonPurgeStore(ledger.Store);
        var a = Guid.NewGuid(); var b = Guid.NewGuid();
        Assert.True((await store.GetAvatarChoiceAsync(a, default)).IsEmpty);
        await store.SetAvatarChoiceAsync(a, new PurgeChoice { Enabled = true, Days = 14 }, default);
        await store.SetAvatarChoiceAsync(b, new PurgeChoice { Enabled = false }, default);
        await store.SetAvatarChoiceAsync(a, new PurgeChoice { Days = 7 }, default); // a fresh choice replaces the old one: Enabled inherits again
        var one = await store.GetAvatarChoiceAsync(a, default);
        Assert.Null(one.Enabled); Assert.Equal(7, one.Days);
        var all = await store.ListAvatarChoicesAsync(default);
        Assert.Equal(2, all.Count); Assert.False(all[b].Enabled); Assert.Null(all[b].Days);
        await store.SetAvatarChoiceAsync(a, new PurgeChoice(), default);
        await store.SetAvatarChoiceAsync(Guid.NewGuid(), null, default); // clearing nothing is not an error
        Assert.True((await store.GetAvatarChoiceAsync(a, default)).IsEmpty);
        Assert.Single(await store.ListAvatarChoicesAsync(default));
    }

    [OurWorldNativeFact] public async Task ConcurrentHoldAndMarkPurgedNeverLoseEachOthersChange()
    {
        await using var ledger = await TestLedger.Create("purge_race");
        var store = new MongoHolonPurgeStore(ledger.Store);
        var holon = Guid.NewGuid(); var owner = Guid.NewGuid();
        await store.SchedulePendingAsync(new HolonPurgeEntry { HolonId = holon, OwnerAvatarId = owner, PurgeAfterUtc = Now }, default);
        await Task.WhenAll(
            store.SetHoldAsync(holon, owner, true, "legal", owner, Now, default),
            store.MarkPurgedAsync(holon, owner, Now, 5, default));
        var entry = await store.GetAsync(holon, default);
        Assert.True(entry.Hold); Assert.Equal("purged", entry.Status); Assert.Equal(5, entry.VersionsRemoved);
    }

    // ---------------------------------------------------------------- seal

    [OurWorldNativeFact] public async Task SealSwitchDefaultsOffIsSetAndListed()
    {
        await using var ledger = await TestLedger.Create("seal_switch");
        var store = new MongoHolonSealStore(ledger.Store);
        var on = Guid.NewGuid(); var off = Guid.NewGuid(); var never = Guid.NewGuid();
        Assert.False(await store.GetAsync(never, default));
        await store.SetAsync(on, true, default);
        await store.SetAsync(off, true, default);
        await store.SetAsync(off, false, default);
        await store.SetAsync(on, true, default); // setting the same value again keeps one record
        Assert.True(await store.GetAsync(on, default)); Assert.False(await store.GetAsync(off, default)); Assert.False(await store.GetAsync(never, default));
        Assert.Equal(new[] { on }, await store.ListEnabledAsync(default));
        Assert.Equal(2, await ledger.Count(LedgerKinds.AvatarHolonSeal)); // an off switch stays as a record, exactly as before
    }

    [OurWorldNativeFact] public async Task SealListEnabledPagesThroughMoreThanOnePage()
    {
        await using var ledger = await TestLedger.Create("seal_list");
        var store = new MongoHolonSealStore(ledger.Store);
        var enabled = Enumerable.Range(0, 520).Select(_ => Guid.NewGuid()).ToList();
        await ledger.Insert(LedgerKinds.AvatarHolonSeal, enabled.Select(id => new AvatarHolonSealRecord { AvatarId = id, Enabled = true, UpdatedUtc = Now }).ToArray());
        await ledger.Insert(LedgerKinds.AvatarHolonSeal, new AvatarHolonSealRecord { AvatarId = Guid.NewGuid(), Enabled = false, UpdatedUtc = Now });
        var listed = await store.ListEnabledAsync(default);
        Assert.Equal(520, listed.Count);
        Assert.Equal(enabled.OrderBy(x => x), listed.OrderBy(x => x));
    }
}
