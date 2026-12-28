using System;
using System.Collections.Generic;
using System.Linq;

namespace NextGenSoftware.OASIS.API.ONODE.WebAPI.Services.Subscription.Leases
{
    /// <summary>What a node may do when it asks for a block against one account.</summary>
    public enum BlockLeaseDecision { Grant, Recall, Refuse, PerOperation }

    public sealed record BlockLeaseGrant(BlockLeaseDecision Decision, int Size, DateTime ExpiresAtUtc);

    /// <summary>Sizing, lifetime, clock and retry rules of billing block leases
    /// (Docs/WIP/Subscriptions/BILLING_BLOCK_LEASE_PORT.md). Every time passed in is database time.</summary>
    public static class BlockLeaseRules
    {
        public const int FullBlock = 100;
        public static readonly TimeSpan FullLife = TimeSpan.FromMinutes(15);
        public static readonly TimeSpan NearLimitLife = TimeSpan.FromMinutes(1);
        public static readonly TimeSpan ClockMargin = TimeSpan.FromSeconds(30);

        /// <param name="limit">The tightest limit, as a number of requests.</param>
        /// <param name="settled">Requests already settled against it.</param>
        /// <param name="held">Requests out on unexpired leases of any node.</param>
        public static BlockLeaseGrant Grant(long limit, long settled, long held, DateTime databaseNowUtc, int fullBlock = FullBlock)
        {
            if (fullBlock < 1) throw new ArgumentOutOfRangeException(nameof(fullBlock));
            if (limit < 0 || settled < 0 || held < 0) throw new ArgumentOutOfRangeException(nameof(limit), "Counts cannot be negative.");
            var remaining = limit - settled - held;
            // Allowance that is only held may come back, so the holders are recalled before anyone is refused.
            if (remaining <= 0)
                return new BlockLeaseGrant(held > 0 && limit > settled ? BlockLeaseDecision.Recall : BlockLeaseDecision.Refuse, 0, databaseNowUtc);
            var nearLimit = remaining < 4L * fullBlock;
            var size = nearLimit ? (int)Math.Max(1, remaining / 4) : fullBlock;
            var expires = databaseNowUtc + (nearLimit ? NearLimitLife : FullLife);
            // Day and month counters are settled where they were leased, so a lease never crosses midnight.
            var midnight = databaseNowUtc.Date.AddDays(1);
            // A block that may not serve at all is not taken: the last moments of a day are counted per operation.
            if (midnight - databaseNowUtc <= ClockMargin) return new BlockLeaseGrant(BlockLeaseDecision.PerOperation, 0, databaseNowUtc);
            return new BlockLeaseGrant(BlockLeaseDecision.Grant, size, expires < midnight ? expires : midnight);
        }

        /// <summary>Changes only when something a lease depends on changes: a recall, the plan, the status, the limits or closure.</summary>
        public static string Fence(SubscriptionRecord record) => string.Join("|", record.LeaseVersion, record.PlanId, record.Status,
            record.CurrentPeriodEnd?.Ticks, record.SandboxExpiresAtUtc?.Ticks, record.AccountClosureOperationId,
            record.AccountClosureStartedAtUtc?.Ticks, record.OveragePaymentBlocked, record.PayAsYouGoEnabled);

        /// <summary>The holding node stops serving from a lease this long before it expires.</summary>
        public static bool MayServe(DateTime expiresAtUtc, DateTime databaseNowUtc) => databaseNowUtc < expiresAtUtc - ClockMargin;

        /// <summary>Another node returns the held amount only this long after it expires.</summary>
        public static bool MayReclaim(DateTime expiresAtUtc, DateTime databaseNowUtc) => databaseNowUtc >= expiresAtUtc + ClockMargin;

        /// <summary>The operations of a block that still count: an id already settled in the period, or repeated in the block,
        /// counts once.</summary>
        public static IReadOnlyList<T> NotYetSettled<T>(IEnumerable<T> block, Func<T, string> operationId, IReadOnlySet<string> alreadySettled)
        {
            var seen = new HashSet<string>(StringComparer.Ordinal);
            return block.Where(operation => !alreadySettled.Contains(operationId(operation)) && seen.Add(operationId(operation))).ToArray();
        }
    }
}
