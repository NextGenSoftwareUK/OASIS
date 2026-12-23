using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using NextGenSoftware.OASIS.API.Core.Queries;
using NextGenSoftware.OASIS.API.ONODE.WebAPI.Services.Subscription.Ledger;

namespace NextGenSoftware.OASIS.API.ONODE.WebAPI.Services.Subscription.Leases
{
    public sealed record BlockLease(BlockLeaseDecision Decision, long Sequence, int Size, DateTime ExpiresAtUtc);

    /// <summary>The stored half of billing block leases: taking a block on the account's month bucket and settling it in one unit of
    /// work. Not wired into request authorization yet.</summary>
    public sealed class BlockLeaseLedger
    {
        // The same operation id can only be in two blocks that were open at about the same time.
        private static readonly TimeSpan DuplicateWindow = TimeSpan.FromHours(1);
        private readonly LedgerStore _store;
        private readonly TimeProvider _time;

        public BlockLeaseLedger(LedgerStore store, TimeProvider time)
        {
            _store = store ?? throw new ArgumentNullException(nameof(store));
            _time = time ?? throw new ArgumentNullException(nameof(time));
        }

        public static string BucketId(string userId, DateTime atUtc) => userId + ":month:" + Month(atUtc);
        private static string Month(DateTime atUtc) => atUtc.ToString("yyyy-MM", CultureInfo.InvariantCulture);
        private static string DayOf(DateTime atUtc) => atUtc.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);

        /// <summary>Takes (or renews) this node's block. The node must have settled its previous block first.</summary>
        public Task<BlockLease> AcquireAsync(string userId, string nodeId, long monthlyLimit, long dailyLimit, CancellationToken token)
            => _store.RunAsync(async (session, ct) =>
            {
                var now = _time.GetUtcNow().UtcDateTime;
                var day = DayOf(now);
                var id = BucketId(userId, now);
                var bucket = await session.GetOrCreateAsync(LedgerKinds.UsageBuckets, id,
                    () => new SubscriptionUsageBucket { Id = id, UserId = userId, PeriodType = "month", Period = Month(now) }, ct);
                var leases = bucket.Leases ?? new SortedDictionary<string, UsageBlockLease>(StringComparer.Ordinal);
                var gone = leases.Where(x => x.Key == nodeId || BlockLeaseRules.MayReclaim(x.Value.ExpiresAtUtc, now)).Select(x => x.Key).ToList();
                foreach (var key in gone) leases.Remove(key);

                long monthHeld = leases.Values.Sum(x => (long)x.Size);
                long dayHeld = leases.Values.Where(x => x.Day == day).Sum(x => (long)x.Size);
                long daySettled = bucket.Days != null && bucket.Days.TryGetValue(day, out var counters) ? counters.Requests : 0;
                var month = BlockLeaseRules.Grant(monthlyLimit, bucket.Requests, monthHeld, now);
                var daily = BlockLeaseRules.Grant(dailyLimit, daySettled, dayHeld, now);
                var grant = Tighter(month, daily);
                if (grant.Decision != BlockLeaseDecision.Grant)
                {
                    if (gone.Count > 0)
                    {
                        bucket.Leases = leases.Count == 0 ? null : leases;
                        session.Replace(LedgerKinds.UsageBuckets, bucket);
                    }
                    return new BlockLease(grant.Decision, 0, 0, grant.ExpiresAtUtc);
                }
                var lease = new UsageBlockLease { Sequence = ++bucket.LeaseSequence, Size = grant.Size, Day = day, ExpiresAtUtc = grant.ExpiresAtUtc };
                leases[nodeId] = lease;
                bucket.Leases = leases;
                bucket.UpdatedAtUtc = now;
                session.Replace(LedgerKinds.UsageBuckets, bucket);
                return new BlockLease(BlockLeaseDecision.Grant, lease.Sequence, lease.Size, lease.ExpiresAtUtc);
            }, token);

        /// <summary>Counts a block's operations and releases it. Returns how many were counted; a retry returns the same number,
        /// and a block that was already reclaimed counts nothing.</summary>
        public Task<int> SettleAsync(string userId, string nodeId, long sequence, DateTime leasedAtUtc,
            IReadOnlyList<BlockLeaseOperation> operations, CancellationToken token)
            => _store.RunAsync(async (session, ct) =>
            {
                var now = _time.GetUtcNow().UtcDateTime;
                var period = Month(leasedAtUtc);
                var settlementId = userId + ":" + period + ":" + nodeId + ":" + sequence.ToString(CultureInfo.InvariantCulture);
                var stored = await session.GetAsync(LedgerKinds.UsageBlockSettlements, settlementId, ct);
                if (stored != null) return stored.Operations.Count;

                var bucket = await session.GetAsync(LedgerKinds.UsageBuckets, BucketId(userId, leasedAtUtc), ct);
                if (bucket?.Leases == null || !bucket.Leases.TryGetValue(nodeId, out var lease) || lease.Sequence != sequence) return 0;
                if (operations.Count > lease.Size) throw new ArgumentException("A block cannot settle more operations than it leased.", nameof(operations));

                var since = LedgerFields.Ticks(now - DuplicateWindow);
                var userKey = LedgerFields.Key("UserId");
                var periodKey = LedgerFields.Key("Period");
                var settledKey = LedgerFields.Key("SettledAtUtc");
                var recent = await session.FindAsync(LedgerKinds.UsageBlockSettlements, row =>
                    CosmicQueryMetadata.Value<string>(row, userKey) == userId &&
                    CosmicQueryMetadata.Value<string>(row, periodKey) == period &&
                    CosmicQueryMetadata.Value<long>(row, settledKey) >= since, track: false, token: ct);
                var counted = BlockLeaseRules.NotYetSettled(operations, x => x.OperationId,
                    recent.SelectMany(x => x.Operations).Select(x => x.OperationId).ToHashSet(StringComparer.Ordinal));

                bucket.Requests += counted.Count;
                bucket.Days ??= new SortedDictionary<string, SubscriptionUsageDay>(StringComparer.Ordinal);
                if (!bucket.Days.TryGetValue(lease.Day, out var day)) bucket.Days[lease.Day] = day = new SubscriptionUsageDay();
                day.Requests += counted.Count;
                day.UpdatedAtUtc = bucket.UpdatedAtUtc = now;
                bucket.Leases.Remove(nodeId);
                if (bucket.Leases.Count == 0) bucket.Leases = null;
                session.Replace(LedgerKinds.UsageBuckets, bucket);
                session.Insert(LedgerKinds.UsageBlockSettlements, new UsageBlockSettlement { Id = settlementId, UserId = userId,
                    Period = period, NodeId = nodeId, Sequence = sequence, SettledAtUtc = now, Operations = counted.ToList() });
                return counted.Count;
            }, token);

        // Refusal beats recall (recalling cannot free settled allowance), recall beats a grant, then the smaller block wins.
        private static BlockLeaseGrant Tighter(BlockLeaseGrant month, BlockLeaseGrant day)
        {
            if (month.Decision == BlockLeaseDecision.Refuse || day.Decision == BlockLeaseDecision.Refuse)
                return month.Decision == BlockLeaseDecision.Refuse ? month : day;
            if (month.Decision == BlockLeaseDecision.Recall || day.Decision == BlockLeaseDecision.Recall)
                return month.Decision == BlockLeaseDecision.Recall ? month : day;
            return new BlockLeaseGrant(BlockLeaseDecision.Grant, Math.Min(month.Size, day.Size),
                month.ExpiresAtUtc < day.ExpiresAtUtc ? month.ExpiresAtUtc : day.ExpiresAtUtc);
        }
    }
}
