using System;
using System.Globalization;
using NextGenSoftware.OASIS.API.ONODE.WebAPI.Services.SubscriptionReconciliation;

namespace NextGenSoftware.OASIS.API.ONODE.WebAPI.Services.Subscription.Ledger;

/// <summary>The billing, grant, app-account, overage and notification kinds (the former collections of the same names).</summary>
public static partial class LedgerKinds
{
    /// <summary>An application's own plan. Key: AppId.</summary>
    public static readonly LedgerKind<AppAccountRecord> AppAccounts = new("subscription_app_accounts", x => x.AppId,
        (f, x) => f.Text("AppId", x.AppId).List("OwnerAvatarIds", x.OwnerAvatarIds));

    /// <summary>A prepared overage statement. Key: Id. The old partial-unique Stripe invoice index is a unique key.</summary>
    public static readonly LedgerKind<PaidOverageStatement> OverageStatements = new("subscription_overage_statements", x => x.Id,
        (f, x) => f.Text("UserId", x.UserId).Text("Month", x.Month).Text("Scope", x.Scope).Text("State", x.State)
            .Text("AppId", x.AppId).Text("PayerAvatarId", x.PayerAvatarId).Text("StripeCustomerId", x.StripeCustomerId)
            .Flag("PaymentFailed", x.PaymentFailed).Time("CreatedAtUtc", x.CreatedAtUtc)
            .Time("NextAttemptAtUtc", x.NextAttemptAtUtc).Time("LeaseUntilUtc", x.LeaseUntilUtc),
        new LedgerUniqueKey<PaidOverageStatement>("stripe_invoice", x => string.IsNullOrEmpty(x.StripeInvoiceId) ? null : x.StripeInvoiceId));

    /// <summary>A signed correction credit/debit attributed to an original statement. Key: Id.</summary>
    public static readonly LedgerKind<PaidOverageAdjustment> OverageAdjustments = new("subscription_overage_adjustments", x => x.Id,
        (f, x) => f.Text("UserId", x.UserId).Text("Month", x.Month).Text("BillingStatementId", x.BillingStatementId)
            .Number("MonthKey", MonthKey(x.Month)).Flag("Credit", x.AmountUsd < 0).Time("CreatedAtUtc", x.CreatedAtUtc));

    /// <summary>A delegated usage grant. Key: GrantId.</summary>
    internal static readonly LedgerKind<GrantDocument> Grants = new("subscription_usage_grants", x => x.GrantId,
        (f, x) => f.Text("UserId", x.UserId).Time("CreatedAtUtc", x.CreatedAtUtc).Time("ExpiresAtUtc", x.ExpiresAtUtc)
            .Time("RevokedAtUtc", x.RevokedAtUtc));

    /// <summary>A grant's month bucket. Key: Id = grantId:month.</summary>
    internal static readonly LedgerKind<GrantBucket> GrantBuckets = new("subscription_usage_grant_buckets", x => x.Id);

    /// <summary>Notification thresholds, the sent-warning marker per subject, and prepared warning emails. Key: Id.</summary>
    public static readonly LedgerKind<LedgerDocument> NotificationSettings = new("usage_notification_settings", x => x.Id);

    /// <summary>Independent provider or Stripe evidence for the reconciliation. Key: Id = source:[service:provider:]externalId (immutable).</summary>
    public static readonly LedgerKind<UsageExternalReceipt> UsageExternalReceipts = new("subscription_usage_external_receipts", x => x.Id,
        (f, x) => f.Text("Id", x.Id).Text("Source", x.Source).Text("UserId", x.UserId).Text("Month", x.Month).Text("OperationId", x.OperationId));

    /// <summary>A derived reconciliation state of one account-month. Key: Id = hash of every result field except the check time,
    /// so repeated passes over unchanged state share one report whose CheckedAtUtc only moves forward.</summary>
    public static readonly LedgerKind<UsageReconciliationReport> ReconciliationReports = new("subscription_usage_reconciliation", x => x.Id,
        (f, x) => f.Text("Id", x.Id).Text("UserId", x.UserId).Text("Month", x.Month).Time("CheckedAtUtc", x.CheckedAtUtc));

    /// <summary>yyyy-MM as the number yyyyMM so months order and compare as numbers.</summary>
    public static long MonthKey(string month) => string.IsNullOrEmpty(month) ? 0 :
        long.Parse(DateTime.ParseExact(month, "yyyy-MM", CultureInfo.InvariantCulture).ToString("yyyyMM", CultureInfo.InvariantCulture), CultureInfo.InvariantCulture);
}
