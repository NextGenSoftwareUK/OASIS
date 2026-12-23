using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using NextGenSoftware.OASIS.API.Core.Services.Subscriptions;

namespace NextGenSoftware.OASIS.API.ONODE.WebAPI.Services.Subscription.Leases
{
    /// <summary>Serves plain counted requests from block leases and hands everything else to the per-operation ledger. Used only
    /// when billing block leases are switched on in the DNA.</summary>
    public sealed class BlockLeaseUsageRepository : ISubscriptionUsageRepository
    {
        private static readonly TimeSpan Remembered = TimeSpan.FromMinutes(30);
        private readonly ISubscriptionUsageRepository _inner;
        private readonly BlockLeaseNode _node;
        private readonly TimeProvider _time;
        // Start and settle of a counted request arrive after authorization, possibly after its block was settled.
        private readonly ConcurrentDictionary<string, SubscriptionUsageEvent> _counted = new(StringComparer.Ordinal);
        private readonly ConcurrentQueue<(DateTime At, string OperationId)> _order = new();

        public BlockLeaseUsageRepository(ISubscriptionUsageRepository inner, BlockLeaseNode node, TimeProvider time)
        {
            _inner = inner ?? throw new ArgumentNullException(nameof(inner));
            _node = node ?? throw new ArgumentNullException(nameof(node));
            _time = time ?? throw new ArgumentNullException(nameof(time));
        }

        public async Task<(SubscriptionUsageEvent Event, SubscriptionUsageAggregate Aggregate)> AuthorizeAsync(
            SubscriptionUsageEvent usageEvent, int karma, CancellationToken cancellationToken)
        {
            if (!BlockLeaseNode.IsLeasable(usageEvent)) return await _inner.AuthorizeAsync(usageEvent, karma, cancellationToken);
            if (_counted.TryGetValue(usageEvent.OperationId, out var earlier))
            {
                if (earlier.UserId != usageEvent.UserId || earlier.RequestFingerprint != usageEvent.RequestFingerprint
                    || earlier.ConsumingService != usageEvent.ConsumingService)
                    throw new SubscriptionUsageConflictException("The operation id was already used for a different authorization payload.");
                earlier.AlreadyAuthorized = true;
                return (earlier, await _inner.GetAggregateAsync(usageEvent.UserId, cancellationToken));
            }
            var aggregate = await _node.AdmitAsync(usageEvent, karma, cancellationToken);
            if (aggregate == null) return await _inner.AuthorizeAsync(usageEvent, karma, cancellationToken);
            usageEvent.Status = "authorized";
            usageEvent.Karma = karma;
            Remember(usageEvent);
            return (usageEvent, aggregate);
        }

        public Task<UsageStartResult> StartAsync(UsageStartRequest request, CancellationToken cancellationToken)
        {
            if (!_counted.TryGetValue(request.OperationId, out var operation)) return _inner.StartAsync(request, cancellationToken);
            if (operation.UserId != request.UserId || operation.ConsumingService != request.ConsumingService)
                throw new SubscriptionUsageConflictException("The operation belongs to another avatar or service.");
            var already = operation.Status != "authorized";
            operation.Status = "executing";
            return Task.FromResult(new UsageStartResult { Started = true, AlreadyStarted = already, OperationId = operation.OperationId, Status = operation.Status });
        }

        public async Task<(SubscriptionUsageEvent Event, SubscriptionUsageAggregate Aggregate, bool AlreadySettled)> SettleAsync(
            string userId, UsageSettlementRequest request, CancellationToken cancellationToken)
        {
            if (!_counted.TryGetValue(request.OperationId, out var operation)) return await _inner.SettleAsync(userId, request, cancellationToken);
            if (operation.UserId != userId) throw new SubscriptionUsageConflictException("The operation belongs to another avatar or service.");
            var already = operation.Status == "settled";
            if (!already)
            {
                await _node.CompleteAsync(userId, request.OperationId, request.Outcome, cancellationToken);
                operation.Status = "settled";
                operation.Outcome = request.Outcome;
                operation.SettledAtUtc = _time.GetUtcNow().UtcDateTime;
            }
            return (operation, await _inner.GetAggregateAsync(userId, cancellationToken), already);
        }

        private void Remember(SubscriptionUsageEvent operation)
        {
            var now = _time.GetUtcNow().UtcDateTime;
            _counted[operation.OperationId] = operation;
            _order.Enqueue((now, operation.OperationId));
            while (_order.TryPeek(out var oldest) && now - oldest.At > Remembered && _order.TryDequeue(out var gone))
                _counted.TryRemove(gone.OperationId, out _);
        }

        public Task<SubscriptionUsageAggregate> GetAggregateAsync(string userId, CancellationToken cancellationToken)
            => _inner.GetAggregateAsync(userId, cancellationToken);
        public Task<SubscriptionUsageAggregate> GetAggregateForPeriodAsync(string userId, DateTime period, CancellationToken cancellationToken)
            => _inner.GetAggregateForPeriodAsync(userId, period, cancellationToken);
        public Task<IReadOnlyList<SubscriptionUsageEvent>> GetEventsAsync(string userId, int limit, CancellationToken cancellationToken)
            => _inner.GetEventsAsync(userId, limit, cancellationToken);
        public Task<IReadOnlyList<SubscriptionUsageAuditEntry>> GetAuditAsync(string userId, string beforeId, int limit, CancellationToken cancellationToken)
            => _inner.GetAuditAsync(userId, beforeId, limit, cancellationToken);
        public Task<SubscriptionUsageAuditEntry> CorrectAsync(string actor, UsageCorrectionRequest correction, CancellationToken cancellationToken)
            => _inner.CorrectAsync(actor, correction, cancellationToken);
        public Task<UsageMigrationInventory> GetMigrationInventoryAsync(CancellationToken cancellationToken)
            => _inner.GetMigrationInventoryAsync(cancellationToken);
        public Task<string> ImportOpeningBalanceAsync(string actor, UsageOpeningBalanceManifest manifest, CancellationToken cancellationToken)
            => _inner.ImportOpeningBalanceAsync(actor, manifest, cancellationToken);
        public Task<int> ExpireAsync(DateTime now, int batchSize, CancellationToken cancellationToken)
            => _inner.ExpireAsync(now, batchSize, cancellationToken);
    }
}
