using System;
using System.Globalization;
using System.Threading;
using System.Threading.Tasks;
using NextGenSoftware.OASIS.API.Core.Holons;
using NextGenSoftware.OASIS.API.ONODE.WebAPI.Services.OurWorld;

namespace NextGenSoftware.OASIS.API.ONODE.WebAPI.Services.Places;

/// <summary>One daily credit pool shared by all replicas and key rotations. The pool is one counter holon per UTC day that keeps
/// its current version only; a reservation is a revision-checked change, so replicas can never jointly exceed the limit.</summary>
public sealed class PlaceCreditBudget
{
    public const int DailyLimit = 1000;
    private const string Kind = "places.budget";
    private const int Attempts = 64;
    private readonly OurWorldHolonStore store;
    private readonly string pool;
    private readonly Func<DateTime> clock;
    public PlaceCreditBudget(OurWorldHolonStore store, string pool = "our-world-places", Func<DateTime> utcNow = null)
    {
        this.store = store ?? throw new ArgumentNullException(nameof(store));
        this.pool = pool;
        clock = utcNow ?? (() => DateTime.UtcNow);
    }
    public Guid CurrentId => OurWorldHolonStore.IdFor(Kind, "geoapify:" + pool + ":" + clock().ToString("yyyy-MM-dd", CultureInfo.InvariantCulture));

    public async Task Reserve(int credits, CancellationToken token)
    {
        if (credits < 1 || credits > DailyLimit) throw new ArgumentOutOfRangeException(nameof(credits));
        var id = CurrentId;
        bool reserved = await store.Run(async unit =>
        {
            var counter = await unit.Find(id, Kind, token);
            if (counter == null)
            {
                counter = unit.New(Kind, id);
                counter.Set(HolonRevisionHistory.MetadataKey, HolonRevisionHistory.CurrentOnly);
                counter.Set("used", credits);
                unit.Add(counter);
            }
            else
            {
                if (counter.Int("used") > DailyLimit - credits) return false;
                counter.Set("used", counter.Int("used") + credits);
                unit.Update(counter);
            }
            await unit.Commit(token);
            return true;
        }, token, attempts: Attempts);
        if (!reserved)
            throw new InvalidOperationException("The app's free daily place-data allowance has been reached. No paid requests will be made.");
    }

    public async Task<int> Used(CancellationToken token)
    {
        using var unit = store.Begin();
        return (await unit.Find(CurrentId, Kind, token))?.Int("used") ?? 0;
    }
}
