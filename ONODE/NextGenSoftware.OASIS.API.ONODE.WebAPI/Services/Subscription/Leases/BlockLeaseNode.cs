using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;

namespace NextGenSoftware.OASIS.API.ONODE.WebAPI.Services.Subscription.Leases
{
    /// <summary>This process's live blocks: requests are counted in memory and only the fence is read per request.</summary>
    public sealed class BlockLeaseNode
    {
        public static readonly TimeSpan RecallTimeout = TimeSpan.FromSeconds(2);
        private static readonly TimeSpan RecallPoll = TimeSpan.FromMilliseconds(100);

        private sealed class Block
        {
            public BlockLease Lease;
            public long AnchorTimestamp;
            public string Fence;
            public long LastUsedTimestamp;
            public SubscriptionUsagePolicy Policy;
            public readonly Dictionary<string, BlockLeaseOperation> Operations = new(StringComparer.Ordinal);
        }

        private sealed class Account
        {
            public readonly SemaphoreSlim Gate = new(1, 1);
            public Block Block;
        }

        private readonly BlockLeaseLedger _ledger;
        private readonly ISubscriptionUsagePolicyProvider _policies;
        private readonly TimeProvider _monotonic;
        private readonly ConcurrentDictionary<string, Account> _accounts = new(StringComparer.Ordinal);

        public static readonly TimeSpan DefaultIdleSettle = TimeSpan.FromSeconds(10);
        private readonly int _blockSize;
        private readonly TimeSpan _idleSettle;

        public string NodeId { get; }

        public BlockLeaseNode(BlockLeaseLedger ledger, ISubscriptionUsagePolicyProvider policies, TimeProvider monotonic, string nodeId = null,
            int blockSize = BlockLeaseRules.FullBlock, TimeSpan? idleSettle = null)
        {
            _blockSize = blockSize > 0 ? blockSize : throw new ArgumentOutOfRangeException(nameof(blockSize));
            _idleSettle = idleSettle ?? DefaultIdleSettle;
            _ledger = ledger ?? throw new ArgumentNullException(nameof(ledger));
            _policies = policies ?? throw new ArgumentNullException(nameof(policies));
            _monotonic = monotonic ?? throw new ArgumentNullException(nameof(monotonic));
            NodeId = nodeId ?? Guid.NewGuid().ToString("N");
        }

        /// <summary>Operations counted here and not yet settled: what a crash now would give away.</summary>
        public int Unsettled => _accounts.Values.Sum(x => x.Block?.Operations.Count ?? 0);

        /// <summary>Only requests whose single meter is the count may use a block: money, grants and app charges never do.
        /// Whether the route is read-only is decided by the caller.</summary>
        public static bool IsLeasable(SubscriptionUsageEvent usage)
            => usage.MeterCategory == "api.request" && usage.ReservedCostUsd == 0 && usage.ReservedOverageUsd == 0 && usage.RequestedUnits <= 1
                && usage.GrantId == null && usage.AppId == null && usage.PooledAppId == null;

        /// <summary>Counts one request. Returns null when the per-operation path must decide (not leasable, paid overage consent,
        /// or the last moments of a day). Throws <see cref="SubscriptionUsageLimitException"/> when refused.</summary>
        public async Task<SubscriptionUsageAggregate> AdmitAsync(SubscriptionUsageEvent usage, int karma, CancellationToken token)
        {
            if (!IsLeasable(usage)) return null;
            var account = _accounts.GetOrAdd(usage.UserId, _ => new Account());
            await account.Gate.WaitAsync(token);
            try
            {
                var record = await _ledger.ReadAccountAsync(usage.UserId, token)
                    ?? throw new SubscriptionUsageLimitException("SUBSCRIPTION_REQUIRED", "A valid OASIS subscription is required.", 402);
                var block = account.Block;
                if (block != null && (BlockLeaseRules.Fence(record) != block.Fence || !MayServe(block)
                        || (block.Operations.Count >= block.Lease.Size && !block.Operations.ContainsKey(usage.OperationId))))
                {
                    await SettleAsync(usage.UserId, account, token);
                    block = null;
                }
                if (PaidOveragePricing.HasConsent(record))
                {
                    await SettleAsync(usage.UserId, account, token);
                    return null;
                }
                block ??= account.Block = await AcquireAsync(usage.UserId, karma, record, token);
                if (block == null) return null;
                if (block.Operations.TryGetValue(usage.OperationId, out var earlier))
                {
                    if (earlier.RequestFingerprint != usage.RequestFingerprint || earlier.ConsumingService != usage.ConsumingService)
                        throw new SubscriptionUsageConflictException("The operation id was already used for a different authorization payload.");
                }
                else block.Operations.Add(usage.OperationId, new BlockLeaseOperation(usage.OperationId, Now(block), usage.Endpoint,
                    usage.ConsumingService, "authorized", usage.RequestFingerprint));
                block.LastUsedTimestamp = _monotonic.GetTimestamp();
                return new SubscriptionUsageAggregate
                {
                    UserId = usage.UserId, Month = Now(block).ToString("yyyy-MM"), Day = Now(block).ToString("yyyy-MM-dd"),
                    MonthlyRequests = block.Lease.SettledMonth + block.Operations.Count,
                    DailyCalls = block.Lease.SettledDay + block.Operations.Count, UpdatedAtUtc = Now(block)
                };
            }
            finally { account.Gate.Release(); }
        }

        /// <summary>Records how a counted request ended; false when it is not in a live block.</summary>
        public async Task<bool> CompleteAsync(string userId, string operationId, string outcome, CancellationToken token)
        {
            if (!_accounts.TryGetValue(userId, out var account)) return false;
            await account.Gate.WaitAsync(token);
            try
            {
                if (account.Block == null || !account.Block.Operations.TryGetValue(operationId, out var operation)) return false;
                account.Block.Operations[operationId] = operation with { Outcome = outcome };
                return true;
            }
            finally { account.Gate.Release(); }
        }

        /// <summary>Settles blocks that are recalled, near expiry or idle. The fences of all held accounts are one read.</summary>
        public async Task SweepAsync(CancellationToken token)
        {
            var held = _accounts.Where(x => x.Value.Block != null).Select(x => x.Key).ToList();
            if (held.Count == 0) return;
            var fences = await _ledger.ReadFencesAsync(held, token);
            foreach (var userId in held)
            {
                var account = _accounts[userId];
                await account.Gate.WaitAsync(token);
                try
                {
                    var block = account.Block;
                    if (block != null && (!fences.TryGetValue(userId, out var fence) || fence != block.Fence || !MayServe(block)
                            || _monotonic.GetElapsedTime(block.LastUsedTimestamp) >= _idleSettle))
                        await SettleAsync(userId, account, token);
                }
                finally { account.Gate.Release(); }
            }
        }

        /// <summary>Settles everything (graceful shutdown). Returns how many counted operations could not be settled, and why.</summary>
        public async Task<(int Unsettled, Exception Failure)> SettleAllAsync(CancellationToken token)
        {
            var all = Task.WhenAll(_accounts.ToArray().Select(async pair =>
            {
                await pair.Value.Gate.WaitAsync(token);
                try { await SettleAsync(pair.Key, pair.Value, token); }
                finally { pair.Value.Gate.Release(); }
            }));
            try { await all; }
            catch (Exception) { return (Unsettled, (Exception)all.Exception ?? new OperationCanceledException(token)); }
            return (Unsettled, null);
        }

        private async Task<Block> AcquireAsync(string userId, int karma, SubscriptionRecord record, CancellationToken token)
        {
            var started = _monotonic.GetTimestamp();
            var recalled = false;
            while (true)
            {
                // Anchored before the call, so the estimate of database time errs late and the node stops early.
                var anchor = _monotonic.GetTimestamp();
                var nowUtc = _monotonic.GetUtcNow().UtcDateTime;
                if (!record.IsActiveAt(nowUtc))
                    throw new SubscriptionUsageLimitException("INACTIVE_SUBSCRIPTION", "The OASIS subscription is inactive or expired.", 402);
                var policy = SandboxSubscriptionRules.EffectivePolicy(_policies.GetPolicy(record.PlanId, karma), record, nowUtc);
                var lease = await _ledger.AcquireAsync(userId, NodeId,
                    policy.MonthlyRequestLimit < 0 ? long.MaxValue : policy.MonthlyRequestLimit,
                    policy.DailyCallLimit <= 0 ? long.MaxValue : policy.DailyCallLimit, _blockSize, token);
                if (lease.Decision == BlockLeaseDecision.PerOperation) return null;
                if (lease.Decision == BlockLeaseDecision.Grant)
                    return new Block { Lease = lease, AnchorTimestamp = anchor, Fence = BlockLeaseRules.Fence(record), LastUsedTimestamp = anchor, Policy = policy };
                if (lease.Decision == BlockLeaseDecision.Refuse || _monotonic.GetElapsedTime(started) >= RecallTimeout)
                    throw Refusal(policy, lease);
                if (!recalled)
                {
                    await _ledger.RecallAsync(userId, token);
                    record = await _ledger.ReadAccountAsync(userId, token);
                    recalled = true;
                }
                await Task.Delay(RecallPoll, _monotonic, token);
            }
        }

        private static SubscriptionUsageLimitException Refusal(SubscriptionUsagePolicy policy, BlockLease lease)
            => policy.MonthlyRequestLimit >= 0 && lease.SettledMonth >= policy.MonthlyRequestLimit
                ? new SubscriptionUsageLimitException("MONTHLY_REQUEST_LIMIT_EXCEEDED", "The monthly request limit has been reached.")
                : new SubscriptionUsageLimitException("DAILY_CALL_LIMIT_EXCEEDED", "The daily call limit has been reached.");

        // The caller holds the account's gate. A failed settlement keeps the block so it is tried again.
        private async Task SettleAsync(string userId, Account account, CancellationToken token)
        {
            var block = account.Block;
            if (block == null) return;
            await _ledger.SettleAsync(userId, NodeId, block.Lease.Sequence, block.Lease.LeasedAtUtc, block.Operations.Values.ToArray(), token);
            account.Block = null;
        }

        private DateTime Now(Block block) => block.Lease.LeasedAtUtc + _monotonic.GetElapsedTime(block.AnchorTimestamp);
        private bool MayServe(Block block) => BlockLeaseRules.MayServe(block.Lease.ExpiresAtUtc, Now(block));
    }
}
