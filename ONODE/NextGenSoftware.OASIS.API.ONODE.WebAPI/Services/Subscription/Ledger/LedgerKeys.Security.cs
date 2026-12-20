namespace NextGenSoftware.OASIS.API.ONODE.WebAPI.Services.Subscription.Ledger;

/// <summary>Projected query fields of the security-state kinds (MFA, access log, version purge, sealed history;
/// see <c>LedgerKinds.Security.cs</c>); each is <c>"ledger_" + field name</c>.</summary>
public static partial class LedgerKeys
{
    /// <summary>The avatar a record belongs to, as a lower-case "D"-format Guid string.</summary>
    public const string AvatarId = "ledger_AvatarId";
    /// <summary>Delimited list "|id|id|" of the holon ids an access-log event read.</summary>
    public const string HolonIds = "ledger_HolonIds";
    /// <summary>UTC ticks (long); when a pending holon purge becomes due; 0 when not scheduled.</summary>
    public const string PurgeAfterUtc = "ledger_PurgeAfterUtc";
    /// <summary>True when an avatar's switch is on.</summary>
    public const string Enabled = "ledger_Enabled";
}
