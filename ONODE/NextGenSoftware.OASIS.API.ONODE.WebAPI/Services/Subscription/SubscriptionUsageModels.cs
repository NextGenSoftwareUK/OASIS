using System;
using System.Collections.Generic;
using MongoDB.Bson;
using MongoDB.Bson.Serialization.Attributes;
using NextGenSoftware.OASIS.API.Core.Services.Subscriptions;

namespace NextGenSoftware.OASIS.API.ONODE.WebAPI.Services.Subscription
{
    public sealed class SubscriptionUsageSummary
    {
        public string UserId { get; set; }
        public string PlanId { get; set; }
        /// <summary>Whether the plan is paid and active (a trial does not count): what minting needs.</summary>
        public bool? HasActivePaidPlan { get; set; }
        public int Karma { get; set; }
        public long MonthlyRequests { get; set; }
        public long DailyCalls { get; set; }
        public long DailyTokens { get; set; }
        public long ReservedTokens { get; set; }
        public decimal MonthlySpendUsd { get; set; }
        public int DailyCallLimit { get; set; }
        public long DailyTokenLimit { get; set; }
        [BsonRepresentation(BsonType.Decimal128)] public decimal MonthlyBudgetUsd { get; set; }
        public long DailyCallsRemaining { get; set; }
        public long DailyTokensRemaining { get; set; }
        public decimal MonthlyBudgetRemainingUsd { get; set; }
        public DateTime UpdatedAtUtc { get; set; }
    }

    [BsonIgnoreExtraElements]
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
        [BsonRepresentation(BsonType.Decimal128)] public decimal ReservedAppRequestOverageUsd { get; set; }
        [BsonRepresentation(BsonType.Decimal128)] public decimal SettledAppRequestOverageUsd { get; set; }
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
        [BsonRepresentation(BsonType.Decimal128)] public decimal ReservedCostUsd { get; set; }
        [BsonRepresentation(BsonType.Decimal128)] public decimal SettledCostUsd { get; set; }
        public string CostSource { get; set; }
        public string PricingCatalogueVersion { get; set; }
        public string SettlementFingerprint { get; set; }
        public string PaidOveragePricingVersion { get; set; }
        public PersonalOverageChargeTerms PersonalOverageChargeTerms { get; set; }
        public long PersonalChargeVersion { get; set; }
        [BsonRepresentation(BsonType.Decimal128)] public decimal PersonalAiCorrectionUsd { get; set; }
        [BsonRepresentation(BsonType.Decimal128)] public decimal PersonalAiWriteOffUsd { get; set; }
        public string BillingStatementId { get; set; }
        public long SettledSequence { get; set; }
        [BsonRepresentation(BsonType.Decimal128)] public decimal ReservedOverageUsd { get; set; }
        [BsonRepresentation(BsonType.Decimal128)] public decimal ReservedRequestOverageUsd { get; set; }
        [BsonRepresentation(BsonType.Decimal128)] public decimal SettledRequestOverageUsd { get; set; }
        [BsonRepresentation(BsonType.Decimal128)] public decimal SettledAiOverageUsd { get; set; }
        public DateTime AuthorizedAtUtc { get; set; }
        public DateTime ExpiresAtUtc { get; set; }
        public DateTime? SettledAtUtc { get; set; }
        public string ProviderReceiptsJson { get; set; }
        /// <summary>Delegated grant that authorized this reservation; null for avatar-bearer reservations.</summary>
        public string GrantId { get; set; }
        /// <summary>What this reservation added to the grant's reserved bucket (the service's cost plus the request fee). Settlement and release take back
        /// exactly this, never a recomputed figure.</summary>
        [BsonRepresentation(BsonType.Decimal128)] public decimal ReservedGrantChargeUsd { get; set; }
        /// <summary>Set when an unknown-outcome hold could not move to platform exposure and needs an administrator.</summary>
        [BsonIgnoreIfNull] public DateTime? ExposureReviewAtUtc { get; set; }
        [BsonIgnoreIfNull] public string ExposureReviewReason { get; set; }
        [BsonIgnore] public bool AlreadyAuthorized { get; set; }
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
        [BsonRepresentation(BsonType.Decimal128)] public decimal ReservedOverageUsd { get; set; }
        [BsonRepresentation(BsonType.Decimal128)] public decimal SettledOverageUsd { get; set; }
        [BsonRepresentation(BsonType.Decimal128)] public decimal ReservedAppRequestOverageUsd { get; set; }
        [BsonRepresentation(BsonType.Decimal128)] public decimal SettledAppRequestOverageUsd { get; set; }
        public DateTime UpdatedAtUtc { get; set; }
    }

    public sealed class SubscriptionUsageBucket
    {
        [BsonId] public string Id { get; set; }
        public string UserId { get; set; }
        public string PeriodType { get; set; }
        public string Period { get; set; }
        public long Requests { get; set; }
        public long SettlementSequence { get; set; }
        public long ReservedUnits { get; set; }
        public long SettledUnits { get; set; }
        [BsonRepresentation(BsonType.Decimal128)] public decimal ReservedCostUsd { get; set; }
        [BsonRepresentation(BsonType.Decimal128)] public decimal SettledCostUsd { get; set; }
        [BsonRepresentation(BsonType.Decimal128)] public decimal ReservedOverageUsd { get; set; }
        [BsonRepresentation(BsonType.Decimal128)] public decimal SettledOverageUsd { get; set; }
        [BsonRepresentation(BsonType.Decimal128)] public decimal ReservedAppRequestOverageUsd { get; set; }
        [BsonRepresentation(BsonType.Decimal128)] public decimal SettledAppRequestOverageUsd { get; set; }
        public DateTime UpdatedAtUtc { get; set; }
    }

    /// <summary>Append-only financial history; corrections append signed deltas without changing existing entries.</summary>
    public sealed class SubscriptionUsageAuditEntry
    {
        [BsonId] public string Id { get; set; }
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
        [BsonRepresentation(BsonType.Decimal128)] public decimal ReservedCostDeltaUsd { get; set; }
        [BsonRepresentation(BsonType.Decimal128)] public decimal SettledCostDeltaUsd { get; set; }
        [BsonRepresentation(BsonType.Decimal128)] public decimal ReservedOverageDeltaUsd { get; set; }
        [BsonRepresentation(BsonType.Decimal128)] public decimal SettledOverageDeltaUsd { get; set; }
        [BsonRepresentation(BsonType.Decimal128)] public decimal ReservedAppRequestOverageDeltaUsd { get; set; }
        [BsonRepresentation(BsonType.Decimal128)] public decimal SettledAppRequestOverageDeltaUsd { get; set; }
        [BsonRepresentation(BsonType.Decimal128)] public decimal OverageWriteOffDeltaUsd { get; set; }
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
        [BsonRepresentation(BsonType.Decimal128)] public decimal MonthlyBudgetUsd { get; set; }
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
