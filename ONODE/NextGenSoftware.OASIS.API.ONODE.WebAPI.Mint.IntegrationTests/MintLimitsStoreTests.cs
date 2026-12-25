using Xunit;
using NextGenSoftware.OASIS.API.Core.Objects.NFT;

/// <summary>Mint quotas and Founders holdings against a real MongoDB replica set.</summary>
public sealed class MintLimitsStoreTests : IAsyncLifetime
{
    private LoopbackFounders world;

    public async Task InitializeAsync() => world = await LoopbackFounders.CreateAsync();
    public async Task DisposeAsync() => await world.DisposeAsync();

    [Fact]
    public Task ParallelReservationsNeverPassTheLimit() => MintScenarios.ParallelReservationsNeverPassTheLimit(world);

    public static IEnumerable<object[]> Plans() => MintScenarios.PlanLimits.Select(x => new object[] { x.Plan, x.Meter, x.Limit });

    [Theory]
    [MemberData(nameof(Plans))]
    public Task APlanMintsUpToItsLimitThenIsRefused(string plan, MintMeter meter, int limit) =>
        MintScenarios.APlanMintsUpToItsLimitThenIsRefused(world, plan, meter, limit);

    [Fact]
    public Task AFounderHoldingCountsAndOnlyTheShopPathCanWriteIt() => MintScenarios.AFounderHoldingCountsAndOnlyTheShopPathCanWriteIt(world);
}
