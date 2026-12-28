using System;
using System.Collections.Generic;
using NextGenSoftware.OASIS.API.Core.Services.Subscriptions;

namespace NextGenSoftware.OASIS.API.ONODE.WebAPI.Services.Subscription
{
    public sealed class SubscriptionUsageSummary
    {
        public string UserId { get; set; }
        public string PlanId { get; set; }
        /// <summary>Whether the plan is paid and active (or on trial): what minting needs.</summary>
        public bool? HasActivePaidPlan { get; set; }
        public int Karma { get; set; }
        public long MonthlyRequests { get; set; }
        public long DailyCalls { get; set; }
        public long DailyTokens { get; set; }
        public long ReservedTokens { get; set; }
        public decimal MonthlySpendUsd { get; set; }
        public int DailyCallLimit { get; set; }
        public long DailyTokenLimit { get; set; }
        public decimal MonthlyBudgetUsd { get; set; }
        public long DailyCallsRemaining { get; set; }
        public long DailyTokensRemaining { get; set; }
        public decimal MonthlyBudgetRemainingUsd { get; set; }
        public DateTime UpdatedAtUtc { get; set; }
    }

    public class SubscriptionUsageEvent
    {
        /// <summary>Set when the request carried valid app credentials (see AppAccountRecord). Usage is still recorded against UserId.</summary>
        public string AppId { get; set; }
        public string AppPlanId { get; set; }
        /// <summary>Set only when the app's shared pool applies; every later movement (settle, expire, correct) is mirrored to the pool.</summary>
        public string PooledAppId { get; set; }
        public string PooledAppPlanId { get; set; }
        /// <summary>Immutable routing input captured at authorization; never use a later node setting to release this reservation.</summary>
        public int? PoolShardCountAtAuthorization { get; set; }
        public AppRequestChargeTerms AppRequestChargeTerms { get; set; }
        public string AppBillingStatementId { get; set; }
        public long AppChargeVersion { get; set; }
        public decimal ReservedAppRequestOverageUsd { get; set; }
        public decimal SettledAppRequestOverageUsd { get; set; }
        public string OperationId { get; set; }
        public string UserId { get; set; }
        public string ConsumingService { get; set; }
        public string Endpoint { get; set; }
        public string MeterCategory { get; set; }
        public string RequestFingerprint { get; set; }
        public string PlanId { get; set; }
        public int Karma { get; set; }
        public SubscriptionUsagePolicy AuthorizationPolicy { get; set; }
        public string Status { get; set; }
        public string Outcome { get; set; }
        public string Provider { get; set; }
        public string ProviderRequestId { get; set; }
        public string Model { get; set; }
        public long RequestedUnits { get; set; }
        public long Units { get; set; }
        public long PromptTokens { get; set; }
        public long CompletionTokens { get; set; }
        public decimal ReservedCostUsd { get; set; }
        public decimal SettledCostUsd { get; set; }
        public string CostSource { get; set; }
        public string PricingCatalogueVersion { get; set; }
        public string SettlementFingerprint { get; set; }
        public string PaidOveragePricingVersion { get; set; }
        public PersonalOverageChargeTerms PersonalOverageChargeTerms { get; set; }
        public long PersonalChargeVersion { get; set; }
        public decimal PersonalAiCorrectionUsd { get; set; }
        public decimal PersonalAiWriteOffUsd { get; set; }
        public string BillingStatementId { get; set; }
        public long SettledSequence { get; set; }
        public decimal ReservedOverageUsd { get; set; }
        public decimal ReservedRequestOverageUsd { get; set; }
        public decimal SettledRequestOverageUsd { get; set; }
        public decimal SettledAiOverageUsd { get; set; }
        public DateTime AuthorizedAtUtc { get; set; }
        public DateTime ExpiresAtUtc { get; set; }
        public DateTime? SettledAtUtc { get; set; }
        /// <summary>When the execution lease was marked (status <c>executing</c>); null while only authorized. The start step writes
        /// this on the operation itself and adds no audit row, because it moves no balance.</summary>
        public DateTime? ExecutionStartedAtUtc { get; set; }
        public string ProviderReceiptsJson { get; set; }
        /// <summary>Delegated grant that authorized this reservation; null for avatar-bearer reservations.</summary>
        public string GrantId { get; set; }
        /// <summary>What this reservation added to the grant's reserved bucket (the service's cost plus the request fee). Settlement and release take back
        /// exactly this, never a recomputed figure.</summary>
        public decimal ReservedGrantChargeUsd { get; set; }
        /// <summary>Set when an unknown-outcome hold could not move to platform exposure and needs an administrator.</summary>
        public DateTime? ExposureReviewAtUtc { get; set; }
        public string ExposureReviewReason { get; set; }
        [System.Text.Json.Serialization.JsonIgnore] public bool AlreadyAuthorized { get; set; }
    }

    public class SubscriptionUsageAggregate
    {
        public string Id { get; set; }
        public string UserId { get; set; }
        public string Month { get; set; }
        public string Day { get; set; }
        public long MonthlyRequests { get; set; }
        public long DailyCalls { get; set; }
        public long DailyTokens { get; set; }
        public long ReservedUnits { get; set; }
        public decimal ReservedCostUsd { get; set; }
        public decimal SettledCostUsd { get; set; }
        public decimal ReservedOverageUsd { get; set; }
        public decimal SettledOverageUsd { get; set; }
        public decimal ReservedAppRequestOverageUsd { get; set; }
        public decimal SettledAppRequestOverageUsd { get; set; }
        public DateTime UpdatedAtUtc { get; set; }
    }

    /// <summary>The accounting counters of one calendar period. A zero counter is not written, so a day that only counted
    /// requests stores two fields.</summary>
    public class UsageCounters
    {
        [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingDefault)]
        public long Requests { get; set; }
        [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingDefault)]
        public long ReservedUnits { get; set; }
        [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingDefault)]
        public long SettledUnits { get; set; }
        [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingDefault)]
        public decimal ReservedCostUsd { get; set; }
        [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingDefault)]
        public decimal SettledCostUsd { get; set; }
        [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingDefault)]
        public decimal ReservedOverageUsd { get; set; }
        [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingDefault)]
        public decimal SettledOverageUsd { get; set; }
        [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingDefault)]
        public decimal ReservedAppRequestOverageUsd { get; set; }
        [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingDefault)]
        public decimal SettledAppRequestOverageUsd { get; set; }
        public DateTime UpdatedAtUtc { get; set; }
    }

    /// <summary>One day of a month bucket. Its identity is its key in <see cref="SubscriptionUsageBucket.Days"/> (yyyy-MM-dd).</summary>
    public sealed class SubscriptionUsageDay : UsageCounters { }

    /// <summary>The usage of one subject (an avatar or a pooled app shard) for one UTC month. It is the only bucket record: the
    /// day counters of that month live inside it (<see cref="Days"/>), so one request moves a month and its day with one write.
    /// The logical month and day buckets that readers and the reconciler compare with the audit deltas are produced by
    /// <see cref="UsageBucketViews"/>.</summary>
    public sealed class SubscriptionUsageBucket : UsageCounters
    {
        public string Id { get; set; }
        public string UserId { get; set; }
        /// <summary>"month" for a stored bucket; "day" only for the logical view of one entry of <see cref="Days"/>.</summary>
        public string PeriodType { get; set; }
        public string Period { get; set; }
        public long SettlementSequence { get; set; }
        /// <summary>Day counters of this month by yyyy-MM-dd; null in a logical day view. Only days with activity are present.</summary>
        [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
        public SortedDictionary<string, SubscriptionUsageDay> Days { get; set; }
        /// <summary>Requests out on billing block leases, one entry per node; null when none are out.</summary>
        [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
        public SortedDictionary<string, UsageBlockLease> Leases { get; set; }
        [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingDefault)]
        public long LeaseSequence { get; set; }
    }

    /// <summary>One node's lease on a month bucket.</summary>
    public sealed class UsageBlockLease
    {
        public long Sequence { get; set; }
        public int Size { get; set; }
        /// <summary>The UTC day the block was leased on (yyyy-MM-dd); it is settled into that day.</summary>
        public string Day { get; set; }
        public DateTime ExpiresAtUtc { get; set; }
    }

    public sealed record BlockLeaseOperation(string OperationId, DateTime AtUtc, string Endpoint, string ConsumingService, string Outcome, string RequestFingerprint = null);

    /// <summary>The operations of one settled block. Written once.</summary>
    public sealed class UsageBlockSettlement
    {
        public string Id { get; set; }
        public string UserId { get; set; }
        public string Period { get; set; }
        /// <summary>The day the block was leased, which its requests count against.</summary>
        public string Day { get; set; }
        public string NodeId { get; set; }
        public long Sequence { get; set; }
        public DateTime SettledAtUtc { get; set; }
        public List<BlockLeaseOperation> Operations { get; set; }
    }

    /// <summary>The logical buckets of a stored month bucket: the month itself, then one day bucket per entry of
    /// <see cref="SubscriptionUsageBucket.Days"/> (id <c>subject:day:yyyy-MM-dd</c>), with the same counters the audit deltas must sum to.</summary>
    public static class UsageBucketViews
    {
        public static string DayId(string subject, string day) => subject + ":day:" + day;

        public static IEnumerable<SubscriptionUsageBucket> Expand(SubscriptionUsageBucket month)
        {
            if (month == null) yield break;
            yield return month;
            if (month.Days == null) yield break;
            foreach (var pair in month.Days)
                yield return new SubscriptionUsageBucket
                {
                    Id = DayId(month.UserId, pair.Key), UserId = month.UserId, PeriodType = "day", Period = pair.Key,
                    Requests = pair.Value.Requests, ReservedUnits = pair.Value.ReservedUnits, SettledUnits = pair.Value.SettledUnits,
                    ReservedCostUsd = pair.Value.ReservedCostUsd, SettledCostUsd = pair.Value.SettledCostUsd,
                    ReservedOverageUsd = pair.Value.ReservedOverageUsd, SettledOverageUsd = pair.Value.SettledOverageUsd,
                    ReservedAppRequestOverageUsd = pair.Value.ReservedAppRequestOverageUsd,
                    SettledAppRequestOverageUsd = pair.Value.SettledAppRequestOverageUsd, UpdatedAtUtc = pair.Value.UpdatedAtUtc
                };
        }
    }

    /// <summary>Append-only financial history; corrections append signed deltas without changing existing entries.</summary>
    public sealed class SubscriptionUsageAuditEntry
    {
        public string Id { get; set; }
        public string OperationId { get; set; }
        public string UserId { get; set; }
        public string ConsumingService { get; set; }
        public string Kind { get; set; }
        public string Actor { get; set; }
        public string Reason { get; set; }
        public DateTime OccurredAtUtc { get; set; }
        public string Month { get; set; }
        public string Day { get; set; }
        public long RequestsDelta { get; set; }
        public long ReservedUnitsDelta { get; set; }
        public long SettledUnitsDelta { get; set; }
        public decimal ReservedCostDeltaUsd { get; set; }
        public decimal SettledCostDeltaUsd { get; set; }
        public decimal ReservedOverageDeltaUsd { get; set; }
        public decimal SettledOverageDeltaUsd { get; set; }
        public decimal ReservedAppRequestOverageDeltaUsd { get; set; }
        public decimal SettledAppRequestOverageDeltaUsd { get; set; }
        public decimal OverageWriteOffDeltaUsd { get; set; }
        public PersonalChargeMovement[] PersonalChargeMovements { get; set; }
        public string PayloadJson { get; set; }
        public string ExternalReference { get; set; }
        public string CorrectionKind { get; set; }
        public string Provider { get; set; }
        public string ProviderRequestId { get; set; }
    }

    public sealed class UsageCorrectionRequest
    {
        public string CorrectionKind { get; set; }
        public string Provider { get; set; }
        public string ProviderRequestId { get; set; }
        public string CorrectionId { get; set; }
        public string OperationId { get; set; }
        public string Reason { get; set; }
        public string EvidenceReference { get; set; }
        public decimal CostDeltaUsd { get; set; }
        public decimal AppRequestChargeDeltaUsd { get; set; }
        public long UnitsDelta { get; set; }
    }

    public sealed class SubscriptionUsagePolicy
    {
        public int MonthlyRequestLimit { get; set; }
        public int DailyCallLimit { get; set; }
        public long DailyTokenLimit { get; set; }
        public decimal MonthlyBudgetUsd { get; set; }
    }

    public static class SubscriptionUsagePolicyEvaluator
    {
        public static void EnsureAuthorized(SubscriptionUsagePolicy policy, SubscriptionUsageAggregate aggregate, long requestedUnits, decimal estimatedCostUsd)
        {
            if (requestedUnits < 0) throw new ArgumentOutOfRangeException(nameof(requestedUnits));
            if (estimatedCostUsd < 0) throw new ArgumentOutOfRangeException(nameof(estimatedCostUsd));
            if (policy.MonthlyRequestLimit >= 0 && aggregate.MonthlyRequests >= policy.MonthlyRequestLimit)
                throw new SubscriptionUsageLimitException("MONTHLY_REQUEST_LIMIT_EXCEEDED", "The monthly request limit has been reached.");
            if (policy.DailyCallLimit > 0 && aggregate.DailyCalls >= policy.DailyCallLimit)
                throw new SubscriptionUsageLimitException("DAILY_CALL_LIMIT_EXCEEDED", "The daily call limit has been reached.");
            if (policy.DailyTokenLimit > 0 && checked(aggregate.DailyTokens + aggregate.ReservedUnits + requestedUnits) > policy.DailyTokenLimit)
                throw new SubscriptionUsageLimitException("DAILY_TOKEN_LIMIT_EXCEEDED", "The daily token limit would be exceeded.");
            if (policy.MonthlyBudgetUsd > 0 && estimatedCostUsd > 0 && checked(aggregate.ReservedCostUsd + aggregate.SettledCostUsd + estimatedCostUsd) > policy.MonthlyBudgetUsd)
                throw new SubscriptionUsageLimitException("MONTHLY_BUDGET_EXCEEDED", "The monthly usage budget would be exceeded.");
        }
    }
}
