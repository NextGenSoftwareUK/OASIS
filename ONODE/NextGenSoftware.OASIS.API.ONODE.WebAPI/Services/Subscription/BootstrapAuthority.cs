using System;
using System.Threading;
using System.Threading.Tasks;
using NextGenSoftware.OASIS.API.ONODE.WebAPI.Services.Subscription.Ledger;
using NextGenSoftware.OASIS.API.Core.Enums;

namespace NextGenSoftware.OASIS.API.ONODE.WebAPI.Services.Subscription;

/// <summary>Private admission projection. Never stores credentials or the full avatar.</summary>
public sealed class BootstrapAuthorityRecord
{
    public string Id { get; set; }
    public long Revision { get; set; }
    public bool Ready { get; set; }
    public bool Enabled { get; set; }
    // Nullable deliberately: AvatarType's zero/default value is Wizard, not an unprivileged role.
    public AvatarType? Role { get; set; }
    public long TokenVersion { get; set; }
    public long KarmaVersion { get; set; }
    public long Karma { get; set; }
    public DateTime VerifiedUntilUtc { get; set; }
}

/// <summary>
/// Holon-only authority: no ProviderManager, native reader or paid-chain fallback. Each avatar's record is one holon of the
/// ledger store; every transition is a revision-checked read-decide-write, so concurrent writers cannot both win.
/// Writers must invalidate BEFORE changing canonical security/karma state, then publish
/// against the exact returned revision. A failed or uncertain write stays unavailable.
/// </summary>
public sealed class HolonBootstrapAuthority
{
    /// <summary>One record per avatar. Key: the canonical avatar id.</summary>
    public static readonly LedgerKind<BootstrapAuthorityRecord> Records = new("private_bootstrap_authority", x => x.Id);

    private readonly LedgerStore _ledger;
    private readonly TimeProvider _clock;
    public HolonBootstrapAuthority(LedgerStore ledger, TimeProvider clock = null)
    {
        _ledger = ledger ?? throw new ArgumentNullException(nameof(ledger));
        _clock = clock ?? TimeProvider.System;
    }

    public async Task<BootstrapAuthorityRecord> ReadAsync(Guid avatarId, long tokenVersion,
        CancellationToken token = default)
    {
        RequireId(avatarId);
        var record = await _ledger.RunAsync((session, ct) => session.GetAsync(Records, avatarId.ToString("D"), ct), token);
        token.ThrowIfCancellationRequested();
        // Never reuse a timestamp captured before a slow database read.
        Validate(record, avatarId, tokenVersion, _clock.GetUtcNow().UtcDateTime);
        return record;
    }

    /// <summary>
    /// Trusted server provisioning only, after independently verifying canonical identity and karma.
    /// Not an HTTP/client DTO: existence or an uncertain prior insert must be reconciled, never overwritten.
    /// </summary>
    public async Task ProvisionVerifiedAsync(BootstrapAuthorityRecord verified, CancellationToken token = default)
    {
        ArgumentNullException.ThrowIfNull(verified);
        if (verified.Revision != 1)
            throw new ArgumentException("Initial authority revision must be exactly one.", nameof(verified));
        ValidatePublication(verified);
        // Create-only: an existing record is a conflict. The store retries a lost race once it re-reads, and the
        // existence check below then refuses instead of overwriting.
        await _ledger.RunAsync(async (session, ct) =>
        {
            if (await session.GetAsync(Records, verified.Id, ct) != null)
                throw new InvalidOperationException("Bootstrap authority already exists; reconcile it instead of provisioning again.");
            session.Insert(Records, verified);
            return true;
        }, token);
    }

    /// <summary>
    /// One logical canonical mutation, outside provider failover/replication attempts.
    /// Callback must return independently verified canonical state, not a requested update.
    /// Any failure/cancellation after invalidation deliberately leaves authority unavailable.
    /// Never retries a callback or re-enables authority from the previous projection.
    /// </summary>
    public async Task<T> MutateVerifiedAsync<T>(Guid avatarId, long expectedRevision,
        Func<long, CancellationToken, Task<(T Result, BootstrapAuthorityRecord Verified)>> mutateAndVerify,
        CancellationToken token = default)
    {
        ArgumentNullException.ThrowIfNull(mutateAndVerify);
        token.ThrowIfCancellationRequested();
        var revision = await InvalidateAsync(avatarId, expectedRevision, token);
        token.ThrowIfCancellationRequested();
        var completed = await mutateAndVerify(revision, token);
        token.ThrowIfCancellationRequested();
        if (completed.Verified == null || completed.Verified.Id != avatarId.ToString("D")
            || completed.Verified.Revision != revision)
            throw new InvalidOperationException("Canonical verification returned a different bootstrap mutation identity.");
        await PublishAsync(completed.Verified, token);
        return completed.Result;
    }

    // No upsert: invalidation cannot create authority or recover an uncertain provisioning operation.
    public async Task<long> InvalidateAsync(Guid avatarId, long expectedRevision, CancellationToken token = default)
    {
        RequireId(avatarId);
        if (expectedRevision < 1 || expectedRevision == long.MaxValue)
            throw new ArgumentOutOfRangeException(nameof(expectedRevision));
        await _ledger.RunAsync(async (session, ct) =>
        {
            var current = await session.GetAsync(Records, avatarId.ToString("D"), ct);
            if (current == null || current.Revision != expectedRevision || !current.Ready)
                throw new InvalidOperationException("Bootstrap invalidation conflicted; canonical mutation must not start.");
            current.Ready = false;
            current.Revision = checked(current.Revision + 1);
            session.Replace(Records, current);
            return true;
        }, token);
        return expectedRevision + 1;
    }

    public async Task PublishAsync(BootstrapAuthorityRecord verified,
        CancellationToken token = default)
    {
        ValidatePublication(verified);
        await _ledger.RunAsync(async (session, ct) =>
        {
            var current = await session.GetAsync(Records, verified.Id, ct);
            if (current == null || current.Revision != verified.Revision || current.Ready
                || !(current.TokenVersion < verified.TokenVersion
                    || (current.TokenVersion == verified.TokenVersion && current.Enabled == verified.Enabled && current.Role == verified.Role))
                || !(current.KarmaVersion < verified.KarmaVersion
                    || (current.KarmaVersion == verified.KarmaVersion && current.Karma == verified.Karma)))
                throw new InvalidOperationException("Bootstrap publication conflicted; authority remains unavailable.");
            // The stored holon is replaced by the verified projection (same identity, same revision, now ready).
            current.Ready = verified.Ready; current.Enabled = verified.Enabled; current.Role = verified.Role;
            current.TokenVersion = verified.TokenVersion; current.KarmaVersion = verified.KarmaVersion;
            current.Karma = verified.Karma; current.VerifiedUntilUtc = verified.VerifiedUntilUtc;
            session.Replace(Records, current);
            return true;
        }, token);
    }

    private void ValidatePublication(BootstrapAuthorityRecord verified)
    {
        ArgumentNullException.ThrowIfNull(verified);
        if (!Guid.TryParseExact(verified.Id, "D", out var id) || id == Guid.Empty)
            throw new ArgumentException("A canonical avatar ID is required.", nameof(verified));
        ValidateShape(verified, _clock.GetUtcNow().UtcDateTime);
        if (!verified.Ready) throw new ArgumentException("Published authority must be ready.", nameof(verified));
    }

    public static void Validate(BootstrapAuthorityRecord record, Guid avatarId, long tokenVersion, DateTime utcNow)
    {
        RequireId(avatarId);
        if (tokenVersion < 0) throw new ArgumentOutOfRangeException(nameof(tokenVersion));
        if (record == null || record.Id != avatarId.ToString("D"))
            throw new InvalidOperationException("Bootstrap authority is missing or mismatched.");
        ValidateShape(record, utcNow);
        if (!record.Ready) throw new InvalidOperationException("Bootstrap authority has an unfinished mutation.");
        if (!record.Enabled || record.TokenVersion != tokenVersion)
            throw new UnauthorizedAccessException("Avatar disabled or token revoked.");
    }

    private static void ValidateShape(BootstrapAuthorityRecord record, DateTime utcNow)
    {
        if (utcNow.Kind != DateTimeKind.Utc) throw new ArgumentException("An explicit UTC time is required.", nameof(utcNow));
        if (record.Revision < 1 || record.TokenVersion < 0 || record.KarmaVersion < 1
            || !record.Role.HasValue || !Enum.IsDefined(typeof(AvatarType), record.Role.Value)
            || record.VerifiedUntilUtc.Kind != DateTimeKind.Utc || record.VerifiedUntilUtc <= utcNow)
            throw new InvalidOperationException("Bootstrap authority is invalid or expired.");
    }

    private static void RequireId(Guid id)
    { if (id == Guid.Empty) throw new ArgumentException("A nonempty avatar ID is required.", nameof(id)); }
}
