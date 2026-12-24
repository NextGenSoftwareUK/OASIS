using NextGenSoftware.OASIS.API.ONODE.WebAPI.Services.Places;

namespace NextGenSoftware.OASIS.API.ONODE.WebAPI.UnitTests;

public sealed class WorldscapeNativeCreditBudgetTests
{
    [OurWorldNativeFact]
    public async Task ConcurrentReservationsNeverExceedTheFreeAppLimit()
    {
        await using var fixture = await OurWorldNativeFixture.Create("places");
        string pool = "credit-control-" + Guid.NewGuid().ToString("N");
        var budget = new PlaceCreditBudget(fixture.Store, pool);
        // Today's pool already holds 990 of 1000 credits.
        var seeded = await fixture.Store.Manager.AddToBoundedCounterAsync(budget.CurrentId, fixture.Store.Actor, PlaceCreditBudget.CounterField, 990,
            PlaceCreditBudget.DailyLimit, providerType: fixture.Store.Authority);
        Assert.False(seeded.IsError, seeded.Message);
        var attempts = Enumerable.Range(0, 20).Select(async _ =>
        {
            try { await new PlaceCreditBudget(fixture.Store, pool).Reserve(5, default); return true; }
            catch (InvalidOperationException ex) when (ex is not Services.OurWorld.HolonStoreException) { return false; }
        });
        Assert.Equal(2, (await Task.WhenAll(attempts)).Count(accepted => accepted));
        var settled = await fixture.Store.Manager.AddToBoundedCounterAsync(budget.CurrentId, fixture.Store.Actor, PlaceCreditBudget.CounterField, 0,
            PlaceCreditBudget.DailyLimit, providerType: fixture.Store.Authority);
        Assert.Equal(PlaceCreditBudget.DailyLimit, settled.Result.Value);
        var refused = await Assert.ThrowsAsync<InvalidOperationException>(() => budget.Reserve(5, default));
        Assert.Contains("allowance", refused.Message);
    }
}
