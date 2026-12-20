namespace NextGenSoftware.OASIS.API.ONODE.WebAPI.Services.Subscription.Ledger;

/// <summary>Projected query fields of the billing, grant, app-account, overage and notification kinds
/// (see <c>LedgerKinds.Billing.cs</c>); each is <c>"ledger_" + field name</c>.</summary>
public static partial class LedgerKeys
{
    /// <summary>"provider" or "stripe" (external reconciliation receipts).</summary>
    public const string Source = "ledger_Source";
    /// <summary>UTC ticks (long); the time a reconciliation report was last checked.</summary>
    public const string CheckedAtUtc = "ledger_CheckedAtUtc";
    /// <summary>UTC ticks (long).</summary>
    public const string CreatedAt = "ledger_CreatedAt";
    /// <summary>UTC ticks (long).</summary>
    public const string CreatedAtUtc = "ledger_CreatedAtUtc";
    /// <summary>UTC ticks (long); 0 when not revoked.</summary>
    public const string RevokedAtUtc = "ledger_RevokedAtUtc";
    /// <summary>UTC ticks (long).</summary>
    public const string NextAttemptAtUtc = "ledger_NextAttemptAtUtc";
    /// <summary>UTC ticks (long); 0 when not leased.</summary>
    public const string LeaseUntilUtc = "ledger_LeaseUntilUtc";
    /// <summary>UTC ticks (long); 0 when not a sandbox subscription.</summary>
    public const string SandboxExpiresAtUtc = "ledger_SandboxExpiresAtUtc";
    /// <summary>Delimited list "|a|b|" of the app owner avatar ids.</summary>
    public const string OwnerAvatarIds = "ledger_OwnerAvatarIds";
    public const string Scope = "ledger_Scope";
    public const string State = "ledger_State";
    public const string PayerAvatarId = "ledger_PayerAvatarId";
    public const string StripeCustomerId = "ledger_StripeCustomerId";
    public const string StripeSubscriptionId = "ledger_StripeSubscriptionId";
    public const string StripeInvoiceId = "ledger_StripeInvoiceId";
    public const string PaidOveragePricingVersion = "ledger_PaidOveragePricingVersion";
    public const string PaymentFailed = "ledger_PaymentFailed";
    /// <summary>Statement month as a number yyyyMM (orderable).</summary>
    public const string MonthKey = "ledger_MonthKey";
    /// <summary>True for a negative (credit) adjustment.</summary>
    public const string Credit = "ledger_Credit";
    public const string SettledSequence = "ledger_SettledSequence";
    /// <summary>True when the settled operation carries a personal request or AI overage charge or correction.</summary>
    public const string PersonalOverageCharge = "ledger_PersonalOverageCharge";
    /// <summary>True when the settled operation carries an app request overage charge.</summary>
    public const string AppRequestCharge = "ledger_AppRequestCharge";
    /// <summary>True when the settled operation has a positive settled cost.</summary>
    public const string SettledCost = "ledger_SettledCost";
}
