using System;

namespace NextGenSoftware.OASIS.API.ONODE.WebAPI.Services.Subscription;

internal static class SubscriptionUsageBucketAccounting
{
    internal static void Apply(SubscriptionUsageBucket bucket, SubscriptionUsageEvent operation,
        SubscriptionUsageAuditEntry delta, bool avatar)
    {
        if (avatar && bucket.PeriodType == "month" && delta.Kind == "settled")
            operation.SettledSequence = ++bucket.SettlementSequence;
        bucket.Requests = checked(bucket.Requests + delta.RequestsDelta);
        bucket.ReservedUnits = checked(bucket.ReservedUnits + delta.ReservedUnitsDelta);
        bucket.SettledUnits = checked(bucket.SettledUnits + delta.SettledUnitsDelta);
        bucket.ReservedCostUsd = checked(bucket.ReservedCostUsd + delta.ReservedCostDeltaUsd);
        bucket.SettledCostUsd = checked(bucket.SettledCostUsd + delta.SettledCostDeltaUsd);
        bucket.ReservedOverageUsd = checked(bucket.ReservedOverageUsd + delta.ReservedOverageDeltaUsd);
        bucket.SettledOverageUsd = checked(bucket.SettledOverageUsd + delta.SettledOverageDeltaUsd);
        if (!avatar)
        {
            bucket.ReservedAppRequestOverageUsd = checked(bucket.ReservedAppRequestOverageUsd + delta.ReservedAppRequestOverageDeltaUsd);
            bucket.SettledAppRequestOverageUsd = checked(bucket.SettledAppRequestOverageUsd + delta.SettledAppRequestOverageDeltaUsd);
        }
        if (bucket.Requests < 0 || bucket.ReservedUnits < 0 || bucket.SettledUnits < 0 || bucket.ReservedCostUsd < 0 || bucket.SettledCostUsd < 0 || bucket.ReservedOverageUsd < 0 || bucket.SettledOverageUsd < 0 || bucket.ReservedAppRequestOverageUsd < 0 || bucket.SettledAppRequestOverageUsd < 0)
            throw new InvalidOperationException("Usage bucket invariant violated. Reconcile ledger before accepting further writes.");
        bucket.UpdatedAtUtc = delta.OccurredAtUtc;
    }
}
