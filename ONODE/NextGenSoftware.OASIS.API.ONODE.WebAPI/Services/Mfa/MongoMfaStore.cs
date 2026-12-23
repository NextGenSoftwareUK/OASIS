using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Extensions.Logging;
using NextGenSoftware.OASIS.API.Core.Queries;
using NextGenSoftware.OASIS.API.ONODE.WebAPI.Services.Subscription.Ledger;

namespace NextGenSoftware.OASIS.API.ONODE.WebAPI.Services.Mfa
{
    /// <summary>
    /// MFA state kept server-side as holons (ledger kinds AvatarMfa, AvatarMfaChallenges, AvatarMfaEvents) in the environment's one
    /// database, through the Core COSMIC session. Not stored on the avatar, so no API user can read or edit it. Every change is one
    /// native transaction with revision checks, so a challenge is consumed by exactly one caller and an attempt count never loses an
    /// increment. Expired challenges and events past EventRetentionDays are removed by <see cref="PurgeExpiredAsync"/>
    /// (run by <see cref="MfaRetentionHostedService"/>), not by a database TTL index.
    /// </summary>
    public class MongoMfaStore : IMfaStore
    {
        private readonly LedgerStore _ledger;
        public MongoMfaStore(LedgerStore ledger) { _ledger = ledger ?? throw new ArgumentNullException(nameof(ledger)); }

        private static string Key(Guid id) => id.ToString("D");

        public Task<MfaRecord> GetAsync(Guid avatarId, CancellationToken c)
            => _ledger.RunAsync((s, ct) => s.GetAsync(LedgerKinds.AvatarMfa, Key(avatarId), ct), c);

        public Task SaveAsync(MfaRecord r, CancellationToken c)
            => _ledger.RunAsync(async (s, ct) =>
            {
                await s.PutAsync(LedgerKinds.AvatarMfa, Copy(r), ct);
                // The record keeps no old versions, so the change itself is recorded, in the same unit of work and without secrets.
                s.Insert(LedgerKinds.AvatarMfaEvents, Change(r.AvatarId, "state-changed",
                    $"enabled={r.Enabled} enrolmentPending={r.PendingSecretCipher != null} recoveryCodes={r.RecoveryHashes?.Count ?? 0} failedCodes={r.FailedCount} locked={r.LockedUntil != null}"));
                return true;
            }, c);

        public Task DeleteAsync(Guid avatarId, CancellationToken c)
            => _ledger.RunAsync(async (s, ct) =>
            {
                var existing = await s.GetAsync(LedgerKinds.AvatarMfa, Key(avatarId), ct);
                if (existing != null)
                {
                    s.Delete(LedgerKinds.AvatarMfa, existing);
                    s.Insert(LedgerKinds.AvatarMfaEvents, Change(avatarId, "state-removed", null));
                }
                return true;
            }, c);

        // ActorId is left empty here: the service's own event for the action names who did it.
        private static MfaEvent Change(Guid avatarId, string kind, string detail)
            => new() { Timestamp = DateTime.UtcNow, AvatarId = avatarId, Kind = kind, Detail = detail };

        public Task SaveChallengeAsync(MfaChallenge ch, CancellationToken c)
            => _ledger.RunAsync((s, ct) =>
            {
                s.Insert(LedgerKinds.AvatarMfaChallenges, new MfaChallenge
                { Id = ch.Id, AvatarId = ch.AvatarId, ExpiresAt = ch.ExpiresAt, Attempts = 0, IpAddress = ch.IpAddress });
                return Task.FromResult(true);
            }, c);

        public Task<MfaChallenge> GetChallengeAsync(string id, CancellationToken c)
            => _ledger.RunAsync(async (s, ct) =>
            {
                var d = await s.GetAsync(LedgerKinds.AvatarMfaChallenges, id, ct);
                return d == null ? null : new MfaChallenge { Id = id, AvatarId = d.AvatarId, ExpiresAt = d.ExpiresAt.ToUniversalTime(), Attempts = d.Attempts };
            }, c);

        public Task<int> AddChallengeAttemptAsync(string id, CancellationToken c)
            => _ledger.RunAsync(async (s, ct) =>
            {
                var d = await s.GetAsync(LedgerKinds.AvatarMfaChallenges, id, ct);
                if (d == null) return 0;
                d.Attempts++;
                s.Replace(LedgerKinds.AvatarMfaChallenges, d);
                return d.Attempts;
            }, c);

        public Task<bool> ConsumeChallengeAsync(string id, CancellationToken c)
            => _ledger.RunAsync(async (s, ct) =>
            {
                // Single use: the delete is revision-checked, so of two racing callers one loses, re-reads, finds nothing and gets false.
                var d = await s.GetAsync(LedgerKinds.AvatarMfaChallenges, id, ct);
                if (d == null) return false;
                s.Delete(LedgerKinds.AvatarMfaChallenges, d);
                return true;
            }, c);

        public Task AddEventAsync(MfaEvent e, CancellationToken c)
            => _ledger.RunAsync((s, ct) =>
            {
                s.Insert(LedgerKinds.AvatarMfaEvents, new MfaEvent
                { Id = e.Id, Timestamp = e.Timestamp, AvatarId = e.AvatarId, ActorId = e.ActorId, Kind = e.Kind, Detail = e.Detail });
                return Task.FromResult(true);
            }, c);

        public async Task<IReadOnlyList<MfaEvent>> GetEventsAsync(Guid avatarId, int limit, CancellationToken c)
        {
            var avatar = Key(avatarId);
            var take = Math.Clamp(limit, 1, LedgerSession.DefaultMaximumRows);
            var events = await _ledger.RunAsync((s, ct) => s.FindAsync(LedgerKinds.AvatarMfaEvents,
                row => CosmicQueryMetadata.Value<string>(row, LedgerKeys.AvatarId) == avatar,
                q => q.OrderByDescending(row => CosmicQueryMetadata.Value<long>(row, LedgerKeys.OccurredAtUtc))
                      .ThenBy(row => CosmicQueryMetadata.Value<string>(row, LedgerKeys.Id)).Take(take),
                take, false, ct), c);
            return events.Select(e => new MfaEvent
            { Id = e.Id, Timestamp = e.Timestamp.ToUniversalTime(), AvatarId = avatarId, ActorId = e.ActorId, Kind = e.Kind, Detail = e.Detail }).ToList();
        }

        /// <summary>
        /// Removes at most <paramref name="limit"/> expired challenges and at most <paramref name="limit"/> events older than
        /// <paramref name="eventRetentionDays"/> (0 or less keeps events forever) in one transaction. Returns how many were removed;
        /// a result equal to twice the limit means more may remain.
        /// </summary>
        public Task<int> PurgeExpiredAsync(DateTime nowUtc, int eventRetentionDays, int limit, CancellationToken c)
        {
            if (limit < 1 || limit > LedgerSession.DefaultMaximumRows) throw new ArgumentOutOfRangeException(nameof(limit));
            var now = LedgerFields.Ticks(nowUtc);
            var eventCutoff = eventRetentionDays > 0 ? LedgerFields.Ticks(nowUtc.AddDays(-eventRetentionDays)) : 0L;
            return _ledger.RunAsync(async (s, ct) =>
            {
                var challenges = await s.FindAsync(LedgerKinds.AvatarMfaChallenges,
                    row => CosmicQueryMetadata.Value<long>(row, LedgerKeys.ExpiresAtUtc) <= now,
                    q => q.OrderBy(row => CosmicQueryMetadata.Value<long>(row, LedgerKeys.ExpiresAtUtc)).Take(limit), limit, true, ct);
                foreach (var expired in challenges) s.Delete(LedgerKinds.AvatarMfaChallenges, expired);
                var removed = challenges.Count;
                if (eventCutoff > 0)
                {
                    var old = await s.FindAsync(LedgerKinds.AvatarMfaEvents,
                        row => CosmicQueryMetadata.Value<long>(row, LedgerKeys.OccurredAtUtc) < eventCutoff,
                        q => q.OrderBy(row => CosmicQueryMetadata.Value<long>(row, LedgerKeys.OccurredAtUtc)).Take(limit), limit, true, ct);
                    foreach (var evt in old) s.Delete(LedgerKinds.AvatarMfaEvents, evt);
                    removed += old.Count;
                }
                return removed;
            }, c);
        }

        private static MfaRecord Copy(MfaRecord r) => new MfaRecord
        {
            AvatarId = r.AvatarId, Enabled = r.Enabled, SecretCipher = r.SecretCipher, PendingSecretCipher = r.PendingSecretCipher,
            RecoveryHashes = r.RecoveryHashes == null ? new List<string>() : new List<string>(r.RecoveryHashes),
            LastStep = r.LastStep, FailedCount = r.FailedCount, LockedUntil = r.LockedUntil, UpdatedAt = r.UpdatedAt
        };
    }

    /// <summary>
    /// Removes expired MFA challenges and events past EventRetentionDays in bounded passes (the retention the Mongo TTL indexes used
    /// to give). Does nothing at all while Security.Mfa.Enabled is false, so a node without MFA never touches the store.
    /// </summary>
    public sealed class MfaRetentionHostedService : Microsoft.Extensions.Hosting.BackgroundService
    {
        public const int PassLimit = 500;
        public const int MaxPassesPerCycle = 10;
        public static readonly TimeSpan Interval = TimeSpan.FromMinutes(5);
        private readonly MongoMfaStore _store;
        private readonly Func<NextGenSoftware.OASIS.API.DNA.MfaSettings> _settings;
        private readonly Func<DateTime> _clock;
        private readonly Microsoft.Extensions.Logging.ILogger<MfaRetentionHostedService> _logger;

        public MfaRetentionHostedService(MongoMfaStore store, Func<NextGenSoftware.OASIS.API.DNA.MfaSettings> settings,
            Microsoft.Extensions.Logging.ILogger<MfaRetentionHostedService> logger, Func<DateTime> clock = null)
        { _store = store; _settings = settings; _logger = logger; _clock = clock ?? (() => DateTime.UtcNow); }

        /// <summary>One bounded cycle: up to <see cref="MaxPassesPerCycle"/> passes while a pass is full. Returns how many records were removed.</summary>
        public async Task<int> RunCycleAsync(CancellationToken c)
        {
            var settings = _settings();
            if (settings?.Enabled != true) return 0;
            var total = 0;
            for (var pass = 0; pass < MaxPassesPerCycle; pass++)
            {
                var removed = await _store.PurgeExpiredAsync(_clock(), settings.EventRetentionDays, PassLimit, c).ConfigureAwait(false);
                total += removed;
                if (removed < PassLimit) break;
            }
            return total;
        }

        protected override async Task ExecuteAsync(CancellationToken stoppingToken)
        {
            while (!stoppingToken.IsCancellationRequested)
            {
                try { await Task.Delay(Interval, stoppingToken).ConfigureAwait(false); } catch (OperationCanceledException) { break; }
                await NextGenSoftware.OASIS.API.Core.Services.Hosting.IdleSleep.WaitUntilAwakeAsync(stoppingToken);
                try { await RunCycleAsync(stoppingToken).ConfigureAwait(false); }
                catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested) { break; }
                catch (Exception ex) { _logger.LogError("MFA_RETENTION_FAILED {ExceptionType}", ex.GetType().Name); }
            }
        }
    }
}
