using System;
using System.Threading;
using System.Threading.Tasks;
using NextGenSoftware.OASIS.API.ONODE.WebAPI.Services.OurWorld;

namespace NextGenSoftware.OASIS.API.ONODE.WebAPI.Services.Subscription.Ledger;

/// <summary>
/// The one door the subscription ledger uses to keep its data: ordinary holons saved through the Core COSMIC session, owned
/// by the OASIS system account, in the environment's single configured database. Nothing here names a database or collection.
/// A unit of work is one native transaction: every record it inserts, replaces or deletes commits together, each replace is
/// checked against the revision it was read at, and any lost race re-runs the whole read-decide-write callback.
/// </summary>
public sealed class LedgerStore
{
    /// <summary>Whole-callback attempts before a contended unit of work is reported as a conflict.</summary>
    public const int DefaultAttempts = 12;
    /// <summary>Prefix of the conflict message when a unit of work lost every attempt.</summary>
    public const string ContendedCode = "SUBSCRIPTION_LEDGER_CONTENDED";
    private readonly OurWorldHolonStore store;

    public LedgerStore(OurWorldHolonStore store) { this.store = store ?? throw new ArgumentNullException(nameof(store)); }

    /// <summary>The running host (resolved on first use, so a mis-configured host fails the call with a clear error).</summary>
    public static LedgerStore ForHost() => new(OurWorldHolonStore.ForHost());

    public OurWorldHolonStore Holons => store;

    /// <summary>
    /// Runs <paramref name="callback"/> against a fresh <see cref="LedgerSession"/> per attempt and commits it. A lost
    /// optimistic race (a revision moved, a create-only identity or unique key is held, a concurrent write) re-runs the whole
    /// callback after a jittered back-off; <paramref name="onRetry"/> is called before each re-run. Domain exceptions thrown
    /// by the callback pass straight through and nothing is committed. After <paramref name="attempts"/> the unit of work
    /// fails with <see cref="SubscriptionUsageConflictException"/>.
    /// </summary>
    public async Task<T> RunAsync<T>(Func<LedgerSession, CancellationToken, Task<T>> callback, CancellationToken token,
        Action onRetry = null, int attempts = DefaultAttempts)
    {
        ArgumentNullException.ThrowIfNull(callback);
        string lastCode = null;
        for (int attempt = 1; attempt <= attempts; attempt++)
        {
            token.ThrowIfCancellationRequested();
            using var unit = store.Begin();
            var session = new LedgerSession(store, unit);
            try
            {
                var result = await callback(session, token);
                await session.CommitAsync(token);
                return result;
            }
            catch (HolonConflictException conflict)
            {
                lastCode = conflict.Code;
                if (attempt == attempts) break;
                onRetry?.Invoke();
                // Jitter so replicas that collided do not collide again in lock-step.
                await Task.Delay(TimeSpan.FromMilliseconds(Random.Shared.Next(5, 15 * attempt + 10)), token);
            }
        }
        throw new SubscriptionUsageConflictException(
            ContendedCode + ": the ledger changed concurrently " + attempts + " times in a row (" + lastCode + "); retry the request.");
    }
}
