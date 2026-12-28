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

    /// <summary>A one-record store enforcing the conditional-write contract: create-only on null, exact revision otherwise.</summary>
    private sealed class CounterStore
    {
        public readonly object Gate = new();
        public IHolon? Record;
        public Guid Revision;
        public int Conflicts;
        public bool Down;
        public Func<int>? BeforeWrite;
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
                    if (store.Record == null)
                        return new OASISResult<IHolon> { IsError = true, ErrorCode = OASISResultErrorCodes.RecordNotFound, Message = "missing" };
                    var copy = new Holon { Id = store.Record.Id, ParentHolonId = store.Record.ParentHolonId, CreatedByAvatarId = store.Record.CreatedByAvatarId,
                        MetaData = new Dictionary<string, object>(store.Record.MetaData) };
                    CosmicConcurrency.SetProviderRevisionId(copy, ProviderType.SQLLiteDBOASIS, store.Revision);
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
                    var matches = store.Record == null ? expected == null : expected == store.Revision;
                    if (!matches)
                    {
                        store.Conflicts++;
                        return new OASISResult<IEnumerable<IHolon>> { IsError = true, ErrorCode = CosmicConcurrencyException.Code, Message = "stale" };
                    }
                    var root = request.Roots.Single();
                    store.Record = new Holon { Id = root.Id, ParentHolonId = root.ParentHolonId, CreatedByAvatarId = root.CreatedByAvatarId,
                        MetaData = new Dictionary<string, object>(root.MetaData) };
                    store.Revision = Guid.NewGuid();
                    var saved = new Holon { Id = root.Id, ParentHolonId = root.ParentHolonId, CreatedByAvatarId = root.CreatedByAvatarId, MetaData = new Dictionary<string, object>(root.MetaData) };
                    CosmicConcurrency.SetProviderRevisionId(saved, ProviderType.SQLLiteDBOASIS, store.Revision);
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

    /// <summary>The attempt is recorded, the node fails over before the mint is known to have happened, and the request is retried.</summary>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task AMintAttemptIsFoundAgainAfterAFailoverAndIsNeverTreatedAsNewWhileItsStoreIsDown(bool v2)
    {
        var (manager, store, providers) = CounterStoreFixture(v2);
        Guid id = Guid.NewGuid(), avatar = Guid.NewGuid();
        (await manager.UpdateMintRecordAsync<bool>(id, avatar, _ => new OASISResult<SystemRecordDecision<bool>>(SystemRecordDecision<bool>.Write(
            new Holon { Id = id, ParentHolonId = avatar, MetaData = new Dictionary<string, object> { ["signature"] = "signed-once" } }, true)))).IsError.Should().BeFalse();
        var other = FailOverTo(providers, null);
        Task<OASISResult<string>> Retry() => manager.UpdateMintRecordAsync<string>(id, avatar, stored =>
            new OASISResult<SystemRecordDecision<string>>(SystemRecordDecision<string>.Keep(stored?.MetaData["signature"]?.ToString())));

        (await Retry()).Result.Should().Be("signed-once");
        store.Down = true;
        var down = await Retry();

        down.IsError.Should().BeTrue();
        down.Message.Should().Be(HolonManager.MintStoreUnavailableMessage);
        other.Verify(p => p.LoadHolonAsync(It.IsAny<Guid>(), false, It.IsAny<bool>(), 0, true, false, 0), Times.Never);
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
}
