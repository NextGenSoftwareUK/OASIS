using System;
using NextGenSoftware.OASIS.API.ONODE.WebAPI.Services.Subscription;

namespace NextGenSoftware.OASIS.API.ONODE.WebAPI.Services.Subscription.Ledger;

/// <summary>
/// Every ledger document type as one <see cref="LedgerKind{T}"/> (the former collection). This file holds the usage kinds;
/// the billing, grant, app-account, overage and reconciliation kinds live in their own <c>LedgerKinds.*.cs</c> partials next to
/// the code that uses them. Query-field names are constants in <see cref="LedgerKeys"/> so filters read <c>CosmicQueryMetadata.Value&lt;string&gt;(row, LedgerKeys.UserId)</c>.
/// </summary>
public static partial class LedgerKinds
{
    /// <summary>One reservation/settlement operation. Key: OperationId.</summary>
    public static readonly LedgerKind<SubscriptionUsageEvent> UsageEvents = new("subscription_usage_events",
        x => x.OperationId,
        (f, x) => f.Text("OperationId", x.OperationId).Text("UserId", x.UserId).Text("Status", x.Status)
            .Text("PooledAppId", x.PooledAppId).Text("AppId", x.AppId)
            .Text("BillingStatementId", x.BillingStatementId).Text("AppBillingStatementId", x.AppBillingStatementId)
            .Time("AuthorizedAtUtc", x.AuthorizedAtUtc).Time("ExpiresAtUtc", x.ExpiresAtUtc).Time("SettledAtUtc", x.SettledAtUtc)
            .Text("PaidOveragePricingVersion", x.PaidOveragePricingVersion).Number("SettledSequence", x.SettledSequence)
            .Flag("PersonalOverageCharge", x.SettledRequestOverageUsd > 0 || x.SettledAiOverageUsd > 0 || x.PersonalAiCorrectionUsd > 0)
            .Flag("AppRequestCharge", x.SettledAppRequestOverageUsd > 0).Flag("SettledCost", x.SettledCostUsd > 0)
            .Time("ExposureReviewAtUtc", x.ExposureReviewAtUtc));

    /// <summary>Calendar bucket (month or day) of one subject. Key: Id = subject:type:period.</summary>
    public static readonly LedgerKind<SubscriptionUsageBucket> UsageBuckets = new("subscription_usage_buckets",
        x => x.Id,
        (f, x) => f.Text("UserId", x.UserId).Text("PeriodType", x.PeriodType).Text("Period", x.Period));

    /// <summary>A settled billing block. Key: Id = subject:period:node:sequence, so a retried settlement cannot count twice.</summary>
    public static readonly LedgerKind<UsageBlockSettlement> UsageBlockSettlements = new("subscription_usage_block_settlements",
        x => x.Id,
        (f, x) => f.Text("UserId", x.UserId).Text("Period", x.Period).Time("SettledAtUtc", x.SettledAtUtc));

    /// <summary>Append-only audit entry. Key: Id.</summary>
    public static readonly LedgerKind<SubscriptionUsageAuditEntry> UsageAudit = new("subscription_usage_audit",
        x => x.Id,
        (f, x) => f.Text("Id", x.Id).Text("UserId", x.UserId).Text("OperationId", x.OperationId).Text("Kind", x.Kind).Text("Month", x.Month)
            .Time("OccurredAtUtc", x.OccurredAtUtc));

    /// <summary>Provider receipt claim. Key: Id = SHA-256 of [provider, providerRequestId]. Only ever read by key (nothing filters or
    /// orders by one of its fields), so it projects nothing and the document is stored once.</summary>
    public static readonly LedgerKind<UsageReceiptRecord> UsageReceipts = new("subscription_usage_receipts",
        x => x.Id);

    /// <summary>A hold moved out of a user's budget because its provider outcome is still unknown. Key: OperationId.</summary>
    public static readonly LedgerKind<PlatformExposureRecord> PlatformExposures = new("subscription_platform_exposure",
        x => x.OperationId, (f, x) => f.Text("OperationId", x.OperationId).Text("Month", x.Month));

    /// <summary>One user's moved total for a month; concurrent moves write the same record, so the cap holds. Key: Id.</summary>
    public static readonly LedgerKind<PlatformExposureUserTotal> PlatformExposureTotals = new("subscription_platform_exposure_totals", x => x.Id);

    /// <summary>When the exposure policy first ran. Key: Id.</summary>
    public static readonly LedgerKind<PlatformExposureActivation> PlatformExposureState = new("subscription_platform_exposure_state", x => x.Id);

    /// <summary>Opening-balance marker, plan and batches. Key: Id.</summary>
    public static readonly LedgerKind<UsageMigrationRecord> UsageMigrations = new("subscription_usage_migrations", x => x.Id);

    /// <summary>The avatar's subscription. Key: UserId. Every authorization also rewrites it (AuthorizationVersion + 1),
    /// so its revision check serializes admissions against Stripe and administrator changes.</summary>
    public static readonly LedgerKind<SubscriptionRecord> Subscriptions = new("subscription_records",
        x => x.UserId,
        (f, x) => f.Text("UserId", x.UserId).Text("StripeCustomerId", x.StripeCustomerId).Text("StripeSubscriptionId", x.StripeSubscriptionId)
            .Time("SandboxExpiresAtUtc", x.SandboxExpiresAtUtc),
        new LedgerUniqueKey<SubscriptionRecord>("stripe_subscription", x => x.StripeSubscriptionId),
        new LedgerUniqueKey<SubscriptionRecord>("stripe_customer", x => x.StripeCustomerId));

    /// <summary>A paid invoice. Key: StripeInvoiceId (the old unique index).</summary>
    public static readonly LedgerKind<OrderRecord> Orders = new("subscription_orders",
        x => x.StripeInvoiceId, (f, x) => f.Text("Id", x.Id).Text("UserId", x.UserId).Time("CreatedAt", x.CreatedAt));

    /// <summary>Free-form billing audit/evidence row (the former BsonDocument collection). Key: Id.</summary>
    public static readonly LedgerKind<LedgerDocument> BillingAudit = new("subscription_billing_audit",
        x => x.Id, (f, x) => f.Text("Kind", x.Kind).Text("UserId", x.Text("UserId")).Time("OccurredAtUtc", x.Time("OccurredAtUtc")));

    /// <summary>The kinds that must be empty before an empty-new-installation ledger may be initialised (the former protected
    /// collections; the external-receipt and reconciliation kinds are declared by name here so the gate covers them).</summary>
    public static readonly ILedgerKind[] ProtectedFromEmptyInitialization =
    {
        UsageEvents, UsageBuckets, UsageAudit, UsageReceipts, UsageBlockSettlements, Subscriptions, Orders, BillingAudit, PlatformExposures,
        new LedgerKindName("subscription_usage_external_receipts"), new LedgerKindName("subscription_usage_reconciliation")
    };
}

/// <summary>A kind known only by name (used by the empty-installation gate).</summary>
internal sealed record LedgerKindName(string Name) : ILedgerKind
{
    public string HolonKind => LedgerKind<object>.HolonKindPrefix + Name;
    Guid ILedgerKind.IdOf(string naturalKey) => new LedgerKind<object>(Name, _ => naturalKey).IdOf(naturalKey);
}
