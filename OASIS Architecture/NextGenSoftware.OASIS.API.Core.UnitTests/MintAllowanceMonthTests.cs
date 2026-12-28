using FluentAssertions;
using NextGenSoftware.OASIS.API.Core.Objects.NFT;

namespace NextGenSoftware.OASIS.API.Core.UnitTests;

public sealed class MintAllowanceMonthTests
{
    private static readonly DateTime Now = new(2026, 12, 23, 12, 0, 0, DateTimeKind.Utc);

    [Fact]
    public void ReservesAllOrNothingAndCountsReservedAgainstTheLimit()
    {
        var month = new MintAllowanceMonth();
        month.Reserve("a", "f", 5, 7, Now).IsError.Should().BeFalse();
        var refused = month.Reserve("b", "f", 3, 7, Now);
        refused.ErrorCode.Should().Be(MintAllowanceMonth.LimitReachedCode);
        refused.Message.Should().Contain("5 of 7").And.Contain("1 January 2027");
        month.Reserved.Should().Be(5);
        month.Reserve("c", "f", 2, 7, Now).IsError.Should().BeFalse();
        month.Reserve("d", "f", 1, 7, Now).IsError.Should().BeTrue();
        new MintAllowanceMonth().Reserve("a", "f", 1, 0, Now).IsError.Should().BeTrue("no allowance means none");
    }

    [Fact]
    public void SettlingCountsTheMintedReleasesTheFailedAndKeepsTheUnknown()
    {
        var month = new MintAllowanceMonth();
        month.Reserve("a", "f", 10, 10, Now);
        month.Settle("a", 4, 3, "nft-1", Now).Should().BeTrue();
        month.Used.Should().Be(4);
        month.Reserved.Should().Be(3);
        month.Unresolved.Should().ContainSingle().Which.Count.Should().Be(3);
        month.Settle("a", 0, 3, null, Now).Should().BeTrue();
        month.Reserved.Should().Be(0);
        month.Settle("a", 3, 0, null, Now).Should().BeFalse("a settled operation is not counted twice");
        month.Used.Should().Be(4);
    }

    [Fact]
    public void ARepeatedKeyNeverMintsAgain()
    {
        var month = new MintAllowanceMonth();
        month.Repeat("a", "f").Should().BeNull();
        month.Reserve("a", "f", 1, 7, Now);
        month.Repeat("a", "f").ErrorCode.Should().Be(MintAllowanceMonth.InProgressCode);
        month.Repeat("a", "other").ErrorCode.Should().Be(MintAllowanceMonth.KeyReusedCode);
        month.Settle("a", 1, 0, "nft-1", Now);
        month.Repeat("a", "f").Result.Should().Be("nft-1");
        month.Repeat("a", "other").ErrorCode.Should().Be(MintAllowanceMonth.KeyReusedCode);
    }

    [Fact]
    public void ARetryHoldsAgainWhatItMayStillMintUnderTheLimit()
    {
        var month = new MintAllowanceMonth();
        month.Reserve("a", "f", 10, 10, Now);
        month.Settle("a", 1, 9, null, Now);

        month.Resume("a", "other", 10, Now).ErrorCode.Should().Be(MintAllowanceMonth.KeyReusedCode);
        month.Reserve("b", "f", 1, 10, Now);
        month.Resume("a", "f", 10, Now).ErrorCode.Should().Be(MintAllowanceMonth.LimitReachedCode);
        month.Reserved.Should().Be(1);

        month.Resume("a", "f", 11, Now).Result.Should().BeTrue();
        month.Reserved.Should().Be(10);
        month.Settle("a", 10, 0, "done", Now);
        month.Used.Should().Be(10);
        month.Resume("a", "f", 11, Now).Result.Should().BeFalse("everything is minted, so a repeat only replays");
        month.Find("a")!.Open.Should().Be(0);
    }

    [Fact]
    public void ARequestThatMintedNothingMayBeRetried()
    {
        var month = new MintAllowanceMonth();
        month.Reserve("a", "f", 2, 7, Now);
        month.Settle("a", 0, 2, null, Now);
        month.Repeat("a", "f").Should().BeNull();
    }

    [Fact]
    public void SettledOperationsExpireAfterAWeekAndUnresolvedOnesNever()
    {
        var month = new MintAllowanceMonth();
        month.Reserve("done", "f", 1, 100, Now);
        month.Settle("done", 1, 0, "r", Now);
        month.Reserve("open", "f", 1, 100, Now);
        month.Prune(Now.AddDays(6));
        month.Find("done").Should().NotBeNull();
        month.Prune(Now.AddDays(30));
        month.Find("done").Should().BeNull("past retention its key counts as new");
        month.Find("open").Should().NotBeNull();
        month.Operations.Should().HaveCount(2, "nothing is removed from the month");
        month.Used.Should().Be(1);
    }

    [Fact]
    public void TheStoredFormRoundTripsAndTheMonthTurnsAtMidnightUtc()
    {
        var month = new MintAllowanceMonth();
        month.Reserve("a", "f", 2, 7, Now);
        month.Settle("a", 1, 0, "r", Now);
        var read = MintAllowanceMonth.Parse(month.ToJson());
        read.Used.Should().Be(1);
        read.Reserved.Should().Be(1);
        read.Find("a")!.Result.Should().Be("r");
        MintAllowanceMonth.MonthOf(new DateTime(2026, 12, 31, 23, 59, 59, DateTimeKind.Utc)).Should().Be("2026-12");
        MintAllowanceMonth.ResetAfter(Now).Should().Be(new DateTime(2027, 1, 1, 0, 0, 0, DateTimeKind.Utc));
        MintAllowanceMonth.Parse(null).Used.Should().Be(0);
    }
}
