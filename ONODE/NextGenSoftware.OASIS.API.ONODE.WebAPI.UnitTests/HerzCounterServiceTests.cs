using FluentAssertions;
using NextGenSoftware.OASIS.API.Core.Enums;
using NextGenSoftware.OASIS.API.Core.Managers;
using NextGenSoftware.OASIS.API.DNA;
using NextGenSoftware.OASIS.API.ONODE.WebAPI.Services;

namespace NextGenSoftware.OASIS.API.ONODE.WebAPI.UnitTests;

public sealed class HerzCounterServiceTests
{
    private static DistributedHerzCounterService Instance(ConditionalHolonStore store, bool conditionalWrites = true)
    {
        var dna = new OASISDNA { OASIS = new NextGenSoftware.OASIS.API.DNA.OASIS {
            HyperDriveMode = HyperDriveModes.Legacy,
            StorageProviders = new StorageProviderSettings { LogSwitchingProviders = false } } };
        var provider = store.NewProvider(ProviderType.SQLLiteDBOASIS, "herz-counter", conditionalWrites);
        var providers = new ProviderManager(null, dna) { IsAutoFailOverEnabled = false, IsAutoReplicationEnabled = false, IsAutoLoadBalanceEnabled = false };
        providers.RegisterProvider(provider.Object);
        providers.SetAndActivateCurrentStorageProvider(provider.Object).IsError.Should().BeFalse();
        return new DistributedHerzCounterService(new HolonManager(null, dna, providers));
    }

    [Fact]
    public async Task WithoutConditionalWritesNoNumberIsIssued()
    {
        var store = new ConditionalHolonStore();
        var service = Instance(store, false);
        await FluentActions.Awaiting(() => service.NextValueAsync()).Should().ThrowAsync<InvalidOperationException>();
    }

    [Fact]
    public async Task NumbersAreSequentialAcrossRestarts()
    {
        var store = new ConditionalHolonStore();
        (await Instance(store).NextValueAsync()).Should().Be(1);
        (await Instance(store).NextValueAsync()).Should().Be(2);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task TwoInstancesIssuingAtOnceNeverShareANumber(bool counterExists)
    {
        var store = new ConditionalHolonStore();
        var first = Instance(store);
        var second = Instance(store);
        var taken = counterExists ? await first.NextValueAsync() : 0;
        store.RaceTheNextReads(2);

        var issued = await Task.WhenAll(first.NextValueAsync(), second.NextValueAsync());

        issued.Should().BeEquivalentTo(new[] { taken + 1, taken + 2 });
        store.Conflicts.Should().Be(1, "both decided on the same version, so the second write had to be refused");
    }
}
