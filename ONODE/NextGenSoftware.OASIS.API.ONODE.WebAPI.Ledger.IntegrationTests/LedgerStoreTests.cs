using NextGenSoftware.OASIS.API.ONODE.WebAPI.Services.Subscription;
using NextGenSoftware.OASIS.API.ONODE.WebAPI.Services.Subscription.Ledger;
using Xunit;

/// <summary>The unit of work against a real MongoDB replica set.</summary>
public sealed class LedgerStoreTests : IAsyncLifetime
{
    private sealed class Account { public string Id { get; set; } public long Count { get; set; } public string Slot { get; set; } }

    private static readonly LedgerKind<Account> Accounts = new("test_accounts", account => account.Id);
    private static readonly LedgerKind<Account> Slots = new("test_slots", account => account.Id, null,
        new LedgerUniqueKey<Account>("slot", account => account.Slot));

    private LoopbackLedger ledger;
    private LedgerStore Store => ledger.Store;

    public async Task InitializeAsync() => ledger = await LoopbackLedger.CreateAsync();
    public async Task DisposeAsync() => await ledger.DisposeAsync();

    private Task Create(string id, long count) =>
        Store.RunAsync((s, ct) => Task.FromResult(s.Insert(Accounts, new Account { Id = id, Count = count })), default);

    private Task<Account> Load(string id) => Store.RunAsync((s, ct) => s.GetAsync(Accounts, id, ct), default);

    private Task AddOne(string id) => Store.RunAsync(async (s, ct) =>
    {
        var account = await s.GetAsync(Accounts, id, ct);
        account.Count++;
        s.Replace(Accounts, account);
        return account;
    }, default);

    [Fact]
    public async Task AFailedCallbackWritesNothing()
    {
        await Assert.ThrowsAsync<InvalidOperationException>(() => Store.RunAsync<bool>((s, ct) =>
        {
            s.Insert(Accounts, new Account { Id = "a" });
            s.Insert(Accounts, new Account { Id = "b" });
            throw new InvalidOperationException("stop");
        }, default));
        Assert.Null(await Load("a"));
        Assert.Null(await Load("b"));
    }

    [Fact]
    public async Task ARefusedCommitWritesNothing()
    {
        await Create("taken", 7);
        await Assert.ThrowsAsync<SubscriptionUsageConflictException>(() => Store.RunAsync((s, ct) =>
        {
            s.Insert(Accounts, new Account { Id = "new" });
            s.Insert(Accounts, new Account { Id = "taken", Count = 1 });
            return Task.FromResult(true);
        }, default, attempts: 1));
        Assert.Null(await Load("new"));
        Assert.Equal(7, (await Load("taken")).Count);
    }

    [Fact]
    public async Task ARetriedCommitAppliesOnce()
    {
        await Create("counter", 0);
        int attempts = 0;
        await Store.RunAsync(async (s, ct) =>
        {
            var account = await s.GetAsync(Accounts, "counter", ct);
            if (++attempts == 1) await AddOne("counter"); // another writer commits after this attempt has read
            account.Count++;
            s.Replace(Accounts, account);
            return account;
        }, default);
        Assert.Equal(2, attempts);
        Assert.Equal(2, (await Load("counter")).Count);
    }

    [Fact]
    public async Task AStaleRevisionIsRefused()
    {
        await Create("stale", 0);
        await Assert.ThrowsAsync<SubscriptionUsageConflictException>(() => Store.RunAsync(async (s, ct) =>
        {
            var account = await s.GetAsync(Accounts, "stale", ct);
            await AddOne("stale");
            account.Count = 100;
            s.Replace(Accounts, account);
            return account;
        }, default, attempts: 1));
        Assert.Equal(1, (await Load("stale")).Count);
    }

    [Fact]
    public async Task OnlyOneOfTwoWritersTakesAUniqueClaim()
    {
        async Task<bool> Claim(string id)
        {
            try
            {
                await Store.RunAsync((s, ct) => Task.FromResult(s.Insert(Slots, new Account { Id = id, Slot = "only" })), default);
                return true;
            }
            catch (SubscriptionUsageConflictException) { return false; }
        }
        var results = await Task.WhenAll(Claim("first"), Claim("second"));
        Assert.Single(results, won => won);
        var saved = await Store.RunAsync((s, ct) => s.FindAsync(Slots, token: ct), default);
        Assert.Single(saved);
    }
}
