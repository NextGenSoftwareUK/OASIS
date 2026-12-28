using FluentAssertions;
using Moq;
using NextGenSoftware.OASIS.API.Core.Enums;
using NextGenSoftware.OASIS.API.Core.Helpers;
using NextGenSoftware.OASIS.API.Core.Holons;
using NextGenSoftware.OASIS.API.Core.Interfaces;
using NextGenSoftware.OASIS.API.Core.Managers;
using NextGenSoftware.OASIS.API.Core.Objects.NFT;
using NextGenSoftware.OASIS.Common;
using NextGenSoftware.Utilities;

namespace NextGenSoftware.OASIS.API.Core.UnitTests;

public partial class CosmicTrackingTests
{
    private static readonly DateTime MintNow = new(2026, 12, 23, 12, 0, 0, DateTimeKind.Utc);

    /// <summary>A store enforcing the conditional-write contract: create-only on null, exact revision otherwise.
    /// <see cref="Record"/> is the last month record written.</summary>
    private sealed class CounterStore
    {
        public readonly object Gate = new();
        public readonly Dictionary<Guid, (IHolon Holon, Guid Revision)> Records = new();
        public IHolon? Record;
        public int Conflicts;
        public bool Down;
        public Func<int>? BeforeWrite;
    }

    [Theory]
    [InlineData("")]
    [InlineData(null)]
    public async Task WithNoRecordIdKeyNothingIsCountedAndTheErrorSaysWhy(string? key)
    {
        var (manager, store) = CounterFixture(v2: false);
        manager.OASISDNA.OASIS.Security.RecordIdKey = key;

        var reserved = await manager.ReserveMintAsync(Guid.NewGuid(), MintMeter.Normal, 1, 2, "key", "fingerprint", Guid.NewGuid(), MintNow);
        var view = await manager.GetMintAllowanceAsync(Guid.NewGuid(), MintMeter.Normal, 2, Guid.NewGuid(), MintNow);

        reserved.IsError.Should().BeTrue();
        reserved.ErrorCode.Should().Be(SystemRecordIds.KeyMissingCode);
        reserved.Message.Should().Be(SystemRecordIds.KeyMissingMessage);
        view.ErrorCode.Should().Be(SystemRecordIds.KeyMissingCode);
        store.Record.Should().BeNull();
    }

    private static (HolonManager Manager, CounterStore Store) CounterFixture(bool v2)
    {
        var fixture = CounterStoreFixture(v2);
        return (fixture.Manager, fixture.Store);
    }

    private static (HolonManager Manager, CounterStore Store, ProviderManager Providers) CounterStoreFixture(bool v2)
    {
        var fixture = Fixture(v2, conditional: true);
        fixture.Manager.OASISDNA.OASIS.StorageProviders.AutoFailOverProviders = "SQLLiteDBOASIS, Neo4jOASIS";
        // The month's record id is derived from this key.
        fixture.Manager.OASISDNA.OASIS.Security = new NextGenSoftware.OASIS.API.DNA.SecuritySettings { RecordIdKey = "mint-allowance-unit-test-key" };
        var store = new CounterStore();
        fixture.Provider.Setup(p => p.LoadHolonAsync(It.IsAny<Guid>(), false, It.IsAny<bool>(), 0, true, false, 0))
            .ReturnsAsync((Guid id, bool a, bool b, int c, bool d, bool e, int f) =>
            {
                lock (store.Gate)
                {
                    if (store.Down)
                        return new OASISResult<IHolon> { IsError = true, ErrorCode = "CONTROLLED_OUTAGE", Message = "down" };
                    if (!store.Records.TryGetValue(id, out var held))
                        return new OASISResult<IHolon> { IsError = true, ErrorCode = OASISResultErrorCodes.RecordNotFound, Message = "missing" };
                    var copy = new Holon { Id = held.Holon.Id, ParentHolonId = held.Holon.ParentHolonId, CreatedByAvatarId = held.Holon.CreatedByAvatarId,
                        MetaData = new Dictionary<string, object>(held.Holon.MetaData) };
                    CosmicConcurrency.SetProviderRevisionId(copy, ProviderType.SQLLiteDBOASIS, held.Revision);
                    return new OASISResult<IHolon>(copy) { IsLoaded = true };
                }
            });
        fixture.Provider.As<IConditionalHolonStorageProvider>()
            .Setup(p => p.ExecuteConditionalHolonWriteAsync(It.IsAny<ConditionalHolonWriteRequest>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((ConditionalHolonWriteRequest request, CancellationToken _) =>
            {
                store.BeforeWrite?.Invoke();
                lock (store.Gate)
                {
                    var expected = request.Write.Conditions.Single().ExpectedRevisionId;
                    var id = request.Roots.Single().Id;
                    var matches = !store.Records.TryGetValue(id, out var held) ? expected == null : expected == held.Revision;
                    if (!matches)
                    {
                        store.Conflicts++;
                        return new OASISResult<IEnumerable<IHolon>> { IsError = true, ErrorCode = CosmicConcurrencyException.Code, Message = "stale" };
                    }
                    var root = request.Roots.Single();
                    var written = new Holon { Id = root.Id, ParentHolonId = root.ParentHolonId, CreatedByAvatarId = root.CreatedByAvatarId,
                        MetaData = new Dictionary<string, object>(root.MetaData) };
                    var revision = Guid.NewGuid();
                    store.Records[root.Id] = (written, revision);
                    if (written.MetaData.ContainsKey("mintLedger"))
                        store.Record = written;
                    var saved = new Holon { Id = root.Id, ParentHolonId = root.ParentHolonId, CreatedByAvatarId = root.CreatedByAvatarId, MetaData = new Dictionary<string, object>(root.MetaData) };
                    CosmicConcurrency.SetProviderRevisionId(saved, ProviderType.SQLLiteDBOASIS, revision);
                    return new OASISResult<IEnumerable<IHolon>>(new List<IHolon> { saved }) { IsSaved = true };
                }
            });
        return (fixture.Manager, store, fixture.Providers);
    }

    /// <summary>A second store, made current as a failover would, that holds nothing or an older copy of the month.</summary>
    private static Mock<IOASISStorageProvider> FailOverTo(ProviderManager providers, IHolon? stale)
    {
        var other = new Mock<IOASISStorageProvider>(); other.SetupAllProperties();
        other.Object.ProviderType = new EnumValue<ProviderType>(ProviderType.Neo4jOASIS);
        other.Object.ProviderCategory = new EnumValue<ProviderCategory>(ProviderCategory.Storage);
        other.Object.ProviderName = "failover-store"; other.Object.IsProviderActivated = true;
        other.Setup(v => v.ActivateProvider()).Returns(new OASISResult<bool>(true));
        other.Setup(p => p.LoadHolonAsync(It.IsAny<Guid>(), false, It.IsAny<bool>(), 0, true, false, 0))
            .ReturnsAsync(stale == null
                ? new OASISResult<IHolon> { IsError = true, ErrorCode = OASISResultErrorCodes.RecordNotFound, Message = "missing" }
                : new OASISResult<IHolon>(stale) { IsLoaded = true });
        providers.RegisterProvider(other.Object);
        providers.SetAndActivateCurrentStorageProvider(ProviderType.Neo4jOASIS).IsError.Should().BeFalse();
        providers.CurrentStorageProviderType.Value.Should().Be(ProviderType.Neo4jOASIS);
        return other;
    }

    [Fact]
    public async Task OnV2TheCountSitsOnTheFirstStoreOfTheV2List()
    {
        var (manager, _, providers) = CounterStoreFixture(v2: true);
        manager.OASISDNA.OASIS.StorageProviders.AutoFailOverProviders = "Neo4jOASIS, SQLLiteDBOASIS";
        manager.OASISDNA.OASIS.OASISHyperDriveConfig = new NextGenSoftware.OASIS.API.Core.Configuration.OASISHyperDriveConfig {
            AutoFailoverProviders = new List<string> { "SQLLiteDBOASIS", "Neo4jOASIS" } };
        var other = FailOverTo(providers, null);
        Guid avatar = Guid.NewGuid(), system = Guid.NewGuid();
        (await manager.ReserveMintAsync(avatar, MintMeter.Normal, 5, 7, "first", "a", system, MintNow)).IsError.Should().BeFalse();

        var over = await manager.ReserveMintAsync(avatar, MintMeter.Normal, 3, 7, "second", "b", system, MintNow);

        over.ErrorCode.Should().Be(MintAllowanceMonth.LimitReachedCode);
        other.Verify(p => p.LoadHolonAsync(It.IsAny<Guid>(), false, It.IsAny<bool>(), 0, true, false, 0), Times.Never);
    }

    [Theory]
    [InlineData(true, true)]
    [InlineData(true, false)]
    [InlineData(false, true)]
    [InlineData(false, false)]
    public async Task AfterAFailoverTheMonthIsStillCountedOnItsOwnStore(bool v2, bool staleCopy)
    {
        var (manager, store, providers) = CounterStoreFixture(v2);
        Guid avatar = Guid.NewGuid(), system = Guid.NewGuid();
        (await manager.ReserveMintAsync(avatar, MintMeter.Normal, 1, 7, "first", "a", system, MintNow)).IsError.Should().BeFalse();
        IHolon? older = staleCopy ? store.Record : null;
        (await manager.ReserveMintAsync(avatar, MintMeter.Normal, 4, 7, "second", "b", system, MintNow)).IsError.Should().BeFalse();
        var other = FailOverTo(providers, older);

        var over = await manager.ReserveMintAsync(avatar, MintMeter.Normal, 3, 7, "third", "c", system, MintNow);

        over.IsError.Should().BeTrue();
        over.ErrorCode.Should().Be(MintAllowanceMonth.LimitReachedCode);
        (await manager.GetMintAllowanceAsync(avatar, MintMeter.Normal, 7, system, MintNow)).Result.Left.Should().Be(2);
        other.Verify(p => p.LoadHolonAsync(It.IsAny<Guid>(), false, It.IsAny<bool>(), 0, true, false, 0), Times.Never);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task AStoreThatFailsAfterTheClaimKeepsItAndRefusesFurtherMints(bool v2)
    {
        var (manager, store, providers) = CounterStoreFixture(v2);
        Guid avatar = Guid.NewGuid(), system = Guid.NewGuid();
        var held = await manager.ReserveMintAsync(avatar, MintMeter.Normal, 5, 7, "first", "a", system, MintNow);
        held.IsError.Should().BeFalse();
        store.Down = true;
        FailOverTo(providers, null);

        var settled = await manager.SettleMintAsync(held.Result.Reservation, 0, 5, "{}", system, MintNow);
        var next = await manager.ReserveMintAsync(avatar, MintMeter.Normal, 1, 7, "second", "b", system, MintNow);
        var view = await manager.GetMintAllowanceAsync(avatar, MintMeter.Normal, 7, system, MintNow);

        foreach (var (failed, message) in new[] { (settled.IsError, settled.Message), (next.IsError, next.Message), (view.IsError, view.Message) })
        {
            failed.Should().BeTrue();
            message.Should().StartWith(HolonManager.MintStoreUnavailableMessage);
        }
        store.Down = false;
        (await manager.GetMintAllowanceAsync(avatar, MintMeter.Normal, 7, system, MintNow)).Result.Reserved.Should().Be(5);
    }

    // Both HyperDrive modes: each reads the month's record its own way, and a first mint finds none.
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task ParallelMintReservationsNeverPassTheLimit(bool v2)
    {
        var (manager, _) = CounterFixture(v2);
        Guid avatar = Guid.NewGuid(), system = Guid.NewGuid();
        var results = await Task.WhenAll(Enumerable.Range(0, 12).Select(i => Task.Run(() =>
            manager.ReserveMintAsync(avatar, MintMeter.Normal, 2, 7, null, "f" + i, system, MintNow))));
        int reserved = results.Count(r => !r.IsError) * 2;
        reserved.Should().BeLessOrEqualTo(7);
        var view = await manager.GetMintAllowanceAsync(avatar, MintMeter.Normal, 7, system, MintNow);
        view.Result.Reserved.Should().Be(reserved);
        view.Result.Left.Should().Be(7 - reserved);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task AMintIsReservedSettledAndReplayedThroughTheStoredRecord(bool v2)
    {
        var (manager, store) = CounterFixture(v2);
        Guid avatar = Guid.NewGuid(), system = Guid.NewGuid();
        var first = await manager.ReserveMintAsync(avatar, MintMeter.Normal, 3, 7, "key-1", "same", system, MintNow);
        first.IsError.Should().BeFalse(first.Message);
        (await manager.ReserveMintAsync(avatar, MintMeter.Normal, 3, 7, "key-1", "same", system, MintNow)).ErrorCode
            .Should().Be(MintAllowanceMonth.InProgressCode);
        (await manager.SettleMintAsync(first.Result.Reservation, 3, 0, "nft-1", system, MintNow)).Result.Should().BeTrue();
        var replay = await manager.ReserveMintAsync(avatar, MintMeter.Normal, 3, 7, "key-1", "same", system, MintNow);
        replay.Result.CompletedResult.Should().Be("nft-1");
        replay.Result.Reservation.Should().BeNull();
        var view = await manager.GetMintAllowanceAsync(avatar, MintMeter.Normal, 7, system, MintNow);
        view.Result.Used.Should().Be(3);
        view.Result.ResetsUtc.Should().Be(new DateTime(2027, 1, 1, 0, 0, 0, DateTimeKind.Utc));
        store.Record!.MetaData[HolonRevisionHistory.MetadataKey].Should().Be(HolonRevisionHistory.CurrentOnly);
        store.Record.MetaData["oasisEntityType"].Should().Be("mintAllowance");
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task AJournaledRetryResumesItsReservationAndIsCountedOnce(bool v2)
    {
        var (manager, _) = CounterFixture(v2);
        Guid avatar = Guid.NewGuid(), system = Guid.NewGuid();
        var first = await manager.ReserveMintAsync(avatar, MintMeter.Compressed, 4, 4, "key-1", "same", system, MintNow, retrySafe: true);
        (await manager.SettleMintAsync(first.Result.Reservation, 1, 0, null, system, MintNow)).Result.Should().BeTrue();

        var retry = await manager.ReserveMintAsync(avatar, MintMeter.Compressed, 4, 4, "key-1", "same", system, MintNow, retrySafe: true);
        retry.IsError.Should().BeFalse(retry.Message);
        retry.Result.Reservation.Count.Should().Be(3);
        (await manager.SettleMintAsync(retry.Result.Reservation, 4, 0, "done", system, MintNow)).Result.Should().BeTrue();
        var view = await manager.GetMintAllowanceAsync(avatar, MintMeter.Compressed, 4, system, MintNow);
        view.Result.Used.Should().Be(4);
        view.Result.Reserved.Should().Be(0);
    }

    [Theory]
    [InlineData(8)]   // the same month, after finished operations are forgotten
    [InlineData(12)]  // the next month, after midnight's grace
    [InlineData(400)] // over a year later
    public async Task AFinishedJournaledMintIsNeverCountedAgainHoweverLateTheRetry(int days)
    {
        var (manager, _) = CounterFixture(v2: false);
        Guid avatar = Guid.NewGuid(), system = Guid.NewGuid();
        var first = await manager.ReserveMintAsync(avatar, MintMeter.Normal, 1, 7, "key-1", "same", system, MintNow, retrySafe: true);
        (await manager.SettleMintAsync(first.Result.Reservation, 1, 0, "nft-1", system, MintNow)).Result.Should().BeTrue();
        // Another mint in the meantime prunes the first month.
        await manager.ReserveMintAsync(avatar, MintMeter.Normal, 1, 7, "key-2", "other", system, MintNow.AddDays(8), retrySafe: true);
        var later = MintNow.AddDays(days);
        int before = (await manager.GetMintAllowanceAsync(avatar, MintMeter.Normal, 7, system, later)).Result.Left;

        var retry = await manager.ReserveMintAsync(avatar, MintMeter.Normal, 1, 7, "key-1", "same", system, later, retrySafe: true);

        retry.IsError.Should().BeFalse(retry.Message);
        retry.Result.Reservation.Should().BeNull();
        retry.Result.CompletedResult.Should().Be("nft-1");
        (await manager.GetMintAllowanceAsync(avatar, MintMeter.Normal, 7, system, later)).Result.Left.Should().Be(before);
    }

    [Fact]
    public async Task ALateRetryMintsTheRestAndCountsOnlyThoseInTheNewMonth()
    {
        var (manager, _) = CounterFixture(v2: false);
        Guid avatar = Guid.NewGuid(), system = Guid.NewGuid();
        var later = MintNow.AddDays(40);
        var first = await manager.ReserveMintAsync(avatar, MintMeter.Normal, 3, 7, "key-1", "same", system, MintNow, retrySafe: true);
        (await manager.SettleMintAsync(first.Result.Reservation, 1, 2, "one", system, MintNow)).Result.Should().BeTrue();

        var retry = await manager.ReserveMintAsync(avatar, MintMeter.Normal, 3, 7, "key-1", "same", system, later, retrySafe: true);
        retry.Result.Reservation.Count.Should().Be(2);
        // The run reports all three: the replayed one and the two new ones.
        (await manager.SettleMintAsync(retry.Result.Reservation, 3, 0, "all", system, later)).Result.Should().BeTrue();

        (await manager.GetMintAllowanceAsync(avatar, MintMeter.Normal, 7, system, MintNow)).Result.Used.Should().Be(1);
        (await manager.GetMintAllowanceAsync(avatar, MintMeter.Normal, 7, system, later)).Result.Used.Should().Be(2);
        var again = await manager.ReserveMintAsync(avatar, MintMeter.Normal, 3, 7, "key-1", "same", system, MintNow.AddDays(70), retrySafe: true);
        again.Result.CompletedResult.Should().Be("all");
    }

    [Fact]
    public async Task ALateRetryWithAChangedRequestIsRefused()
    {
        var (manager, _) = CounterFixture(v2: false);
        Guid avatar = Guid.NewGuid(), system = Guid.NewGuid();
        var first = await manager.ReserveMintAsync(avatar, MintMeter.Normal, 1, 7, "key-1", "same", system, MintNow, retrySafe: true);
        await manager.SettleMintAsync(first.Result.Reservation, 1, 0, "nft-1", system, MintNow);

        var changed = await manager.ReserveMintAsync(avatar, MintMeter.Normal, 1, 7, "key-1", "different", system, MintNow.AddDays(40), retrySafe: true);

        changed.ErrorCode.Should().Be(MintAllowanceMonth.KeyReusedCode);
    }

    [Fact]
    public async Task ALateRetryRefusedByTheLimitDoesNotForgetWhatWasAlreadyCounted()
    {
        var (manager, _) = CounterFixture(v2: false);
        Guid avatar = Guid.NewGuid(), system = Guid.NewGuid();
        var later = MintNow.AddDays(40);
        var first = await manager.ReserveMintAsync(avatar, MintMeter.Normal, 3, 3, "key-1", "same", system, MintNow, retrySafe: true);
        await manager.SettleMintAsync(first.Result.Reservation, 1, 2, "one", system, MintNow);
        await manager.ReserveMintAsync(avatar, MintMeter.Normal, 3, 3, "key-2", "other", system, later, retrySafe: true);

        var refused = await manager.ReserveMintAsync(avatar, MintMeter.Normal, 3, 3, "key-1", "same", system, later, retrySafe: true);
        var nextMonth = await manager.ReserveMintAsync(avatar, MintMeter.Normal, 3, 3, "key-1", "same", system, later.AddDays(40), retrySafe: true);

        refused.ErrorCode.Should().Be(MintAllowanceMonth.LimitReachedCode);
        nextMonth.Result.Reservation.Count.Should().Be(2);
    }

    private static bool HasKeyRecord(CounterStore store)
        => store.Records.Values.Any(record => record.Holon.MetaData.ContainsKey("mintKeyMonth"));

    [Fact]
    public async Task ARefusedKeyLeavesNoRecord()
    {
        var (manager, store) = CounterFixture(v2: false);

        var refused = await manager.ReserveMintAsync(Guid.NewGuid(), MintMeter.Normal, 2, 1, "key-1", "same", Guid.NewGuid(), MintNow, retrySafe: true);

        refused.ErrorCode.Should().Be(MintAllowanceMonth.LimitReachedCode);
        HasKeyRecord(store).Should().BeFalse();
    }

    [Fact]
    public async Task AnOperationSavedBeforeKeyRecordsIsFoundJustAfterItsMonthAndKept()
    {
        var (manager, store) = CounterFixture(v2: false);
        Guid avatar = Guid.NewGuid(), system = Guid.NewGuid();
        // Saved as before: not marked journaled, no key record.
        var first = await manager.ReserveMintAsync(avatar, MintMeter.Normal, 1, 7, "key-1", "same", system, MintNow);
        await manager.SettleMintAsync(first.Result.Reservation, 1, 0, "nft-1", system, MintNow);
        HasKeyRecord(store).Should().BeFalse();
        var nextMonth = new DateTime(2027, 1, 3, 0, 0, 0, DateTimeKind.Utc);

        var retry = await manager.ReserveMintAsync(avatar, MintMeter.Normal, 1, 7, "key-1", "same", system, nextMonth, retrySafe: true);
        var muchLater = await manager.ReserveMintAsync(avatar, MintMeter.Normal, 1, 7, "key-1", "same", system, nextMonth.AddDays(90), retrySafe: true);

        retry.Result.CompletedResult.Should().Be("nft-1");
        muchLater.Result.CompletedResult.Should().Be("nft-1");
        (await manager.GetMintAllowanceAsync(avatar, MintMeter.Normal, 7, system, nextMonth)).Result.Left.Should().Be(7);
    }

    [Fact]
    public async Task AStopBeforeTheKeyRecordIsWrittenIsMadeGoodByTheRetry()
    {
        var (manager, store) = CounterFixture(v2: false);
        Guid avatar = Guid.NewGuid(), system = Guid.NewGuid();
        await manager.ReserveMintAsync(avatar, MintMeter.Normal, 1, 7, "key-1", "same", system, MintNow, retrySafe: true);
        foreach (var id in store.Records.Where(record => record.Value.Holon.MetaData.ContainsKey("mintKeyMonth")).Select(record => record.Key).ToList())
            store.Records.Remove(id);

        var retry = await manager.ReserveMintAsync(avatar, MintMeter.Normal, 1, 7, "key-1", "same", system, MintNow, retrySafe: true);

        retry.Result.Reservation.Count.Should().Be(1);
        HasKeyRecord(store).Should().BeTrue();
        (await manager.GetMintAllowanceAsync(avatar, MintMeter.Normal, 7, system, MintNow)).Result.Reserved.Should().Be(1);
    }

    [Fact]
    public async Task TwoAttemptsEitherSideOfMidnightAreHeldOnce()
    {
        var (manager, store) = CounterFixture(v2: false);
        Guid avatar = Guid.NewGuid(), system = Guid.NewGuid();
        var before = new DateTime(2026, 12, 31, 23, 59, 59, DateTimeKind.Utc);
        var after = before.AddSeconds(2);
        int writes = 0;
        // The later attempt runs complete while the earlier one is writing its month.
        store.BeforeWrite = () =>
        {
            if (Interlocked.Increment(ref writes) == 1)
                manager.ReserveMintAsync(avatar, MintMeter.Normal, 1, 7, "key-1", "same", system, after, retrySafe: true)
                    .GetAwaiter().GetResult().IsError.Should().BeFalse();
            return writes;
        };

        await manager.ReserveMintAsync(avatar, MintMeter.Normal, 1, 7, "key-1", "same", system, before, retrySafe: true);

        (await manager.GetMintAllowanceAsync(avatar, MintMeter.Normal, 7, system, before)).Result.Reserved.Should().Be(0);
        (await manager.GetMintAllowanceAsync(avatar, MintMeter.Normal, 7, system, after)).Result.Reserved.Should().Be(1);
    }
}
