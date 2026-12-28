using System;
using System.Linq;
using System.Threading.Tasks;
using FluentAssertions;
using NextGenSoftware.OASIS.API.Core.Enums;
using NextGenSoftware.OASIS.API.Core.Managers;
using NextGenSoftware.OASIS.API.DNA;
using Xunit;

namespace NextGenSoftware.OASIS.API.Core.UnitTests.HyperDrive;

public sealed class KarmaHistoryPagingTests
{
    private static (KarmaManager Karma, HolonManager Holons) Instance(ConditionalHolonStore store, bool conditionalWrites = true)
    {
        var dna = new OASISDNA { OASIS = new NextGenSoftware.OASIS.API.DNA.OASIS {
            HyperDriveMode = HyperDriveModes.Legacy,
            StorageProviders = new StorageProviderSettings { LogSwitchingProviders = false } } };
        var provider = store.NewProvider(ProviderType.SQLLiteDBOASIS, "history-paging", conditionalWrites);
        var providers = new ProviderManager(null, dna) { IsAutoFailOverEnabled = false, IsAutoReplicationEnabled = false, IsAutoLoadBalanceEnabled = false };
        providers.RegisterProvider(provider.Object);
        providers.SetAndActivateCurrentStorageProvider(provider.Object).IsError.Should().BeFalse();
        return (new KarmaManager(provider.Object, dna, providers), new HolonManager(null, dna, providers));
    }

    private static async Task Award(KarmaManager karma, Guid avatar, int count, int from = 1)
    {
        for (var i = from; i < from + count; i++)
            (await karma.AddKarmaAsync(avatar, i, KarmaSourceType.Game, "award " + i)).IsError.Should().BeFalse();
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task OldTransactionsMoveToPagesAndNothingIsLost(bool conditionalWrites)
    {
        var instance = Instance(new ConditionalHolonStore(), conditionalWrites);
        var avatar = Guid.NewGuid();
        await Award(instance.Karma, avatar, 450);
        const long total = 450 * 451 / 2;

        var record = (await instance.Holons.ReadAllSettingsAsync(avatar, "karma")).Result;
        ((System.Collections.IEnumerable)record["history"]).Cast<object>().Count().Should().BeLessThan(KarmaManager.SealHistoryAt);
        Convert.ToInt64(record["karmaTransactions"]).Should().Be(450);
        (await instance.Karma.GetKarmaAsync(avatar)).Result.Should().Be(total);

        var all = (await instance.Karma.GetKarmaHistoryAsync(avatar, 1000)).Result;
        all.Select(t => t.Amount).Should().BeEquivalentTo(Enumerable.Range(1, 450).Select(i => (long)i));
        var deep = (await instance.Karma.GetKarmaHistoryAsync(avatar, 3, 300)).Result;
        deep.Should().HaveCount(3);
        deep.Should().BeEquivalentTo(all.Skip(300).Take(3), options => options.WithStrictOrdering());
        var stats = (await instance.Karma.GetKarmaStatsAsync(avatar)).Result;
        Convert.ToInt64(stats["transactionCount"]).Should().Be(450);
        Convert.ToInt64(stats["totalEarned"]).Should().Be(total);
    }

    [Fact]
    public async Task TwoInstancesAwardingAcrossAPageBoundaryKeepEveryTransactionOnce()
    {
        var store = new ConditionalHolonStore();
        var one = Instance(store);
        var two = Instance(store);
        var avatar = Guid.NewGuid();
        await Award(one.Karma, avatar, KarmaManager.SealHistoryAt - 1);

        store.RaceTheNextReads(2);
        await Task.WhenAll(Award(one.Karma, avatar, 1, 1000), Award(two.Karma, avatar, 1, 2000));

        var all = (await one.Karma.GetKarmaHistoryAsync(avatar, 1000)).Result;
        all.Should().HaveCount(KarmaManager.SealHistoryAt + 1);
        all.Select(t => t.Id).Should().OnlyHaveUniqueItems();
    }

    [Fact]
    public async Task AGardenRewardReplayedAfterItsTransactionWasPagedOutIsNotCreditedAgain()
    {
        var instance = Instance(new ConditionalHolonStore());
        var avatar = Guid.NewGuid();
        var operation = Guid.NewGuid();
        var plant = Guid.NewGuid();
        var earned = DateTime.UtcNow;
        await instance.Karma.CreditGardenRewardAsync(avatar, operation, plant, 7, "watered", earned);
        await Award(instance.Karma, avatar, KarmaManager.SealHistoryAt);
        var before = (await instance.Karma.GetKarmaAsync(avatar)).Result;

        await instance.Karma.CreditGardenRewardAsync(avatar, operation, plant, 7, "watered", earned);
        var mismatch = await instance.Karma.CreditGardenRewardAsync(avatar, operation, plant, 8, "watered", earned);

        (await instance.Karma.GetKarmaAsync(avatar)).Result.Should().Be(before);
        mismatch.IsError.Should().BeTrue();
    }
}
