using Xunit;

/// <summary>Mint quotas and Founders holdings against a real MongoDB replica set.</summary>
public sealed class MintLimitsStoreTests : IAsyncLifetime
{
    private LoopbackFounders world;

    public async Task InitializeAsync() => world = await LoopbackFounders.CreateAsync();
    public async Task DisposeAsync() => await world.DisposeAsync();

    [Fact]
    public Task ParallelReservationsNeverPassTheLimit() => MintScenarios.ParallelReservationsNeverPassTheLimit(world);

    [Fact]
    public Task AFounderHoldingCountsAndOnlyTheShopPathCanWriteIt() => MintScenarios.AFounderHoldingCountsAndOnlyTheShopPathCanWriteIt(world);
}
