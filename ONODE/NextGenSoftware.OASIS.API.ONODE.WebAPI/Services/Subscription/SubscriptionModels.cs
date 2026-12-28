using System;

namespace NextGenSoftware.OASIS.API.ONODE.WebAPI.Services.Subscription
{
    public class SubscriptionRecord
    {
        [System.Text.Json.Serialization.JsonIgnore] public bool IsBillingAdmissionOpen => AccountClosureOperationId == null && !AccountClosureStartedAtUtc.HasValue;
        public bool IsActiveAt(DateTime utcNow) => IsBillingAdmissionOpen && (Status is "active" or "trialing" or "free") &&
            (!CurrentPeriodEnd.HasValue || CurrentPeriodEnd.Value > utcNow);
        public string AccountClosureOperationId { get; set; }
        public DateTime? AccountClosureStartedAtUtc { get; set; }

        public string UserId { get; set; }
        public DateTime? StripeSubscriptionCreatedAtUtc { get; set; }
        public DateTime? LastStripeEventCreatedAtUtc { get; set; }
        public string LastStripeEventId { get; set; }
        public long AuthorizationVersion { get; set; }
        /// <summary>Raised only to recall block leases. Every authorization raises AuthorizationVersion, so that cannot be the lease fence.</summary>
        public long LeaseVersion { get; set; }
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
        public decimal MonthlyOverageLimitUsd { get; set; }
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
        public string HostedInvoiceUrl { get; set; }
        public string InvoicePdfUrl { get; set; }
        public string Description { get; set; }
        public decimal Amount { get; set; }
        public string Currency { get; set; } = "USD";
        public decimal? BilledAmount { get; set; }
        public string Status { get; set; } = "paid"; // paid, open, void, uncollectible
        public DateTime CreatedAt { get; set; } = DateTime.UtcNow;
    }
}
