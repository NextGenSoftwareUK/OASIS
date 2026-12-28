using System;
using System.Linq;
using NextGenSoftware.OASIS.API.Core.Objects.NFT;
using Xunit;

namespace NextGenSoftware.OASIS.API.Core.UnitTests;

public class MintAllowanceMonthRecordTests
{
    private static readonly DateTime Start = new DateTime(2026, 12, 1, 0, 0, 0, DateTimeKind.Utc);

    private static void AssertTotalRebuilds(MintAllowanceMonth month)
        => Assert.Equal(month.Used, month.Opening + month.Operations.Sum(operation => operation.Minted));

    [Fact]
    public void AFinishedMintStaysOnRecordPastRetentionWithoutItsResult()
    {
        var month = MintAllowanceMonth.Parse(null);
        month.Reserve("a", "f", 2, 10, Start);
        month.Settle("a", 2, 0, "result", Start);
        month.Reserve("b", "f", 1, 10, Start.AddDays(20));

        var kept = month.Operations.Single(operation => operation.Key == "a");
        Assert.True(kept.Expired);
        Assert.Null(kept.Result);
        Assert.Null(month.Repeat("a", "f"));
        AssertTotalRebuilds(month);
    }

    [Fact]
    public void AReleasedMintIsKeptApartAndItsKeyCanBeUsedAgain()
    {
        var month = MintAllowanceMonth.Parse(null);
        month.Reserve("a", "f", 3, 3, Start);
        month.Settle("a", 0, 3, null, Start);

        // Not among the operations, where an older version would answer it as a finished mint with an empty result.
        Assert.Empty(month.Operations);
        Assert.Equal("a", month.ReleasedOperations.Single().Key);
        Assert.Null(month.Repeat("a", "f"));
        Assert.False(month.Reserve("a", "f", 3, 3, Start.AddMinutes(1)).IsError);
        Assert.Empty(month.ReleasedOperations);
        AssertTotalRebuilds(month);
    }

    [Fact]
    public void ARetryIsLaterThanTheReleaseEvenOnASlowClock()
    {
        var month = MintAllowanceMonth.Parse(null);
        month.Reserve("a", "f", 1, 10, Start);
        month.Settle("a", 0, 1, null, Start.AddMinutes(5));
        month.Reserve("a", "f", 1, 10, Start);

        Assert.Equal(Start.AddMinutes(5).AddTicks(1), month.Operations.Single().ReservedUtc);
    }

    [Fact]
    public void ARetryIsLaterThanTheFirstReservationWhenTheSettlingClockWasBehind()
    {
        var month = MintAllowanceMonth.Parse(null);
        month.Reserve("a", "f", 1, 10, Start.AddMinutes(5));
        month.Settle("a", 0, 1, null, Start);
        month.Reserve("a", "f", 1, 10, Start.AddMinutes(1));

        Assert.Equal(Start.AddMinutes(5).AddTicks(1), month.Operations.Single().ReservedUtc);
    }

    [Fact]
    public void OnlyTheNewestReleasedMintsAreKept()
    {
        var month = MintAllowanceMonth.Parse(null);
        for (var i = 0; i <= MintAllowanceMonth.MaximumReleasedOperations; i++)
        {
            month.Reserve("k" + i, "f", 1, 10, Start.AddSeconds(i));
            month.Settle("k" + i, 0, 1, null, Start.AddSeconds(i));
        }

        Assert.Equal(MintAllowanceMonth.MaximumReleasedOperations, month.ReleasedOperations.Count);
        Assert.DoesNotContain(month.ReleasedOperations, operation => operation.Key == "k0");
    }

    [Fact]
    public void AMonthAlreadyBegunKeepsItsTotalAsAFixedOpening()
    {
        var month = MintAllowanceMonth.Parse("{\"Used\":7,\"Operations\":[]}");
        Assert.Equal(7, month.Opening);
        month.Reserve("a", "f", 1, 10, Start);
        month.Settle("a", 1, 0, "result", Start);

        var read = MintAllowanceMonth.Parse(month.ToJson());
        Assert.Equal(7, read.Opening);
        Assert.Equal(8, read.Used);
        AssertTotalRebuilds(read);
    }
}
