using NextGenSoftware.OASIS.API.Core.Enums;
using NextGenSoftware.OASIS.API.Core.Interfaces.Avatar;
using NextGenSoftware.OASIS.API.Core.Managers;
using NextGenSoftware.OASIS.API.Core.Objects;
using NextGenSoftware.Utilities;

namespace NextGenSoftware.OASIS.API.Core.UnitTests;

public sealed class KarmaActivityMergeTests
{
    private static readonly Guid Avatar = Guid.NewGuid();
    private static readonly DateTime Start = new(2026, 12, 1, 12, 0, 0, DateTimeKind.Utc);

    private static KarmaTransaction Transaction(long amount, int minute, string title = "Walking", Guid? related = null) =>
        new() { Id = Guid.NewGuid(), AvatarId = Avatar, Amount = amount, SourceType = KarmaSourceType.Game,
            Description = title, RelatedEntityId = related, Timestamp = Start.AddMinutes(minute) };

    private static KarmaAkashicRecord Record(int karma, long total, int minute, string title = "Walking",
        string? reason = null, KarmaEarntOrLost direction = KarmaEarntOrLost.Earnt) =>
        new() { AvatarId = Avatar, Karma = karma, TotalKarma = total, Date = Start.AddMinutes(minute),
            KarmaSourceTitle = title, KarmaSourceDesc = reason, KarmaEarntOrLost = new EnumValue<KarmaEarntOrLost>(direction) };

    [Fact]
    public void RecordsOlderThanTheTransactionsCountTowardsTheHistory()
    {
        var walk = Transaction(10, 60);
        var merged = KarmaManager.MergeKarmaActivity(Avatar, 510, [walk], [Record(500, 500, 0), Record(10, 510, 60)]);

        Assert.Equal(new long[] { 10, 500 }, merged.Select(a => a.Amount));
        Assert.Equal(walk.Id, merged[0].TransactionId);
        Assert.Null(merged[1].TransactionId);
    }

    [Fact]
    public void ATransactionWithoutARecordIsShownOnce()
    {
        var related = Guid.NewGuid();
        var spent = Transaction(-30, 5, "Bought seeds", related);
        var shown = Assert.Single(KarmaManager.MergeKarmaActivity(Avatar, 70, [spent], null!));

        Assert.Equal(-30, shown.Amount);
        Assert.Equal(spent.Id, shown.TransactionId);
        Assert.Equal(related, shown.RelatedEntityId);
        Assert.Equal(30, shown.Record.Karma);
        Assert.Equal(KarmaEarntOrLost.Lost, shown.Record.KarmaEarntOrLost.Value);
        Assert.Equal(70, shown.Record.TotalKarma);
        Assert.Equal("Bought seeds", shown.Record.KarmaSourceTitle);
    }

    [Fact]
    public void IdenticalRewardsEachPairWithTheirOwnTransaction()
    {
        var transactions = Enumerable.Range(1, 5).Select(i => Transaction(10, 0)).ToList();
        var records = Enumerable.Range(1, 5).Select(i => (IKarmaAkashicRecord)Record(10, i * 10, 0)).Reverse().ToList();
        var merged = KarmaManager.MergeKarmaActivity(Avatar, 50, transactions, records);

        Assert.Equal(5, merged.Count);
        for (int i = 0; i < 5; i++)
            Assert.Equal(transactions[i].Id, merged.Single(a => a.Record.TotalKarma == (i + 1) * 10).TransactionId);
    }

    [Fact]
    public void AnOperationIdWinsOverAMatchingAmount()
    {
        var visit = Transaction(50, 0, "Our World | First visit");
        var merged = KarmaManager.MergeKarmaActivity(Avatar, 50, [visit],
            [Record(50, 50, 0), Record(50, 999, 90, "Our World — Places", $"First visit: Park [place-visit:{visit.Id:D}]")]);

        Assert.Equal(2, merged.Count);
        Assert.Equal(visit.Id, merged.Single(a => a.Record.TotalKarma == 999).TransactionId);
        Assert.Null(merged.Single(a => a.Record.TotalKarma == 50).TransactionId);
    }

    [Theory]
    [InlineData(1, 1)]
    [InlineData(30, 2)]
    public void ARecordWithAnotherTotalPairsOnlyWhenTitleAndTimeAgree(int recordMinute, int expected)
    {
        var merged = KarmaManager.MergeKarmaActivity(Avatar, 10, [Transaction(10, 0)], [Record(10, 7777, recordMinute)]);
        Assert.Equal(expected, merged.Count);
    }

    [Fact]
    public void LostKarmaIsNegativeWhicheverSignWasStored()
    {
        var merged = KarmaManager.MergeKarmaActivity(Avatar, 0, [],
            [Record(20, 0, 0, direction: KarmaEarntOrLost.Lost), Record(-20, 0, 1, direction: KarmaEarntOrLost.Lost)]);
        Assert.All(merged, a => Assert.Equal(-20, a.Amount));
    }
}
