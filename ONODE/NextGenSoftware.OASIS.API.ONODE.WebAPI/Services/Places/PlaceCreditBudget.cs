using System;
using System.Globalization;
using System.Threading;
using System.Threading.Tasks;
using NextGenSoftware.OASIS.API.ONODE.WebAPI.Services.OurWorld;

namespace NextGenSoftware.OASIS.API.ONODE.WebAPI.Services.Places;

/// <summary>One daily credit pool shared by all replicas and key rotations. The pool is one holon per UTC day; a reservation is
/// Core's bounded counter (a revision-checked read-modify-write), so concurrent replicas can never jointly exceed the limit.</summary>
public sealed class PlaceCreditBudget
{
    public const int DailyLimit = 1000;
    public const string CounterField = "used";
    private readonly OurWorldHolonStore store;
    private readonly string pool;
    private readonly Func<DateTime> clock;
    public PlaceCreditBudget(OurWorldHolonStore store, string pool = "our-world-places", Func<DateTime> utcNow = null)
    {
        this.store = store ?? throw new ArgumentNullException(nameof(store));
        this.pool = pool;
        clock = utcNow ?? (() => DateTime.UtcNow);
    }
    public string CurrentId => "geoapify:" + pool + ":" + clock().ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);

    public async Task Reserve(int credits, CancellationToken token)
    {
        if (credits < 1 || credits > DailyLimit) throw new ArgumentOutOfRangeException(nameof(credits));
        token.ThrowIfCancellationRequested();
        var outcome = await store.Manager.AddToBoundedCounterAsync(CurrentId, store.Actor, CounterField, credits, DailyLimit,
            maxAttempts: 32, providerType: store.Authority);
        if (outcome.IsError)
            throw new HolonStoreException(outcome.ErrorCode ?? "PLACE_BUDGET_FAILED", outcome.Message, outcome.Exception);
        if (!outcome.Result.Applied)
            throw new InvalidOperationException("The app's free daily place-data allowance has been reached. No paid requests will be made.");
    }
}
