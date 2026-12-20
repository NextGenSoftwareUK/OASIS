using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using NextGenSoftware.OASIS.API.Core.Queries;
using NextGenSoftware.OASIS.API.ONODE.WebAPI.Services.Subscription.Ledger;

namespace NextGenSoftware.OASIS.API.ONODE.WebAPI.Services.Subscription
{
    public sealed partial class MongoSubscriptionUsageRepository
    {
        /// <summary>Upper bound on pool shards; reads always cover every possible shard so the shard count can be changed safely.</summary>
        public const int MaxPoolShards = 16;
        public const double PoolWarningFraction = 0.8;

        /// <summary>
        /// Number of documents a pooled app's usage is spread across (env OASIS_POOL_SHARDS, 1 to 16, default 1).
        /// Bucket writes are distributed across shards. Admission still writes the app authorization version
        /// in its transaction, so the aggregate limit remains exact across every shard layout.
        /// </summary>
        public static int PoolShardCount
        {
            get
            {
                var raw = Environment.GetEnvironmentVariable("OASIS_POOL_SHARDS");
                return int.TryParse(raw, out var n) ? Math.Clamp(n, 1, MaxPoolShards) : 1;
            }
        }

        /// <summary>Shard 0 is the original "app:{appId}" subject so existing data is unchanged; shards 1+ are "app:{appId}#k".</summary>
        public static string PoolShardSubject(string appId, int shard) => shard == 0 ? PoolSubject(appId) : PoolSubject(appId) + "#" + shard;

        /// <summary>Deterministic by operation id, so reserve, settle and corrections of one operation always hit the same shard.</summary>
        public static string PoolWriteSubject(string appId, string operationId, int shardCount)
        {
            if (shardCount <= 1) return PoolSubject(appId);
            uint h = 2166136261;
            foreach (var c in operationId ?? "") h = unchecked((h ^ c) * 16777619);
            return PoolShardSubject(appId, (int)(h % (uint)shardCount));
        }

        /// <summary>The only destination for a persisted pooled operation's accounting movements.</summary>
        private static string BoundPoolSubject(SubscriptionUsageEvent operation)
        {
            if (operation.PoolShardCountAtAuthorization is not (>= 1 and <= MaxPoolShards))
                throw new SubscriptionUsageConflictException("POOL_SHARD_BINDING_REQUIRED: The original pool shard setting was not recorded. Reconcile this operation from its original authorization evidence before execution or financial mutation; the current node setting cannot establish its original destination.");
            if (operation.AppId != operation.PooledAppId || !AppAccountRules.IsValidAppId(operation.PooledAppId))
                throw new SubscriptionUsageConflictException("POOL_SHARD_BINDING_INVALID: The recorded pool identity does not match the original app.");
            return PoolWriteSubject(operation.PooledAppId, operation.OperationId, operation.PoolShardCountAtAuthorization.Value);
        }

        /// <summary>Sums every shard's month and day buckets in one read.</summary>
        private async Task<SubscriptionUsageAggregate> LoadPoolAggregateAsync(LedgerSession session, string appId, DateTime time, CancellationToken ct)
        {
            var culture = System.Globalization.CultureInfo.InvariantCulture;
            string Id(int shard, string type) => PoolShardSubject(appId, shard) + ":" + type + ":" + time.ToString(type == "month" ? "yyyy-MM" : "yyyy-MM-dd", culture);
            var ids = Enumerable.Range(0, MaxPoolShards).SelectMany(s => new[] { Id(s, "month"), Id(s, "day") }).ToList();
            // Keyed reads see this attempt's own pending bucket writes, exactly like the former snapshot read.
            var buckets = new List<SubscriptionUsageBucket>();
            foreach (var id in ids)
                if (await session.GetAsync(LedgerKinds.UsageBuckets, id, ct) is { } bucket) buckets.Add(bucket);
            var month = buckets.Where(b => b.PeriodType == "month").ToList();
            var day = buckets.Where(b => b.PeriodType == "day").ToList();
            var all = month.Concat(day).ToList();
            return new SubscriptionUsageAggregate {
                Id = PoolSubject(appId) + ":month:" + time.ToString("yyyy-MM", culture), UserId = PoolSubject(appId),
                Month = time.ToString("yyyy-MM", culture), Day = time.ToString("yyyy-MM-dd", culture),
                MonthlyRequests = month.Sum(b => b.Requests), DailyCalls = day.Sum(b => b.Requests), DailyTokens = day.Sum(b => b.SettledUnits),
                ReservedUnits = day.Sum(b => b.ReservedUnits), ReservedCostUsd = month.Sum(b => b.ReservedCostUsd), SettledCostUsd = month.Sum(b => b.SettledCostUsd),
                ReservedOverageUsd = month.Sum(b => b.ReservedOverageUsd), SettledOverageUsd = month.Sum(b => b.SettledOverageUsd),
                ReservedAppRequestOverageUsd = month.Sum(b => b.ReservedAppRequestOverageUsd), SettledAppRequestOverageUsd = month.Sum(b => b.SettledAppRequestOverageUsd),
                UpdatedAtUtc = all.Count == 0 ? time : all.Max(b => b.UpdatedAtUtc)
            };
        }

        /// <summary>
        /// For a pooled app, also admit the request against the app's shared pool (app plan limits, karma 0).
        /// A refusal uses the normal code with an APP_ prefix so a client can tell "you are out" from "the app is out".
        /// Emits an 80% and a 100% threshold metric when this request is the one that crosses it.
        /// No-op for requests without a pooled app, so every other flow is unchanged.
        /// </summary>
        private async Task EnsurePoolAdmissionAsync(LedgerSession session, SubscriptionUsageEvent usageEvent, SubscriptionRecord consumingSubscriber, CancellationToken ct)
        {
            if (usageEvent.PooledAppId == null) return;
            // Every pooled admission must share a write with other admissions and app mutations.
            // Snapshot reads across distinct buckets alone permit write skew and quota overshoot.
            // The transaction driver retries a conflicting writer against a fresh app/pool snapshot.
            var account = await session.GetAsync(LedgerKinds.AppAccounts, usageEvent.PooledAppId, ct)
                ?? throw new SubscriptionUsageLimitException("APP_ACCOUNT_NOT_FOUND", "The app account no longer exists.", 404);
            if (account.Status != "active")
                throw new SubscriptionUsageLimitException("APP_ACCOUNT_INACTIVE", "The app account is not active.", 403);
            if (!AppAccountRules.UsesPool(account))
                throw new SubscriptionUsageLimitException("APP_POOL_NOT_ACTIVE", "The app no longer uses an enabled shared quota.", 409);
            if (usageEvent.AppId != account.AppId || usageEvent.PooledAppPlanId != account.PlanId ||
                usageEvent.AppPlanId != AppAccountRules.PerUserPlan(account))
                throw new SubscriptionUsageLimitException("APP_ACCOUNT_CHANGED", "The app quota configuration changed; refresh the app authorization before reserving usage.", 409);
            account.AuthorizationVersion = checked(account.AuthorizationVersion + 1);
            session.Replace(LedgerKinds.AppAccounts, account);
            var pool = await LoadPoolAggregateAsync(session, usageEvent.PooledAppId, usageEvent.AuthorizedAtUtc, ct);
            var policy = _policyProvider.GetPolicy(usageEvent.PooledAppPlanId, 0);
            bool appPaidRequest = policy.MonthlyRequestLimit >= 0 && pool.MonthlyRequests >= policy.MonthlyRequestLimit &&
                account.Payg?.Enabled == true && _appPayAsYouGoEnabled();
            var admissionPolicy = appPaidRequest ? new SubscriptionUsagePolicy { MonthlyRequestLimit = -1,
                DailyCallLimit = policy.DailyCallLimit, DailyTokenLimit = policy.DailyTokenLimit, MonthlyBudgetUsd = policy.MonthlyBudgetUsd } : policy;
            try
            {
                SubscriptionUsagePolicyEvaluator.EnsureAuthorized(admissionPolicy, pool,
                    usageEvent.MeterCategory == "ai.tokens" ? usageEvent.RequestedUnits : 0, usageEvent.ReservedCostUsd);
            }
            catch (SubscriptionUsageLimitException ex)
            {
                SubscriptionLedgerMetrics.PoolThreshold.Add(1, new KeyValuePair<string, object>("app_id", usageEvent.PooledAppId),
                    new KeyValuePair<string, object>("threshold", "100"), new KeyValuePair<string, object>("limit", "denied"));
                throw new SubscriptionUsageLimitException("APP_" + ex.Code, "The app's shared quota is used up: " + ex.Message, ex.StatusCode);
            }
            if (appPaidRequest)
            {
                var terms = await BindAppChargeAsync(session, account, consumingSubscriber, ct);
                if (checked(pool.ReservedAppRequestOverageUsd + pool.SettledAppRequestOverageUsd + terms.RatePerRequestUsd) > terms.MonthlyCapUsd)
                    throw new SubscriptionUsageLimitException("APP_OVERAGE_SPENDING_CAP_EXCEEDED", "This reservation would exceed the app's agreed USD monthly cap.", 402);
                usageEvent.AppRequestChargeTerms = terms;
                usageEvent.ReservedAppRequestOverageUsd = terms.RatePerRequestUsd;
            }
            EmitThresholdCrossings(usageEvent.PooledAppId, "monthly_requests", pool.MonthlyRequests, policy.MonthlyRequestLimit);
            EmitThresholdCrossings(usageEvent.PooledAppId, "daily_calls", pool.DailyCalls, policy.DailyCallLimit);
        }

        /// <summary>The thresholds (80, 100) that one more request moves the pool across.</summary>
        public static IReadOnlyList<int> ThresholdsCrossed(long before, long limit)
        {
            var crossed = new List<int>();
            if (limit <= 0) return crossed;
            long after = before + 1;
            if ((double)before / limit < PoolWarningFraction && (double)after / limit >= PoolWarningFraction) crossed.Add(80);
            if (before < limit && after >= limit) crossed.Add(100);
            return crossed;
        }

        private static void EmitThresholdCrossings(string appId, string limitName, long before, long limit)
        {
            foreach (var threshold in ThresholdsCrossed(before, limit))
                SubscriptionLedgerMetrics.PoolThreshold.Add(1, new KeyValuePair<string, object>("app_id", appId),
                    new KeyValuePair<string, object>("threshold", threshold.ToString()), new KeyValuePair<string, object>("limit", limitName));
        }

        /// <summary>Administrator view of an app pool: this month's and today's usage against the plan.</summary>
        public Task<AppPoolUsage> GetAppPoolUsageAsync(string appId, CancellationToken cancellationToken = default)
        {
            AppAccountRules.ValidateAppId(appId);
            return ReadAsync(async (session, ct) =>
            {
                var account = await session.GetAsync(LedgerKinds.AppAccounts, appId, ct)
                    ?? throw new KeyNotFoundException("The app account was not found.");
                var now = _time.GetUtcNow().UtcDateTime;
                var aggregate = await LoadPoolAggregateAsync(session, appId, now, ct);
                var policy = _policyProvider.GetPolicy(account.PlanId, 0);
                return AppPoolUsage.Build(account.Redacted(), policy, aggregate, AppAccountRules.PooledQuotasEnabled);
            }, cancellationToken);
        }

        /// <summary>The avatars using the most of a pooled app's quota this UTC month, busiest first (limit 1 to 100, default 10).</summary>
        public Task<IReadOnlyList<AppPoolTopUser>> GetAppTopUsersAsync(string appId, int limit = 10, CancellationToken cancellationToken = default)
        {
            AppAccountRules.ValidateAppId(appId);
            limit = Math.Clamp(limit, 1, 100);
            return ReadAsync<IReadOnlyList<AppPoolTopUser>>(async (session, ct) =>
            {
                if (await session.GetAsync(LedgerKinds.AppAccounts, appId, ct) == null)
                    throw new KeyNotFoundException("The app account was not found.");
                var now = _time.GetUtcNow().UtcDateTime;
                var start = new DateTime(now.Year, now.Month, 1, 0, 0, 0, DateTimeKind.Utc);
                var end = start.AddMonths(1);
                // Audit deltas are the same net values applied to the pool buckets. Counting event projections
                // includes expired reservations and ignores corrections to settled units/cost.
                var operations = await PoolOperationsAsync(session, appId, start, end, ct);
                var owners = operations.ToDictionary(x => x.OperationId, x => x.UserId, StringComparer.Ordinal);
                var totals = new Dictionary<string, (long Requests, long Units, decimal CostUsd)>(StringComparer.Ordinal);
                foreach (var delta in await AuditForOperationsAsync(session, owners.Keys, null, ct))
                {
                    var user = owners[delta.OperationId];
                    var sum = totals.GetValueOrDefault(user);
                    totals[user] = (checked(sum.Requests + delta.RequestsDelta), checked(sum.Units + delta.SettledUnitsDelta), checked(sum.CostUsd + delta.SettledCostDeltaUsd));
                }
                return totals.Where(x => x.Value.Requests != 0 || x.Value.Units != 0 || x.Value.CostUsd != 0)
                    .OrderByDescending(x => x.Value.Requests).ThenBy(x => x.Key, StringComparer.Ordinal).Take(limit)
                    .Select(x => new AppPoolTopUser { UserId = x.Key, Requests = x.Value.Requests, Units = x.Value.Units, SettledCostUsd = x.Value.CostUsd }).ToList();
            }, cancellationToken);
        }

        /// <summary>The pooled operations of one app that were authorized in [start, end), untracked.</summary>
        private static async Task<List<SubscriptionUsageEvent>> PoolOperationsAsync(LedgerSession session, string appId, DateTime start, DateTime end, CancellationToken ct)
        {
            long startTicks = LedgerFields.Ticks(start), endTicks = LedgerFields.Ticks(end);
            var rows = new List<SubscriptionUsageEvent>();
            await foreach (var row in session.StreamAsync(LedgerKinds.UsageEvents,
                x => CosmicQueryMetadata.Value<string>(x, LedgerKeys.PooledAppId) == appId &&
                    CosmicQueryMetadata.Value<long>(x, LedgerKeys.AuthorizedAtUtc) >= startTicks && CosmicQueryMetadata.Value<long>(x, LedgerKeys.AuthorizedAtUtc) < endTicks,
                q => q.OrderBy(x => CosmicQueryMetadata.Value<long>(x, LedgerKeys.AuthorizedAtUtc)).ThenBy(x => CosmicQueryMetadata.Value<string>(x, LedgerKeys.OperationId)), 500, ct))
                rows.Add(row);
            return rows;
        }

        /// <summary>Every audit entry (optionally of one kind) of the given operations, untracked, read in bounded id groups.</summary>
        private static async Task<List<SubscriptionUsageAuditEntry>> AuditForOperationsAsync(LedgerSession session, IEnumerable<string> operationIds, string kind, CancellationToken ct)
        {
            var found = new List<SubscriptionUsageAuditEntry>();
            foreach (var group in operationIds.Distinct(StringComparer.Ordinal).Chunk(100))
            {
                var ids = group;
                found.AddRange(kind == null
                    ? await session.FindAsync(LedgerKinds.UsageAudit, x => ids.Contains(CosmicQueryMetadata.Value<string>(x, LedgerKeys.OperationId)), track: false, token: ct)
                    : await session.FindAsync(LedgerKinds.UsageAudit, x => ids.Contains(CosmicQueryMetadata.Value<string>(x, LedgerKeys.OperationId)) &&
                        CosmicQueryMetadata.Value<string>(x, LedgerKeys.Kind) == kind, track: false, token: ct));
            }
            return found;
        }
    }

    public sealed class AppPoolTopUser
    {
        public string UserId { get; set; }
        public long Requests { get; set; }
        public long Units { get; set; }
        public decimal SettledCostUsd { get; set; }
    }

    public sealed class AppPoolUsage
    {
        public AppAccountRecord Account { get; set; }
        public bool PoolActive { get; set; }
        public SubscriptionUsagePolicy Limits { get; set; }
        public SubscriptionUsageAggregate Usage { get; set; }
        /// <summary>Fraction of the monthly request limit used (0-1); null when unlimited.</summary>
        public double? MonthlyRequestsUsedFraction { get; set; }
        public double? DailyCallsUsedFraction { get; set; }
        /// <summary>ok below 80% of any limit, warning from 80%, exhausted at 100%.</summary>
        public string Status { get; set; }

        public static AppPoolUsage Build(AppAccountRecord account, SubscriptionUsagePolicy limits, SubscriptionUsageAggregate usage, bool flagOn)
        {
            double? monthly = limits.MonthlyRequestLimit > 0 ? (double)usage.MonthlyRequests / limits.MonthlyRequestLimit : null;
            double? daily = limits.DailyCallLimit > 0 ? (double)usage.DailyCalls / limits.DailyCallLimit : null;
            var worst = Math.Max(monthly ?? 0, daily ?? 0);
            return new AppPoolUsage
            {
                Account = account, Limits = limits, Usage = usage,
                PoolActive = flagOn && account.PooledQuota && account.PlanId != "enterprise",
                MonthlyRequestsUsedFraction = monthly, DailyCallsUsedFraction = daily,
                Status = worst >= 1 ? "exhausted" : worst >= MongoSubscriptionUsageRepository.PoolWarningFraction ? "warning" : "ok"
            };
        }
    }
}
