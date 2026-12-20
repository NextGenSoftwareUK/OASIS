// FROZEN BASELINE: copy of ONODE/NextGenSoftware.OASIS.API.ONODE.WebAPI/Services/Subscription/SubscriptionModels.cs at commit 7d394d8166 (last raw-MongoDB billing code, before the holon ledger port). Namespace and class names are the only edits.
// Used ONLY by the holon billing benchmark as the 'old' side of the comparison. Never reference from production code; do not edit.
using System;
using MongoDB.Bson;
using MongoDB.Bson.Serialization.Attributes;

namespace NextGenSoftware.OASIS.API.ONODE.WebAPI.Benchmarks.FrozenRawMongoBaseline
{
    [BsonIgnoreExtraElements]
    public class SubscriptionRecord
    {
        [BsonIgnore] public bool IsBillingAdmissionOpen => AccountClosureOperationId == null && !AccountClosureStartedAtUtc.HasValue;
        public bool IsActiveAt(DateTime utcNow) => IsBillingAdmissionOpen && (Status is "active" or "trialing" or "free") &&
            (!CurrentPeriodEnd.HasValue || CurrentPeriodEnd.Value > utcNow);
        [BsonIgnoreIfNull] public string AccountClosureOperationId { get; set; }
        [BsonIgnoreIfNull] public DateTime? AccountClosureStartedAtUtc { get; set; }

        [BsonId] public string UserId { get; set; }
        public DateTime? StripeSubscriptionCreatedAtUtc { get; set; }
        public DateTime? LastStripeEventCreatedAtUtc { get; set; }
        public string LastStripeEventId { get; set; }
        public long AuthorizationVersion { get; set; }
        public DateTime? FreePlanActivatedAtUtc { get; set; }
        public string StripeCustomerId { get; set; }
        public string StripeSubscriptionId { get; set; }
        public string PlanId { get; set; }
        /// <summary>Set only when an administrator granted the plan without Stripe (see GrantPlanAsync).</summary>
        public string AdminGrantedBy { get; set; }
        public string AdminGrantReason { get; set; }
        public string Status { get; set; } // active, cancelled, past_due, trialing, free
        public bool PayAsYouGoEnabled { get; set; }
        public string PaidOverageConsentId { get; set; }
        public int PaidOverageConsentSchemaVersion { get; set; }
        public string PaidOverageConsentPlanId { get; set; }
        public long PaidOveragePreferenceVersion { get; set; }
        public long PaidOverageConsentPreferenceVersion { get; set; }
        public string PaidOverageTermsVersion { get; set; }
        public string PaidOverageTermsSha256 { get; set; }
        public DateTime? PaidOverageTermsAcceptedAtUtc { get; set; }
        [BsonRepresentation(BsonType.Decimal128)] public decimal MonthlyOverageLimitUsd { get; set; }
        public bool CancelAtPeriodEnd { get; set; }
        public bool OveragePaymentBlocked { get; set; }
        public DateTime? CurrentPeriodStart { get; set; }
        public DateTime? CurrentPeriodEnd { get; set; }
        /// <summary>Set only by the sandbox issuer. No TTL: unresolved operations and audit history must survive expiry.</summary>
        public DateTime? SandboxExpiresAtUtc { get; set; }
        public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
        public DateTime UpdatedAt { get; set; } = DateTime.UtcNow;
    }

    public class UsageRecord
    {
        public string UserId { get; set; }
        public int Year { get; set; }
        public int Month { get; set; }
        public long RequestCount { get; set; }
        public long OverageCount { get; set; }
        public double StorageUsedGB { get; set; }
        public DateTime LastUpdated { get; set; } = DateTime.UtcNow;
    }

    public class OrderRecord
    {
        public string Id { get; set; } = Guid.NewGuid().ToString();
        public string UserId { get; set; }
        public string PlanId { get; set; }
        public string StripeInvoiceId { get; set; }
        [BsonIgnoreIfNull] public string HostedInvoiceUrl { get; set; }
        [BsonIgnoreIfNull] public string InvoicePdfUrl { get; set; }
        public string Description { get; set; }
        [BsonRepresentation(BsonType.Decimal128)] public decimal Amount { get; set; }
        public string Currency { get; set; } = "USD";
        [BsonRepresentation(BsonType.Decimal128)] public decimal? BilledAmount { get; set; }
        public string Status { get; set; } = "paid"; // paid, open, void, uncollectible
        public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
    }
}
