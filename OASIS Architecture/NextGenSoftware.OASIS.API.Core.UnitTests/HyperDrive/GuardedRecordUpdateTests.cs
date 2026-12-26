using FluentAssertions;
using NextGenSoftware.OASIS.API.Core.Enums;
using NextGenSoftware.OASIS.API.Core.Managers;
using NextGenSoftware.OASIS.API.DNA;

namespace NextGenSoftware.OASIS.API.Core.UnitTests.HyperDrive;

public sealed class GuardedRecordUpdateTests
{
    private static (KarmaManager Karma, HolonManager Holons, CompetitionManager Competition) Instance(ConditionalHolonStore store, bool conditionalWrites)
    {
        var dna = new OASISDNA { OASIS = new NextGenSoftware.OASIS.API.DNA.OASIS {
            HyperDriveMode = HyperDriveModes.Legacy,
            StorageProviders = new StorageProviderSettings { LogSwitchingProviders = false } } };
        var provider = store.NewProvider(ProviderType.SQLLiteDBOASIS, "guarded-update", conditionalWrites);
        var providers = new ProviderManager(null, dna) { IsAutoFailOverEnabled = false, IsAutoReplicationEnabled = false, IsAutoLoadBalanceEnabled = false };
        providers.RegisterProvider(provider.Object);
        providers.SetAndActivateCurrentStorageProvider(provider.Object).IsError.Should().BeFalse();
        return (new KarmaManager(provider.Object, dna, providers), new HolonManager(null, dna, providers),
            new CompetitionManager(null, dna, providers));
    }

    [Fact]
    public async Task TwoInstancesAwardingAtOnceLoseNothingOnAConditionalProvider()
    {
        var store = new ConditionalHolonStore(); var avatar = Guid.NewGuid();
        var one = Instance(store, true); var two = Instance(store, true);
        (await one.Karma.AddKarmaAsync(avatar, 1, KarmaSourceType.Game, "first")).IsError.Should().BeFalse();
        store.RaceTheNextReads(2);

        var results = await Task.WhenAll(
            one.Karma.AddKarmaAsync(avatar, 10, KarmaSourceType.Game, "one"),
            two.Karma.AddKarmaAsync(avatar, 100, KarmaSourceType.Game, "two"));

        results.Should().OnlyContain(r => !r.IsError && !r.IsWarning);
        (await one.Karma.GetKarmaAsync(avatar)).Result.Should().Be(111);
        (await one.Karma.GetKarmaHistoryAsync(avatar)).Result.Should().HaveCount(3);
        store.Conflicts.Should().BeGreaterThan(0);
    }

    [Fact]
    public async Task ParallelAwardsInOneInstanceLoseNothingAndWarnWithoutConditionalWrites()
    {
        var store = new ConditionalHolonStore(); var avatar = Guid.NewGuid();
        var instance = Instance(store, false);

        var results = await Task.WhenAll(Enumerable.Range(0, 8)
            .Select(i => instance.Karma.AddKarmaAsync(avatar, 5, KarmaSourceType.Game, "award " + i)));

        results.Should().OnlyContain(r => !r.IsError && r.IsWarning);
        results[0].MetaData[HolonManager.WarningCodeMetaDataKey].Should().Be(HolonManager.UpdateNotConcurrencySafeWarningCode);
        (await instance.Karma.GetKarmaAsync(avatar)).Result.Should().Be(40);
    }

    [Fact]
    public async Task WithoutConditionalWritesAnUpdateIsRefusedAndWritesNothing()
    {
        var store = new ConditionalHolonStore();
        var instance = Instance(store, false);

        var result = await instance.Holons.UpdateRecordAsync<int>(Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(),
            _ => throw new InvalidOperationException("A refused update must not be decided."));

        result.IsError.Should().BeTrue();
        result.ErrorCode.Should().Be(HolonManager.UpdateRequiresRevisionChecksErrorCode);
        store.Records().Should().BeEmpty();
    }

    [Fact]
    public async Task WithoutConditionalWritesALeaderboardScoreIsRefused()
    {
        var store = new ConditionalHolonStore();
        var instance = Instance(store, false);

        var result = await instance.Competition.UpdateAvatarScoreAsync(Guid.NewGuid(), CompetitionType.ChatSessions, SeasonType.Daily, 5);

        result.IsError.Should().BeTrue();
        store.Records().Should().BeEmpty();
    }

    [Fact]
    public async Task WithoutConditionalWritesAPlainSettingIsSavedWithTheWarning()
    {
        var store = new ConditionalHolonStore(); var avatar = Guid.NewGuid();
        var instance = Instance(store, false);

        var result = await instance.Holons.SaveSettingAsync(avatar, "custom", "theme", "dark");

        result.IsError.Should().BeFalse(result.Message);
        result.MetaData[HolonManager.WarningCodeMetaDataKey].Should().Be(HolonManager.UpdateNotConcurrencySafeWarningCode);
        store.Records().Should().HaveCount(1);
    }

    [Fact]
    public async Task WithoutConditionalWritesAProtectedSettingIsRefusedAndWritesNothing()
    {
        var store = new ConditionalHolonStore();
        var instance = Instance(store, false);

        var result = await instance.Holons.SaveProtectedSettingAsync(Guid.NewGuid(), "subscription", "plan", "gold");

        result.IsError.Should().BeTrue();
        result.ErrorCode.Should().Be(HolonManager.UpdateRequiresRevisionChecksErrorCode);
        store.Records().Should().BeEmpty();
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task ParallelSettingsSavesKeepEveryKey(bool conditionalWrites)
    {
        var store = new ConditionalHolonStore(); var avatar = Guid.NewGuid();
        var instance = Instance(store, conditionalWrites);

        var results = await Task.WhenAll(Enumerable.Range(0, 6)
            .Select(i => instance.Holons.SaveSettingAsync(avatar, "custom", "key" + i, "value")));

        results.Should().OnlyContain(r => !r.IsError && r.IsWarning == !conditionalWrites);
        (await instance.Holons.ReadAllSettingsAsync(avatar, "custom")).Result.Keys
            .Should().Contain(Enumerable.Range(0, 6).Select(i => "key" + i));
    }
}
