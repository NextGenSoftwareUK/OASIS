namespace NextGenSoftware.OASIS.API.ONODE.WebAPI.Services.Subscription.Ledger;

/// <summary>
/// The metadata key of every projected query field, as compile-time constants (CQL expressions need constants).
/// Always <c>"ledger_" + field name</c> (see <see cref="LedgerFields.Key"/>). Common names are here; a kind that projects
/// another field adds its constant in a <c>LedgerKeys.*.cs</c> partial next to the kind. A key is only meaningful for
/// the kinds that project it (see <see cref="LedgerKinds"/>).
/// </summary>
public static partial class LedgerKeys
{
    public const string OperationId = "ledger_OperationId";
    public const string UserId = "ledger_UserId";
    public const string Status = "ledger_Status";
    public const string ConsumingService = "ledger_ConsumingService";
    public const string PooledAppId = "ledger_PooledAppId";
    public const string AppId = "ledger_AppId";
    public const string GrantId = "ledger_GrantId";
    public const string BillingStatementId = "ledger_BillingStatementId";
    public const string AppBillingStatementId = "ledger_AppBillingStatementId";
    /// <summary>UTC ticks (long).</summary>
    public const string AuthorizedAtUtc = "ledger_AuthorizedAtUtc";
    /// <summary>UTC ticks (long).</summary>
    public const string ExpiresAtUtc = "ledger_ExpiresAtUtc";
    /// <summary>UTC ticks (long); 0 when not settled.</summary>
    public const string SettledAtUtc = "ledger_SettledAtUtc";
    public const string PeriodType = "ledger_PeriodType";
    public const string Period = "ledger_Period";
    /// <summary>UTC ticks (long).</summary>
    public const string UpdatedAtUtc = "ledger_UpdatedAtUtc";
    public const string Kind = "ledger_Kind";
    public const string Id = "ledger_Id";
    public const string Month = "ledger_Month";
    public const string Day = "ledger_Day";
    public const string CorrectionKind = "ledger_CorrectionKind";
    public const string Provider = "ledger_Provider";
    public const string ProviderRequestId = "ledger_ProviderRequestId";
    /// <summary>UTC ticks (long).</summary>
    public const string OccurredAtUtc = "ledger_OccurredAtUtc";
}
