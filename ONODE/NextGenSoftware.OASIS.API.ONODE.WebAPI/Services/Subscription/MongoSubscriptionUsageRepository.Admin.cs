using System;
using System.Collections.Generic;
using System.Linq;
using System.Linq.Expressions;
using System.Threading;
using System.Threading.Tasks;
using NextGenSoftware.OASIS.API.Core.Holons;
using NextGenSoftware.OASIS.API.Core.Queries;
using NextGenSoftware.OASIS.API.ONODE.WebAPI.Services.Subscription.Ledger;

namespace NextGenSoftware.OASIS.API.ONODE.WebAPI.Services.Subscription
{
    public sealed partial class MongoSubscriptionUsageRepository
    {
        public Task<SubscriptionAdminPage<SubscriptionRecord>> GetAdminSubscriptionsAsync(string cursor, int limit, CancellationToken ct)
        {
            int take = Math.Clamp(limit, 1, 200);
            return ReadAsync(async (session, token) =>
            {
                // Subscriptions are paged by ascending avatar id: stream them in that total order and start after the cursor.
                var items = new List<SubscriptionRecord>();
                await foreach (var row in session.StreamAsync(LedgerKinds.Subscriptions, null,
                    q => q.OrderBy(x => CosmicQueryMetadata.Value<string>(x, LedgerKeys.UserId)), 500, token))
                {
                    if (!string.IsNullOrWhiteSpace(cursor) && string.CompareOrdinal(row.UserId, cursor) <= 0) continue;
                    items.Add(row);
                    if (items.Count > take) break;
                }
                return Page(items, take, x => x.UserId);
            }, ct);
        }

        public Task<SubscriptionAdminPage<OrderRecord>> GetAdminInvoicesAsync(DateTime? before, int limit, CancellationToken ct, string beforeId = null)
        {
            int take = Math.Clamp(limit, 1, 200);
            return ReadAsync(async (session, token) =>
            {
                var items = await DescendingPageAsync(session, LedgerKinds.Orders, before, beforeId, take + 1,
                    ticks => row => CosmicQueryMetadata.Value<long>(row, LedgerKeys.CreatedAt) < ticks,
                    ticks => row => CosmicQueryMetadata.Value<long>(row, LedgerKeys.CreatedAt) == ticks,
                    (q, count) => q.OrderByDescending(row => CosmicQueryMetadata.Value<long>(row, LedgerKeys.CreatedAt))
                        .ThenByDescending(row => CosmicQueryMetadata.Value<string>(row, LedgerKeys.Id)).Take(count),
                    x => x.Id, token);
                return Page(items, take, x => x.CreatedAt.ToUniversalTime().ToString("O"), x => x.Id);
            }, ct);
        }

        public Task<SubscriptionAdminPage<SubscriptionUsageEvent>> GetAdminEventsAsync(DateTime? before, int limit, CancellationToken ct, string beforeId = null)
        {
            int take = Math.Clamp(limit, 1, 200);
            return ReadAsync(async (session, token) =>
            {
                var items = await DescendingPageAsync(session, LedgerKinds.UsageEvents, before, beforeId, take + 1,
                    ticks => row => CosmicQueryMetadata.Value<long>(row, LedgerKeys.AuthorizedAtUtc) < ticks,
                    ticks => row => CosmicQueryMetadata.Value<long>(row, LedgerKeys.AuthorizedAtUtc) == ticks,
                    (q, count) => q.OrderByDescending(row => CosmicQueryMetadata.Value<long>(row, LedgerKeys.AuthorizedAtUtc))
                        .ThenByDescending(row => CosmicQueryMetadata.Value<string>(row, LedgerKeys.OperationId)).Take(count),
                    x => x.OperationId, token);
                return Page(items, take, x => x.AuthorizedAtUtc.ToUniversalTime().ToString("O"), x => x.OperationId);
            }, ct);
        }

        public Task<SubscriptionAdminPage<SubscriptionUsageAuditEntry>> GetAdminAuditAsync(DateTime? before, int limit, CancellationToken ct, string beforeId = null)
        {
            int take = Math.Clamp(limit, 1, 200);
            return ReadAsync(async (session, token) =>
            {
                var items = await DescendingPageAsync(session, LedgerKinds.UsageAudit, before, beforeId, take + 1,
                    ticks => row => CosmicQueryMetadata.Value<long>(row, LedgerKeys.OccurredAtUtc) < ticks,
                    ticks => row => CosmicQueryMetadata.Value<long>(row, LedgerKeys.OccurredAtUtc) == ticks,
                    (q, count) => q.OrderByDescending(row => CosmicQueryMetadata.Value<long>(row, LedgerKeys.OccurredAtUtc))
                        .ThenByDescending(row => CosmicQueryMetadata.Value<string>(row, LedgerKeys.Id)).Take(count),
                    x => x.Id, token);
                return Page(items, take, x => x.OccurredAtUtc.ToUniversalTime().ToString("O"), x => x.Id);
            }, ct);
        }

        public Task<SubscriptionAdminSnapshot> GetAdminAnalyticsAsync(DateTime fromUtc, DateTime toUtc, CancellationToken ct)
        {
            if (fromUtc.Kind != DateTimeKind.Utc || toUtc.Kind != DateTimeKind.Utc || fromUtc >= toUtc || toUtc - fromUtc > TimeSpan.FromDays(366))
                throw new ArgumentException("A UTC analytics range of at most 366 days is required.");
            long fromTicks = LedgerFields.Ticks(fromUtc), toTicks = LedgerFields.Ticks(toUtc);

            // Fold in memory one page at a time (exact decimals) instead of holding every source document.
            return ReadAsync(async (session, token) =>
            {
                var events = new Dictionary<(string Provider, string Model, string Status), (long Count, long Failed, long Units, decimal Cost)>();
                await foreach (var x in session.StreamAsync(LedgerKinds.UsageEvents,
                    row => CosmicQueryMetadata.Value<long>(row, LedgerKeys.AuthorizedAtUtc) >= fromTicks && CosmicQueryMetadata.Value<long>(row, LedgerKeys.AuthorizedAtUtc) < toTicks,
                    q => q.OrderBy(row => CosmicQueryMetadata.Value<long>(row, LedgerKeys.AuthorizedAtUtc)).ThenBy(row => CosmicQueryMetadata.Value<string>(row, LedgerKeys.OperationId)), 500, token))
                {
                    var key = (x.Provider ?? "unknown", x.Model ?? "unknown", x.Status ?? "unknown");
                    var sum = events.GetValueOrDefault(key);
                    bool failed = x.Status is "failed" or "expired" || x.Outcome == "failed";
                    events[key] = (sum.Count + 1, sum.Failed + (failed ? 1 : 0), checked(sum.Units + x.Units), checked(sum.Cost + x.SettledCostUsd));
                }
                var revenueByCurrency = new Dictionary<string, decimal>(StringComparer.Ordinal);
                await foreach (var order in session.StreamAsync(LedgerKinds.Orders,
                    row => CosmicQueryMetadata.Value<long>(row, LedgerKeys.CreatedAt) >= fromTicks && CosmicQueryMetadata.Value<long>(row, LedgerKeys.CreatedAt) < toTicks,
                    q => q.OrderBy(row => CosmicQueryMetadata.Value<long>(row, LedgerKeys.CreatedAt)).ThenBy(row => CosmicQueryMetadata.Value<string>(row, LedgerKeys.Id)), 500, token))
                {
                    if (order.Status != "paid") continue;
                    var currency = (order.Currency ?? "USD").ToUpperInvariant();
                    revenueByCurrency[currency] = revenueByCurrency.GetValueOrDefault(currency) + order.Amount;
                }
                var subscriptions = new Dictionary<(string Plan, string Status), long>();
                await foreach (var subscription in session.StreamAsync(LedgerKinds.Subscriptions, null,
                    q => q.OrderBy(row => CosmicQueryMetadata.Value<string>(row, LedgerKeys.UserId)), 500, token))
                {
                    var key = (subscription.PlanId ?? "unknown", subscription.Status ?? "unknown");
                    subscriptions[key] = subscriptions.GetValueOrDefault(key) + 1;
                }
                return new SubscriptionAdminSnapshot
                {
                    FromUtc = fromUtc, ToUtc = toUtc,
                    Customers = subscriptions.Values.Sum(),
                    ActiveSubscriptions = subscriptions.Where(x => x.Key.Status is "active" or "trialing" or "free").Sum(x => x.Value),
                    UsageOperations = events.Values.Sum(x => x.Count),
                    FailedOperations = events.Values.Sum(x => x.Failed),
                    SettledUnits = events.Values.Sum(x => x.Units),
                    UsageCostUsd = events.Values.Sum(x => x.Cost),
                    RevenueUsd = revenueByCurrency.GetValueOrDefault("USD"),
                    RevenueByCurrency = revenueByCurrency,
                    SubscriptionsByPlan = subscriptions.GroupBy(x => x.Key.Plan).ToDictionary(g => g.Key, g => g.Sum(x => x.Value)),
                    OperationsByProvider = events.GroupBy(x => x.Key.Provider).ToDictionary(g => g.Key, g => g.Sum(x => x.Value.Count)),
                    OperationsByModel = events.GroupBy(x => x.Key.Model).ToDictionary(g => g.Key, g => g.Sum(x => x.Value.Count)),
                    OperationsByStatus = events.GroupBy(x => x.Key.Status).ToDictionary(g => g.Key, g => g.Sum(x => x.Value.Count))
                };
            }, ct);
        }

        /// <summary>
        /// Up to <paramref name="count"/> rows, newest first with the id as tie-break, strictly after the continuation
        /// (timestamp, id): rows with the same instant as the cursor are read as one small group and ordered by id in memory.
        /// </summary>
        private static async Task<List<T>> DescendingPageAsync<T>(LedgerSession session, LedgerKind<T> kind, DateTime? before, string beforeId, int count,
            Func<long, Expression<Func<Holon, bool>>> older, Func<long, Expression<Func<Holon, bool>>> sameInstant,
            Func<IQueryable<Holon>, int, IQueryable<Holon>> order, Func<T, string> id, CancellationToken token) where T : class
        {
            if (beforeId != null && (!before.HasValue || string.IsNullOrWhiteSpace(beforeId)))
                throw new ArgumentException("A continuation ID requires a timestamp and a nonempty ID.");
            if (!before.HasValue)
                return await session.FindAsync(kind, null, q => order(q, count), count, track: false, token: token);
            long ticks = LedgerFields.Ticks(before.Value);
            var rows = new List<T>();
            if (beforeId != null)
            {
                var ties = await session.FindAsync(kind, sameInstant(ticks), null, LedgerSession.DefaultMaximumRows, false, token);
                rows.AddRange(ties.Where(x => string.CompareOrdinal(id(x), beforeId) < 0).OrderByDescending(id, StringComparer.Ordinal));
            }
            if (rows.Count < count)
            {
                int remaining = count - rows.Count;
                rows.AddRange(await session.FindAsync(kind, older(ticks), q => order(q, remaining), remaining, false, token));
            }
            return rows.Take(count).ToList();
        }

        private static SubscriptionAdminPage<T> Page<T>(List<T> items, int take, Func<T, string> cursor, Func<T, string> id = null)
        {
            bool more = items.Count > take;
            if (more) items.RemoveAt(items.Count - 1);
            return new SubscriptionAdminPage<T> { Items = items, Limit = take, NextCursor = more ? cursor(items[^1]) : null, NextId = more && id != null ? id(items[^1]) : null };
        }
    }
}
