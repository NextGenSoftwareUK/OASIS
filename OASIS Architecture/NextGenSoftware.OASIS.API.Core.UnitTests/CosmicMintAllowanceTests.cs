using FluentAssertions;
using NextGenSoftware.OASIS.API.Core.Holons;
using NextGenSoftware.OASIS.API.Core.Managers;
using NextGenSoftware.OASIS.API.Core.Objects.NFT;

namespace NextGenSoftware.OASIS.API.Core.UnitTests;

public partial class CosmicTrackingTests
{
    private static readonly DateTime MintNow = new(2026, 12, 23, 12, 0, 0, DateTimeKind.Utc);

    [Fact]
    public async Task ParallelMintReservationsNeverPassTheLimit()
    {
        var (manager, _) = CounterFixture();
        Guid avatar = Guid.NewGuid(), system = Guid.NewGuid();
        var results = await Task.WhenAll(Enumerable.Range(0, 12).Select(i => Task.Run(() =>
            manager.ReserveMintAsync(avatar, MintMeter.Normal, 2, 7, null, "f" + i, system, MintNow))));
        int reserved = results.Count(r => !r.IsError) * 2;
        reserved.Should().BeLessOrEqualTo(7);
        var view = await manager.GetMintAllowanceAsync(avatar, MintMeter.Normal, 7, system, MintNow);
        view.Result.Reserved.Should().Be(reserved);
        view.Result.Left.Should().Be(7 - reserved);
    }

    [Fact]
    public async Task AMintIsReservedSettledAndReplayedThroughTheStoredRecord()
    {
        var (manager, store) = CounterFixture();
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

    [Fact]
    public async Task AJournaledRetryResumesItsReservationAndIsCountedOnce()
    {
        var (manager, _) = CounterFixture();
        Guid avatar = Guid.NewGuid(), system = Guid.NewGuid();
        var first = await manager.ReserveMintAsync(avatar, MintMeter.Compressed, 4, 4, "key-1", "same", system, MintNow, retrySafe: true);
        (await manager.SettleMintAsync(first.Result.Reservation, 1, 0, null, system, MintNow)).Result.Should().BeTrue();

        var retry = await manager.ReserveMintAsync(avatar, MintMeter.Compressed, 4, 4, "key-1", "same", system, MintNow, retrySafe: true);
        retry.IsError.Should().BeFalse(retry.Message);
        retry.Result.Reservation.Count.Should().Be(3);
        (await manager.SettleMintAsync(retry.Result.Reservation, 3, 0, "done", system, MintNow)).Result.Should().BeTrue();
        var view = await manager.GetMintAllowanceAsync(avatar, MintMeter.Compressed, 4, system, MintNow);
        view.Result.Used.Should().Be(4);
        view.Result.Reserved.Should().Be(0);
    }
}
