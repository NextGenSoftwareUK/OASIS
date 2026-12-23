using NextGenSoftware.OASIS.API.Core.Interfaces;
using System.Reflection;
using System;
using System.Collections.Generic;
using System.Linq;
using FluentAssertions;
using NextGenSoftware.OASIS.API.Core.Holons;
using NextGenSoftware.OASIS.API.ONODE.WebAPI.Services.Subscription;
using NextGenSoftware.OASIS.API.ONODE.WebAPI.Services.Subscription.Ledger;
using Xunit;

namespace NextGenSoftware.OASIS.API.ONODE.WebAPI.UnitTests.Subscription;

/// <summary>What a ledger record stores per save: one document, only the fields some query filters or orders by, and which kinds keep their earlier versions.</summary>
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
    public void OnlyTheListedTransientKindsAreMarkedCurrentOnly()
    {
        var kinds = typeof(LedgerKinds).Assembly.GetTypes()
            .SelectMany(type => type.GetFields(BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic))
            .Where(field => !field.DeclaringType.ContainsGenericParameters && typeof(ILedgerKind).IsAssignableFrom(field.FieldType))
            .Select(field => (ILedgerKind)field.GetValue(null)).ToList();
        kinds.Should().Contain(x => x.Name == "subscription_usage_events");

        kinds.Where(x => (bool)x.GetType().GetProperty("KeepsOnlyCurrentVersion").GetValue(x)).Select(x => x.Name).Distinct()
            .Should().BeSubsetOf(new[] { "subscription_usage_buckets", "subscription_usage_grant_buckets", "AvatarMfaChallenges", "AvatarMfa" });
    }

    [Fact]
    public void ACounterIsMarkedAndAMoneyRecordIsNot()
    {
        var bucket = Stored(LedgerKinds.UsageBuckets, new SubscriptionUsageBucket { Id = "u:month:2026-12", UserId = "u", PeriodType = "month", Period = "2026-12" });
        HolonRevisionHistory.IsCurrentOnly(bucket.MetaData).Should().BeTrue();

        var operation = new SubscriptionUsageEvent { OperationId = "op", UserId = "u" };
        var holon = Stored(LedgerKinds.UsageEvents, operation);
        HolonRevisionHistory.IsCurrentOnly(holon.MetaData).Should().BeFalse();
        holon.MetaData[HolonRevisionHistory.MetadataKey] = HolonRevisionHistory.CurrentOnly; // marked before the list existed
        LedgerKinds.UsageEvents.Write(holon, operation);
        holon.MetaData.Should().NotContainKey(HolonRevisionHistory.MetadataKey);
    }

    [OurWorldNativeFact]
    public async Task ARewrittenMoneyRecordKeepsItsEarlierVersion()
    {
        await using var ledger = await TestLedger.Create("money_history");
        await ledger.Insert(LedgerKinds.Subscriptions, new SubscriptionRecord { UserId = "u", PlanId = "free" });
        await ledger.Update(LedgerKinds.Subscriptions, "u", account => account.PlanId = "gold");

        var current = await ledger.Provider.LoadHolonAsync(LedgerKinds.Subscriptions.IdOf("u"));
        current.IsError.Should().BeFalse(current.Message);
        var earlier = await ((ICosmicHistoricalVersionStorageProvider)ledger.Provider)
            .ReadCosmicHistoricalVersionsAsync(current.Result, 1, 1024 * 1024);
        earlier.IsError.Should().BeFalse(earlier.Message);
        earlier.Result.Should().ContainSingle();
        Convert.ToString(earlier.Result[0].MetaData["ledger_document"]).Should().Contain("free").And.NotContain("gold");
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
