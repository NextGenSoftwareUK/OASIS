using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Extensions.Logging;
using NextGenSoftware.OASIS.API.Core.Holons;
using NextGenSoftware.OASIS.API.Core.Queries;
using NextGenSoftware.OASIS.API.DNA;
using NextGenSoftware.OASIS.API.ONODE.WebAPI;
using NextGenSoftware.OASIS.API.ONODE.WebAPI.Services.Subscription.Ledger;

namespace NextGenSoftware.OASIS.API.ONODE.WebAPI.Services.AccessLog
{
    /// <summary>
    /// Append-only access events kept as holons (ledger kind AccessLogEvents) in the environment's one database. Each event is
    /// projected by holon ids (delimited list), avatar id and time so the two queries stay filtered and ordered natively. A batch is
    /// one native transaction (all of it or none, so a retried batch never duplicates a part). Retention (AccessLog.RetentionDays) is a
    /// bounded purge pass, <see cref="PurgeOlderThanAsync"/>, run by <see cref="AccessLogFlushHostedService"/>; events are otherwise
    /// never updated or deleted.
    /// </summary>
    public class MongoAccessLogStore : IAccessLogStore
    {
        private readonly LedgerStore _ledger;

        public MongoAccessLogStore(LedgerStore ledger) { _ledger = ledger ?? throw new ArgumentNullException(nameof(ledger)); }

        public Task InsertAsync(IReadOnlyList<AccessLogEvent> batch, CancellationToken c)
            => _ledger.RunAsync((s, ct) =>
            {
                foreach (var e in batch)
                    s.Insert(LedgerKinds.AccessLogEvents, new AccessLogEvent
                    {
                        Id = e.Id, Timestamp = e.Timestamp, AvatarId = e.AvatarId, AppId = e.AppId, Operation = e.Operation,
                        HolonType = e.HolonType, HolonIds = e.HolonIds, TotalCount = e.TotalCount, IpAddress = e.IpAddress
                    });
                return Task.FromResult(true);
            }, c);

        public Task<IReadOnlyList<AccessLogEvent>> QueryByHolonAsync(Guid holonId, int limit, int offset, CancellationToken c)
        {
            var member = "|" + holonId.ToString("D") + "|";
            return Query(row => CosmicQueryMetadata.Value<string>(row, LedgerKeys.HolonIds).Contains(member), limit, offset, c);
        }

        public Task<IReadOnlyList<AccessLogEvent>> QueryByAvatarAsync(Guid avatarId, int limit, int offset, CancellationToken c)
        {
            var avatar = avatarId.ToString("D");
            return Query(row => CosmicQueryMetadata.Value<string>(row, LedgerKeys.AvatarId) == avatar, limit, offset, c);
        }

        private async Task<IReadOnlyList<AccessLogEvent>> Query(System.Linq.Expressions.Expression<Func<Holon, bool>> filter,
            int limit, int offset, CancellationToken c)
        {
            var skip = Math.Max(0, offset);
            var take = Math.Clamp(limit, 1, LedgerSession.DefaultMaximumRows);
            var events = await _ledger.RunAsync((s, ct) => s.FindAsync(LedgerKinds.AccessLogEvents, filter,
                // Newest first; the id breaks ties so pages never repeat or skip an event.
                q => q.OrderByDescending(row => CosmicQueryMetadata.Value<long>(row, LedgerKeys.OccurredAtUtc))
                      .ThenBy(row => CosmicQueryMetadata.Value<string>(row, LedgerKeys.Id)).Skip(skip).Take(take),
                take, false, ct), c);
            return events.Select(d => new AccessLogEvent
            {
                Id = d.Id, Timestamp = d.Timestamp.ToUniversalTime(), AvatarId = d.AvatarId, AppId = d.AppId, Operation = d.Operation,
                HolonType = d.HolonType, HolonIds = d.HolonIds ?? new List<Guid>(), TotalCount = d.TotalCount, IpAddress = d.IpAddress
            }).ToList();
        }

        /// <summary>Removes at most <paramref name="limit"/> events recorded before <paramref name="cutoffUtc"/>, oldest first, in one
        /// transaction, and returns how many were removed (a full batch means more may remain).</summary>
        public Task<int> PurgeOlderThanAsync(DateTime cutoffUtc, int limit, CancellationToken c)
        {
            if (limit < 1 || limit > LedgerSession.DefaultMaximumRows) throw new ArgumentOutOfRangeException(nameof(limit));
            var cutoff = LedgerFields.Ticks(cutoffUtc);
            return _ledger.RunAsync(async (s, ct) =>
            {
                var old = await s.FindAsync(LedgerKinds.AccessLogEvents,
                    row => CosmicQueryMetadata.Value<long>(row, LedgerKeys.OccurredAtUtc) < cutoff,
                    q => q.OrderBy(row => CosmicQueryMetadata.Value<long>(row, LedgerKeys.OccurredAtUtc)).Take(limit), limit, true, ct);
                foreach (var e in old) s.Delete(LedgerKinds.AccessLogEvents, e);
                return old.Count;
            }, c);
        }
    }

    /// <summary>Drains accepted access events even after logging is disabled; an empty queue never touches the store.</summary>
    public class AccessLogFlushHostedService : Microsoft.Extensions.Hosting.BackgroundService
    {
        private readonly AccessLogService _service;
        private readonly Func<AccessLogSettings> _settings;
        private readonly IServiceProvider _services;
        private readonly ILogger<AccessLogFlushHostedService> _logger;
        private DateTime _lastOverrideRefresh = DateTime.MinValue;
        /// <summary>Retention runs on this cadence (first run one interval after start), never on the flush path.</summary>
        public static readonly TimeSpan RetentionInterval = TimeSpan.FromMinutes(10);
        private DateTime _lastRetention = DateTime.UtcNow;
        // Timer cancellation stops scheduling; only the caller's shutdown budget
        // may cancel a write already accepted by the store.
        private readonly CancellationTokenSource _flushCancellation = new CancellationTokenSource();
        private readonly CancellationToken _flushToken;
        public AccessLogFlushHostedService(AccessLogService service, Func<AccessLogSettings> settings, ILogger<AccessLogFlushHostedService> logger, IServiceProvider services = null) { _service = service; _settings = settings; _logger = logger; _services = services; _flushToken = _flushCancellation.Token; }

        private async Task RefreshOverridesAsync(CancellationToken c)
        {
            if (_services == null || DateTime.UtcNow - _lastOverrideRefresh < TimeSpan.FromSeconds(60)) return;
            _lastOverrideRefresh = DateTime.UtcNow;
            try
            {
                var repo = (Services.Subscription.MongoSubscriptionUsageRepository)_services.GetService(typeof(Services.Subscription.MongoSubscriptionUsageRepository));
                if (repo == null) return;
                var accounts = await repo.ListAppPolicyOverridesAsync(c).ConfigureAwait(false);
                _service.Overrides.Replace(accounts.Select(a => (a.AppId, a.AccessLogEnabled)));
            }
            catch (OperationCanceledException) when (c.IsCancellationRequested) { throw; }
            catch (Exception ex)
            {
                // A failed refresh retains the complete last published snapshot.
                _logger.LogError("ACCESS_LOG_OVERRIDE_REFRESH_FAILED {ExceptionType}", ex.GetType().Name);
            }
        }

        private async Task PurgeExpiredAsync(CancellationToken c)
        {
            if (DateTime.UtcNow - _lastRetention < RetentionInterval) return;
            _lastRetention = DateTime.UtcNow;
            try { await _service.PurgeExpiredAsync(c).ConfigureAwait(false); }
            catch (OperationCanceledException) when (c.IsCancellationRequested) { return; }
            catch (Exception ex)
            {
                // Retention is retried next interval; it never blocks recording.
                _logger.LogError("ACCESS_LOG_RETENTION_FAILED {ExceptionType}", ex.GetType().Name);
            }
        }

        protected override async Task ExecuteAsync(CancellationToken stoppingToken)
        {
            while (!stoppingToken.IsCancellationRequested)
            {
                var seconds = Math.Max(1, _settings()?.FlushIntervalSeconds ?? 5);
                try { await Task.Delay(TimeSpan.FromSeconds(seconds), stoppingToken).ConfigureAwait(false); } catch (OperationCanceledException) { break; }
                await NextGenSoftware.OASIS.API.Core.Services.Hosting.IdleSleep.WaitUntilAwakeAsync(stoppingToken);
                try { await RefreshOverridesAsync(stoppingToken).ConfigureAwait(false); }
                catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested) { break; }
                await _service.FlushAsync(_flushToken).ConfigureAwait(false);
                await PurgeExpiredAsync(stoppingToken).ConfigureAwait(false);
            }
        }

        public override async Task StopAsync(CancellationToken cancellationToken)
        {
            // ExecuteAsync may never enter when shutdown cancels its scheduled start.
            // Wait for the periodic reader before taking ownership of the final drain.
            var stopping = base.StopAsync(cancellationToken);
            // Base installs its stop-wait callback synchronously. Register the
            // I/O budget afterwards so documented LIFO cancellation runs it before
            // that wait can finish and dispose our registration.
            using var shutdownBudget = cancellationToken.Register(
                static state => ((CancellationTokenSource)state).Cancel(), _flushCancellation);
            await stopping.ConfigureAwait(false);
            await _service.FlushAsync(cancellationToken).ConfigureAwait(false);
        }

        public override void Dispose()
        {
            _flushCancellation.Cancel();
            base.Dispose();
            _flushCancellation.Dispose();
        }
    }
}
