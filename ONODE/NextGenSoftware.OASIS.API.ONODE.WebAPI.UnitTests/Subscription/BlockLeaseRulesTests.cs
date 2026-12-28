using System;
using System.Collections.Generic;
using FluentAssertions;
using NextGenSoftware.OASIS.API.ONODE.WebAPI.Services.Subscription.Leases;
using Xunit;

namespace NextGenSoftware.OASIS.API.ONODE.WebAPI.UnitTests.Subscription;

public sealed class BlockLeaseRulesTests
{
    private static readonly DateTime Noon = new(2026, 12, 23, 12, 0, 0, DateTimeKind.Utc);

    [Fact]
    public void FarFromTheLimitAFullBlockLivesFifteenMinutes()
        => BlockLeaseRules.Grant(10_000, 0, 0, Noon).Should().Be(new BlockLeaseGrant(BlockLeaseDecision.Grant, 100, Noon.AddMinutes(15)));

    [Theory]
    [InlineData(399, 99)]
    [InlineData(40, 10)]
    [InlineData(3, 1)]
    [InlineData(1, 1)]
    public void NearTheLimitAtMostAQuarterIsLeasedForOneMinute(long remaining, int size)
        => BlockLeaseRules.Grant(1_000, 1_000 - remaining, 0, Noon)
            .Should().Be(new BlockLeaseGrant(BlockLeaseDecision.Grant, size, Noon.AddMinutes(1)));

    [Fact]
    public void LeasesNeverHandOutMoreThanTheLimit()
    {
        long held = 0, granted;
        do
        {
            var grant = BlockLeaseRules.Grant(1_000, 0, held, Noon);
            granted = grant.Size;
            held += granted;
        } while (granted > 0);
        held.Should().Be(1_000);
    }

    [Fact]
    public void HeldAllowanceIsRecalledBeforeRefusing()
    {
        BlockLeaseRules.Grant(100, 60, 40, Noon).Decision.Should().Be(BlockLeaseDecision.Recall);
        BlockLeaseRules.Grant(100, 100, 0, Noon).Decision.Should().Be(BlockLeaseDecision.Refuse);
        BlockLeaseRules.Grant(100, 100, 5, Noon).Decision.Should().Be(BlockLeaseDecision.Refuse);
    }

    [Fact]
    public void ALeaseStopsAtMidnight()
    {
        var late = Noon.Date.AddDays(1).AddMinutes(-2);
        BlockLeaseRules.Grant(10_000, 0, 0, late).ExpiresAtUtc.Should().Be(Noon.Date.AddDays(1));
    }

    [Fact]
    public void TheHolderStopsEarlyAndOthersReclaimLate()
    {
        var expiry = Noon;
        BlockLeaseRules.MayServe(expiry, expiry.AddSeconds(-31)).Should().BeTrue();
        BlockLeaseRules.MayServe(expiry, expiry.AddSeconds(-30)).Should().BeFalse();
        BlockLeaseRules.MayReclaim(expiry, expiry.AddSeconds(29)).Should().BeFalse();
        BlockLeaseRules.MayReclaim(expiry, expiry.AddSeconds(30)).Should().BeTrue();
    }

    [Fact]
    public void AnOperationIdCountsOnceAcrossAndWithinBlocks()
        => BlockLeaseRules.NotYetSettled(new[] { "a", "b", "b", "c" }, id => id, new HashSet<string> { "a" })
            .Should().Equal("b", "c");

    [Fact]
    public void TheLastMomentsOfADayAreCountedPerOperation()
        => BlockLeaseRules.Grant(10_000, 0, 0, Noon.Date.AddDays(1).AddSeconds(-30)).Decision.Should().Be(BlockLeaseDecision.PerOperation);

    [Fact]
    public void AnUnlimitedPlanTakesTheConfiguredBlock()
        => BlockLeaseRules.Grant(long.MaxValue, 5, 100, Noon, 50).Size.Should().Be(50);
}
