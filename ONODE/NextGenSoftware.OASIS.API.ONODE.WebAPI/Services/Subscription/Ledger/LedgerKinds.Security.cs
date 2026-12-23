using System;
using System.Linq;
using NextGenSoftware.OASIS.API.ONODE.WebAPI.Services.AccessLog;
using NextGenSoftware.OASIS.API.ONODE.WebAPI.Services.Mfa;
using NextGenSoftware.OASIS.API.ONODE.WebAPI.Services.Purge;
using NextGenSoftware.OASIS.API.ONODE.WebAPI.Services.Seal;

namespace NextGenSoftware.OASIS.API.ONODE.WebAPI.Services.Subscription.Ledger;

/// <summary>The security-state kinds: MFA, access log, version purge and sealed-history switches (the former collections of the same names).</summary>
public static partial class LedgerKinds
{
    /// <summary>Per-avatar MFA state, kept server-side (never on the avatar). Key: AvatarId.</summary>
    public static readonly LedgerKind<MfaRecord> AvatarMfa = new("AvatarMfa", x => x.AvatarId.ToString("D"));

    /// <summary>A pending MFA sign-in challenge (single use). Key: Id = SHA-256 of the token. Expired ones are removed by the retention pass.</summary>
    public static readonly LedgerKind<MfaChallenge> AvatarMfaChallenges = new("AvatarMfaChallenges", x => x.Id,
        (f, x) => f.Time("ExpiresAtUtc", x.ExpiresAt));

    /// <summary>Append-only MFA audit event. Key: Id.</summary>
    public static readonly LedgerKind<MfaEvent> AvatarMfaEvents = new("AvatarMfaEvents", x => x.Id.ToString("D"),
        (f, x) => f.Text("Id", x.Id.ToString("D")).Text("AvatarId", x.AvatarId.ToString("D")).Time("OccurredAtUtc", x.Timestamp));

    /// <summary>Append-only access event (ids only, never holon content). Key: Id.</summary>
    public static readonly LedgerKind<AccessLogEvent> AccessLogEvents = new("AccessLogEvents", x => x.Id.ToString("D"),
        (f, x) => f.Text("Id", x.Id.ToString("D")).Text("AvatarId", x.AvatarId.ToString("D")).Time("OccurredAtUtc", x.Timestamp)
            .List("HolonIds", (x.HolonIds ?? new()).Select(id => id.ToString("D"))));

    /// <summary>One holon's purge bookkeeping (schedule, hold, purged). Key: HolonId.</summary>
    public static readonly LedgerKind<HolonPurgeEntry> HolonPurge = new("HolonPurge", x => x.HolonId.ToString("D"),
        (f, x) => f.Text("Id", x.HolonId.ToString("D")).Text("Status", x.Status).Time("PurgeAfterUtc", x.PurgeAfterUtc));

    /// <summary>Insert-only purge audit (no holon content). Key: Id.</summary>
    public static readonly LedgerKind<HolonPurgeAuditEntry> HolonPurgeAudit = new("HolonPurgeAudit", x => x.Id);

    /// <summary>An avatar's own version-purge choice. Key: AvatarId.</summary>
    public static readonly LedgerKind<AvatarPurgeChoiceRecord> AvatarVersionPurge = new("AvatarVersionPurge", x => x.AvatarId.ToString("D"),
        (f, x) => f.Text("Id", x.AvatarId.ToString("D")));

    /// <summary>An avatar's sealed-history switch (default off: no record = off). Key: AvatarId.</summary>
    public static readonly LedgerKind<AvatarHolonSealRecord> AvatarHolonSeal = new("AvatarHolonSeal", x => x.AvatarId.ToString("D"),
        (f, x) => f.Text("Id", x.AvatarId.ToString("D")).Flag("Enabled", x.Enabled));
}
