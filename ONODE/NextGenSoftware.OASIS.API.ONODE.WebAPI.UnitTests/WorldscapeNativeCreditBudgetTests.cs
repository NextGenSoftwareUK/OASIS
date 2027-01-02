using NextGenSoftware.OASIS.API.ONODE.WebAPI.Services.OurWorld;
using NextGenSoftware.OASIS.API.ONODE.WebAPI.Services.Places;

namespace NextGenSoftware.OASIS.API.ONODE.WebAPI.UnitTests;

public sealed class WorldscapeNativeCreditBudgetTests
{
    [OurWorldNativeFact]
    public async Task TwoServersReservingAtOnceNeverExceedTheFreeAppLimit()
    {
        await using var fixture = await OurWorldNativeFixture.Create("places");
        string pool = "credit-control-" + Guid.NewGuid().ToString("N");
        var budget = new PlaceCreditBudget(fixture.Store, pool);
        var other = new PlaceCreditBudget(fixture.AnotherServer(), pool);
        await budget.Reserve(990, default);
        var attempts = Enumerable.Range(0, 20).Select(async i =>
        {
            try { await (i % 2 == 0 ? budget : other).Reserve(5, default); return true; }
            catch (InvalidOperationException ex) when (ex is not HolonStoreException and not HolonConflictException) { return false; }
        });
        Assert.Equal(2, (await Task.WhenAll(attempts)).Count(accepted => accepted));
        Assert.Equal(PlaceCreditBudget.DailyLimit, await other.Used(default));
        var refused = await Assert.ThrowsAsync<InvalidOperationException>(() => budget.Reserve(5, default));
        Assert.Contains("allowance", refused.Message);
    }
}
