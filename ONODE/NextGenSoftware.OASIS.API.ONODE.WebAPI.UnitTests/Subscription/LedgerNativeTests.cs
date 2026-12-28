using NextGenSoftware.OASIS.API.Core.Queries;
using NextGenSoftware.OASIS.API.ONODE.WebAPI.Services.Subscription;
using NextGenSoftware.OASIS.API.ONODE.WebAPI.Services.Subscription.Ledger;

namespace NextGenSoftware.OASIS.API.ONODE.WebAPI.UnitTests.Subscription;

/// <summary>The ledger foundation (LedgerStore, LedgerSession, LedgerKind) on a real MongoDB replica set.</summary>
public sealed class LedgerNativeTests
{
    private sealed class Thing
    {
        public string Id { get; set; }
        public string Owner { get; set; }
        public string Code { get; set; }
        public long Count { get; set; }
        public decimal Amount { get; set; }
        public DateTime At { get; set; }
    }
    private static readonly LedgerKind<Thing> Things = new("test_things", x => x.Id,
        (f, x) => f.Text("Owner", x.Owner).Time("At", x.At),
        new LedgerUniqueKey<Thing>("code", x => x.Code));
    private const string OwnerKey = "ledger_Owner";
    private const string AtKey = "ledger_At";

    private static Thing New(string id, string owner = "o", string code = null, long count = 0, decimal amount = 0, DateTime? at = null) =>
        new() { Id = id, Owner = owner, Code = code, Count = count, Amount = amount, At = at ?? DateTime.UtcNow };

    [OurWorldNativeFact] public async Task InsertGetReplaceDeleteRoundTripKeepsExactDecimals()
    {
        await using var fixture = await OurWorldNativeFixture.Create("ledger_crud");
        var ledger = new LedgerStore(fixture.Store);
        var exact = 12345678901234.123456789m;
        await ledger.RunAsync((s, ct) => { s.Insert(Things, New("a", amount: exact, count: 7)); return Task.FromResult(true); }, default);
        await ledger.RunAsync(async (s, ct) =>
        {
            var loaded = await s.GetAsync(Things, "a", ct);
            Assert.Equal(exact, loaded.Amount); Assert.Equal(7, loaded.Count);
            loaded.Count = 8; loaded.Amount += 0.000000001m;
            s.Replace(Things, loaded);
            Assert.Same(loaded, await s.GetAsync(Things, "a", ct));
            return true;
        }, default);
        await ledger.RunAsync(async (s, ct) =>
        {
            var loaded = await s.GetAsync(Things, "a", ct);
            Assert.Equal(8, loaded.Count); Assert.Equal(exact + 0.000000001m, loaded.Amount);
            s.Delete(Things, loaded);
            Assert.Null(await s.GetAsync(Things, "a", ct));
            return true;
        }, default);
        await ledger.RunAsync(async (s, ct) => { Assert.Null(await s.GetAsync(Things, "a", ct)); return true; }, default);
    }

    [OurWorldNativeFact] public async Task ReplaceOfARecordAnotherUnitChangedConflictsAndTheCallbackReruns()
    {
        await using var fixture = await OurWorldNativeFixture.Create("ledger_conflict");
        var ledger = new LedgerStore(fixture.Store);
        await ledger.RunAsync((s, ct) => { s.Insert(Things, New("c", count: 0)); return Task.FromResult(true); }, default);
        int runs = 0, retries = 0;
        await ledger.RunAsync(async (s, ct) =>
        {
            var mine = await s.GetAsync(Things, "c", ct);
            if (++runs == 1)
                // A concurrent writer commits first; this attempt's replace must lose and the callback must run again.
                await new LedgerStore(fixture.Store).RunAsync(async (other, oct) =>
                { var t = await other.GetAsync(Things, "c", oct); t.Count += 100; other.Replace(Things, t); return true; }, ct);
            mine.Count += 1;
            s.Replace(Things, mine);
            return true;
        }, default, () => retries++);
        Assert.Equal(2, runs); Assert.Equal(1, retries);
        await ledger.RunAsync(async (s, ct) => { Assert.Equal(101, (await s.GetAsync(Things, "c", ct)).Count); return true; }, default);
    }

    [OurWorldNativeFact] public async Task ConcurrentIncrementsNeverLoseAnUpdate()
    {
        await using var fixture = await OurWorldNativeFixture.Create("ledger_counter");
        var ledger = new LedgerStore(fixture.Store);
        await ledger.RunAsync((s, ct) => { s.Insert(Things, New("n")); return Task.FromResult(true); }, default);
        await Task.WhenAll(Enumerable.Range(0, 8).Select(_ => ledger.RunAsync(async (s, ct) =>
        { var t = await s.GetAsync(Things, "n", ct); t.Count++; s.Replace(Things, t); return true; }, default, attempts: 40)));
        await ledger.RunAsync(async (s, ct) => { Assert.Equal(8, (await s.GetAsync(Things, "n", ct)).Count); return true; }, default);
    }

    [OurWorldNativeFact] public async Task CreateOnlyIdentityAndUniqueKeysAreEnforced()
    {
        await using var fixture = await OurWorldNativeFixture.Create("ledger_unique");
        var ledger = new LedgerStore(fixture.Store);
        await ledger.RunAsync((s, ct) => { s.Insert(Things, New("u1", code: "X")); return Task.FromResult(true); }, default);
        // A second record claiming the same alternate key is refused (after the bounded re-runs).
        await Assert.ThrowsAsync<SubscriptionUsageConflictException>(() =>
            ledger.RunAsync((s, ct) => { s.Insert(Things, New("u2", code: "X")); return Task.FromResult(true); }, default, attempts: 2));
        // The same primary key again is also refused.
        await Assert.ThrowsAsync<SubscriptionUsageConflictException>(() =>
            ledger.RunAsync((s, ct) => { s.Insert(Things, New("u1", code: "Y")); return Task.FromResult(true); }, default, attempts: 2));
        // Deleting the holder releases the claim.
        await ledger.RunAsync(async (s, ct) => { s.Delete(Things, await s.GetAsync(Things, "u1", ct)); return true; }, default);
        await ledger.RunAsync((s, ct) => { s.Insert(Things, New("u3", code: "X")); return Task.FromResult(true); }, default);
    }

    [OurWorldNativeFact] public async Task DomainExceptionRollsBackEverythingInTheUnit()
    {
        await using var fixture = await OurWorldNativeFixture.Create("ledger_rollback");
        var ledger = new LedgerStore(fixture.Store);
        await Assert.ThrowsAsync<SubscriptionUsageLimitException>(() => ledger.RunAsync<bool>((s, ct) =>
        { s.Insert(Things, New("r")); throw new SubscriptionUsageLimitException("X", "refused"); }, default));
        await ledger.RunAsync(async (s, ct) => { Assert.Null(await s.GetAsync(Things, "r", ct)); return true; }, default);
    }

    [OurWorldNativeFact] public async Task QueriesFilterOrderPageStreamAndCount()
    {
        await using var fixture = await OurWorldNativeFixture.Create("ledger_query");
        var ledger = new LedgerStore(fixture.Store);
        var start = new DateTime(2026, 1, 1, 0, 0, 0, DateTimeKind.Utc);
        await ledger.RunAsync((s, ct) =>
        {
            for (int i = 0; i < 12; i++) s.Insert(Things, New("q" + i.ToString("D2"), owner: i % 3 == 0 ? "x" : "y", at: start.AddHours(i)));
            return Task.FromResult(true);
        }, default);
        await ledger.RunAsync(async (s, ct) =>
        {
            Assert.Equal(4, await s.CountAsync(Things, row => CosmicQueryMetadata.Value<string>(row, OwnerKey) == "x", ct));
            Assert.True(await s.AnyAsync(Things, row => CosmicQueryMetadata.Value<string>(row, OwnerKey) == "y", ct));
            Assert.False(await s.AnyAsync(Things, row => CosmicQueryMetadata.Value<string>(row, OwnerKey) == "z", ct));
            var newest = await s.FindAsync(Things, row => CosmicQueryMetadata.Value<string>(row, OwnerKey) == "y",
                q => q.OrderByDescending(row => CosmicQueryMetadata.Value<long>(row, AtKey)).Take(3), 3, false, ct);
            Assert.Equal(new[] { "q11", "q10", "q08" }, newest.Select(x => x.Id));
            long since = LedgerFields.Ticks(start.AddHours(6));
            var streamed = new List<string>();
            await foreach (var t in s.StreamAsync(Things, row => CosmicQueryMetadata.Value<long>(row, AtKey) >= since,
                q => q.OrderBy(row => CosmicQueryMetadata.Value<long>(row, AtKey)), pageSize: 4, token: ct)) streamed.Add(t.Id);
            Assert.Equal(Enumerable.Range(6, 6).Select(i => "q" + i.ToString("D2")), streamed);
            return true;
        }, default);
    }
}
