using System.Linq.Expressions;
using NextGenSoftware.OASIS.API.Core.Holons;
using NextGenSoftware.OASIS.API.ONODE.WebAPI.Services.Subscription.Ledger;

namespace NextGenSoftware.OASIS.API.ONODE.WebAPI.UnitTests.Subscription;

/// <summary>A disposable holon ledger on the real MongoDB replica set (one throwaway database, dropped on disposal) with direct
/// seeding and reading helpers, so tests can arrange and inspect persisted state without a raw collection.</summary>
public sealed class TestLedger : IAsyncDisposable
{
    private readonly OurWorldNativeFixture fixture;
    public LedgerStore Store { get; }
    public NextGenSoftware.OASIS.API.Core.Interfaces.IOASISStorageProvider Provider => fixture.Provider;

    private TestLedger(OurWorldNativeFixture fixture) { this.fixture = fixture; Store = new LedgerStore(fixture.Store); }

    public static async Task<TestLedger> Create(string label) => new(await OurWorldNativeFixture.Create(label));

    public Task Insert<T>(LedgerKind<T> kind, params T[] values) where T : class =>
        Store.RunAsync((s, ct) => { foreach (var value in values) s.Insert(kind, value); return Task.FromResult(true); }, default);

    public Task<T> Get<T>(LedgerKind<T> kind, string key) where T : class =>
        Store.RunAsync((s, ct) => s.GetAsync(kind, key, ct), default);

    public Task Update<T>(LedgerKind<T> kind, string key, Action<T> change) where T : class =>
        Store.RunAsync(async (s, ct) =>
        {
            var value = await s.GetAsync(kind, key, ct) ?? throw new InvalidOperationException("The record to update does not exist.");
            change(value); s.Replace(kind, value); return true;
        }, default);

    public Task<List<T>> All<T>(LedgerKind<T> kind, Expression<Func<Holon, bool>> filter = null) where T : class =>
        Store.RunAsync((s, ct) => s.FindAsync(kind, filter, null, LedgerSession.DefaultMaximumRows, false, ct), default);

    public Task<int> Count(ILedgerKind kind, Expression<Func<Holon, bool>> filter = null) =>
        Store.RunAsync((s, ct) => s.CountAsync(kind, filter, ct), default);

    public ValueTask DisposeAsync() => fixture.DisposeAsync();
}
