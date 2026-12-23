using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using FluentAssertions;
using NextGenSoftware.OASIS.API.Core.Holons;
using NextGenSoftware.OASIS.API.ONODE.WebAPI.Services.Subscription;
using NextGenSoftware.OASIS.API.ONODE.WebAPI.Services.Subscription.Ledger;
using Xunit;

namespace NextGenSoftware.OASIS.API.ONODE.WebAPI.UnitTests.Subscription;

/// <summary>A subject's usage of one month is one stored bucket that holds its day counters. These tests need no database: they pin
/// the stored shape and the logical month/day buckets that readers and the reconciler compare with the audit deltas.</summary>
public sealed class UsageBucketLayoutTests
{
    private const string Subject = "11111111-1111-1111-1111-111111111111";
    private static readonly DateTime Sep22 = new(2026, 9, 22, 8, 0, 0, DateTimeKind.Utc);

    private static SubscriptionUsageBucket Month() => new()
    {
        Id = Subject + ":month:2026-09", UserId = Subject, PeriodType = "month", Period = "2026-09", Requests = 3, SettledUnits = 70,
        SettledCostUsd = 0.0123456789012345678m, ReservedCostUsd = 0.5m, UpdatedAtUtc = Sep22,
        Days = new SortedDictionary<string, SubscriptionUsageDay>(StringComparer.Ordinal)
        {
            ["2026-09-22"] = new() { Requests = 2, SettledUnits = 40, SettledCostUsd = 0.0123456789012345678m, UpdatedAtUtc = Sep22 },
            ["2026-09-03"] = new() { Requests = 1, SettledUnits = 30, ReservedCostUsd = 0.5m, UpdatedAtUtc = Sep22.AddDays(-19) }
        }
    };

    [Fact]
    public void AMonthExpandsToItselfThenOneDayBucketPerActiveDayInDateOrder()
    {
        var views = UsageBucketViews.Expand(Month()).ToList();
        views.Select(v => v.Id).Should().Equal(Subject + ":month:2026-09", Subject + ":day:2026-09-03", Subject + ":day:2026-09-22");
        views.Select(v => v.PeriodType).Should().Equal("month", "day", "day");
        views[1].Requests.Should().Be(1); views[1].SettledUnits.Should().Be(30); views[1].ReservedCostUsd.Should().Be(0.5m);
        views[2].Requests.Should().Be(2); views[2].SettledCostUsd.Should().Be(0.0123456789012345678m);
        views.Skip(1).All(v => v.UserId == Subject && v.Days == null).Should().BeTrue();
    }

    [Fact]
    public void ADayViewCarriesTheSameCountersTheAuditMustSumTo()
    {
        var month = Month();
        // The month is the sum of its days for every counter the days carry.
        UsageBucketViews.Expand(month).Skip(1).Sum(d => d.Requests).Should().Be(month.Requests);
        UsageBucketViews.Expand(month).Skip(1).Sum(d => d.SettledUnits).Should().Be(month.SettledUnits);
    }

    [Fact]
    public void ABucketWithoutDaysExpandsToJustItsMonth()
    {
        UsageBucketViews.Expand(new SubscriptionUsageBucket { Id = "u:month:2026-09", UserId = "u", PeriodType = "month" }).Should().ContainSingle();
        UsageBucketViews.Expand(null).Should().BeEmpty();
    }

    [Fact]
    public void ADayStoresOnlyTheCountersItMoved()
    {
        var day = JsonSerializer.Serialize(new SubscriptionUsageDay { Requests = 4, UpdatedAtUtc = Sep22 });
        using var json = JsonDocument.Parse(day);
        json.RootElement.EnumerateObject().Select(p => p.Name).Should().BeEquivalentTo("Requests", "UpdatedAtUtc");
    }

    [Fact]
    public void TheStoredDocumentRoundTripsDaysAndExactDecimals()
    {
        var holon = new Holon { Id = LedgerKinds.UsageBuckets.IdOf(Subject + ":month:2026-09") };
        LedgerKinds.UsageBuckets.Write(holon, Month());
        var read = LedgerKinds.UsageBuckets.Read(holon);
        read.Days.Keys.Should().Equal("2026-09-03", "2026-09-22");
        read.Days["2026-09-22"].SettledCostUsd.Should().Be(0.0123456789012345678m);
        read.Days["2026-09-03"].ReservedCostUsd.Should().Be(0.5m);
        read.SettledCostUsd.Should().Be(0.0123456789012345678m);
    }

    [Fact]
    public void ALogicalDayViewIsNeverStoredWithDays()
    {
        var holon = new Holon { Id = LedgerKinds.UsageBuckets.IdOf(Subject + ":month:2026-09") };
        LedgerKinds.UsageBuckets.Write(holon, Month());
        holon.MetaData[LedgerKind<object>.DocumentKey].ToString().Should().NotContain("\"Days\":null");
        var plain = new Holon { Id = LedgerKinds.UsageBuckets.IdOf("u:month:2026-09") };
        LedgerKinds.UsageBuckets.Write(plain, new SubscriptionUsageBucket { Id = "u:month:2026-09", UserId = "u", PeriodType = "month", Period = "2026-09" });
        plain.MetaData[LedgerKind<object>.DocumentKey].ToString().Should().NotContain("Days");
    }
}
