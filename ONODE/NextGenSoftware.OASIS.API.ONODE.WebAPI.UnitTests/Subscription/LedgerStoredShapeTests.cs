using System;
using System.Collections.Generic;
using System.Linq;
using FluentAssertions;
using NextGenSoftware.OASIS.API.Core.Holons;
using NextGenSoftware.OASIS.API.ONODE.WebAPI.Services.Subscription;
using NextGenSoftware.OASIS.API.ONODE.WebAPI.Services.Subscription.Ledger;
using Xunit;

namespace NextGenSoftware.OASIS.API.ONODE.WebAPI.UnitTests.Subscription;

/// <summary>What a ledger record stores per save: one document, only the fields some query filters or orders by, and no revision archive.</summary>
public sealed class LedgerStoredShapeTests
{
    private static Holon Stored<T>(LedgerKind<T> kind, T value) where T : class
    {
        var holon = new Holon { Id = kind.IdOf(kind.KeyOf(value)) };
        kind.Write(holon, value);
        return holon;
    }

    private static string[] Projected(Holon holon) =>
        holon.MetaData.Keys.Where(k => k.StartsWith("ledger_", StringComparison.Ordinal) && k != LedgerKind<object>.DocumentKey).OrderBy(k => k, StringComparer.Ordinal).ToArray();

    [Fact]
    public void EveryLedgerRecordAsksForCurrentVersionOnlyStorage()
    {
        var holon = Stored(LedgerKinds.UsageBuckets, new SubscriptionUsageBucket { Id = "u:month:2026-12", UserId = "u", PeriodType = "month", Period = "2026-12" });
        HolonRevisionHistory.IsCurrentOnly(holon.MetaData).Should().BeTrue();
        holon.MetaData[HolonRevisionHistory.MetadataKey].Should().Be(HolonRevisionHistory.CurrentOnly);
    }

    [Fact]
    public void RewritingARecordKeepsTheCurrentOnlyMarker()
    {
        var bucket = new SubscriptionUsageBucket { Id = "u:month:2026-12", UserId = "u", PeriodType = "month", Period = "2026-12" };
        var holon = Stored(LedgerKinds.UsageBuckets, bucket);
        holon.MetaData.Remove(HolonRevisionHistory.MetadataKey); // a record written before the marker existed
        bucket.Requests++;
        LedgerKinds.UsageBuckets.Write(holon, bucket);
        HolonRevisionHistory.IsCurrentOnly(holon.MetaData).Should().BeTrue();
    }

    [Fact]
    public void UsageEventsProjectOnlyFieldsSomeQueryUses()
    {
        Projected(Stored(LedgerKinds.UsageEvents, new SubscriptionUsageEvent { OperationId = "op", UserId = "u", Status = "reserved" })).Should().Equal(
            LedgerKeys.AppBillingStatementId, LedgerKeys.AppId, LedgerKeys.AppRequestCharge, LedgerKeys.AuthorizedAtUtc,
            LedgerKeys.BillingStatementId, LedgerKeys.ExpiresAtUtc, LedgerKeys.OperationId, LedgerKeys.PaidOveragePricingVersion,
            LedgerKeys.PersonalOverageCharge, LedgerKeys.PooledAppId, LedgerKeys.SettledAtUtc, LedgerKeys.SettledCost,
            LedgerKeys.SettledSequence, LedgerKeys.Status, LedgerKeys.UserId);
    }

    [Fact]
    public void UsageBucketsAuditAndReceiptsDoNotProjectUnqueriedFields()
    {
        Projected(Stored(LedgerKinds.UsageBuckets, new SubscriptionUsageBucket { Id = "b", UserId = "u" })).Should().Equal(
            LedgerKeys.Period, LedgerKeys.PeriodType, LedgerKeys.UserId);
        Projected(Stored(LedgerKinds.UsageAudit, new SubscriptionUsageAuditEntry { Id = "a", UserId = "u", OperationId = "op", Kind = "settle" })).Should().Equal(
            LedgerKeys.Id, LedgerKeys.Kind, LedgerKeys.Month, LedgerKeys.OccurredAtUtc, LedgerKeys.OperationId, LedgerKeys.UserId);
        // Receipts are only ever read by key, so the one stored document is all there is.
        Projected(Stored(LedgerKinds.UsageReceipts, new UsageReceiptRecord { Id = "r", OperationId = "op", UserId = "u" })).Should().BeEmpty();
    }
}
