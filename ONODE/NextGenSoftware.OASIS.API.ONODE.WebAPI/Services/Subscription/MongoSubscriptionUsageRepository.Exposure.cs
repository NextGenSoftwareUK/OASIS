using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using NextGenSoftware.OASIS.API.ONODE.WebAPI.Services.Subscription.Ledger;
using NextGenSoftware.OASIS.API.Core.Services.Subscriptions;
using NextGenSoftware.OASIS.API.Core.Queries;
using NextGenSoftware.OASIS.API.DNA;

namespace NextGenSoftware.OASIS.API.ONODE.WebAPI.Services.Subscription
{
    public sealed partial class MongoSubscriptionUsageRepository : IPlatformExposureStore
    {
        private const string PlatformExposed = "platform-exposure";
        private const string PlatformSettled = "platform-settled";
        private const string ExposureActor = "WEB4:platform-exposure";

        public async Task<PlatformExposureScan> MoveUnknownOutcomeHoldsAsync(PlatformExposureConfig rules, DateTime now, int batchSize, CancellationToken cancellationToken)
        {
            Validate(rules);
            // The first scan fixes which holds already existed; those are left alone unless the node opts in.
            var activated = await TransactAsync(async (session, ct) => (await session.GetOrCreateAsync(LedgerKinds.PlatformExposureState, "activation",
                () => new PlatformExposureActivation { Id = "activation", ActivatedAtUtc = now }, ct)).ActivatedAtUtc, cancellationToken);
            long cutoff = LedgerFields.Ticks(now.AddHours(-rules.UnknownOutcomeHoldHours));
            long since = rules.ApplyToExistingHolds ? 0 : LedgerFields.Ticks(activated);
            var due = await ReadAsync((session, ct) => session.FindAsync(LedgerKinds.UsageEvents, row =>
                    CosmicQueryMetadata.Value<string>(row, LedgerKeys.Status) == "recovery-required" &&
                    CosmicQueryMetadata.Value<long>(row, LedgerKeys.ExposureReviewAtUtc) == 0 &&
                    CosmicQueryMetadata.Value<long>(row, LedgerKeys.ExpiresAtUtc) <= cutoff &&
                    CosmicQueryMetadata.Value<long>(row, LedgerKeys.AuthorizedAtUtc) >= since,
                q => q.OrderBy(row => CosmicQueryMetadata.Value<long>(row, LedgerKeys.ExpiresAtUtc)), Math.Clamp(batchSize, 1, 1000), false, ct), cancellationToken);

            var scan = new PlatformExposureScan();
            var months = new HashSet<string>();
            foreach (var candidate in due)
            {
                var moved = await TransactAsync(async (session, ct) =>
                {
                    // Re-read inside the transaction: a settlement that won the race leaves nothing to move.
                    var operation = await session.GetAsync(LedgerKinds.UsageEvents, candidate.OperationId, ct);
                    if (operation == null || operation.Status != "recovery-required" || operation.ExposureReviewAtUtc != null) return (bool?)null;
                    return await MoveHoldAsync(session, operation, rules, now, ct);
                }, cancellationToken);
                if (moved == true) { scan.Moved++; scan.MovedUsd += candidate.ReservedCostUsd; months.Add(MonthOf(candidate.AuthorizedAtUtc)); }
                else if (moved == false) scan.Flagged++;
            }
            foreach (var month in months)
            {
                var total = (await ExposureRecordsAsync(month, cancellationToken)).Sum(x => x.ActualCostUsd ?? x.HeldCostUsd);
                if (total > rules.MonthlyAlertThresholdUsd) scan.MonthsOverThreshold[month] = total;
            }
            return scan;
        }

        private Task<List<PlatformExposureRecord>> ExposureRecordsAsync(string month, CancellationToken token) =>
            ReadAsync(async (session, ct) =>
            {
                var records = new List<PlatformExposureRecord>();
                await foreach (var record in session.StreamAsync(LedgerKinds.PlatformExposures,
                    row => CosmicQueryMetadata.Value<string>(row, LedgerKeys.Month) == month,
                    q => q.OrderBy(row => CosmicQueryMetadata.Value<string>(row, LedgerKeys.OperationId)), 500, ct)) records.Add(record);
                return records;
            }, token);

        /// <returns>True when the hold moved; false when it was flagged for an administrator.</returns>
        private async Task<bool> MoveHoldAsync(LedgerSession session, SubscriptionUsageEvent operation, PlatformExposureConfig rules, DateTime now, CancellationToken ct)
        {
            string month = MonthOf(operation.AuthorizedAtUtc);
            string totalId = operation.UserId + ":" + month;
            // One counter per user and month: concurrent moves write the same document, so the cap cannot be overshot.
            var total = await session.GetOrCreateAsync(LedgerKinds.PlatformExposureTotals, totalId,
                () => new PlatformExposureUserTotal { Id = totalId, UserId = operation.UserId, Month = month }, ct);
            decimal cap = UserCap(rules, operation.AuthorizationPolicy);
            if (operation.AuthorizationPolicy == null || total.MovedUsd + operation.ReservedCostUsd > cap)
            {
                operation.ExposureReviewAtUtc = now;
                operation.ExposureReviewReason = operation.AuthorizationPolicy == null
                    ? "The operation has no authorization policy to size the cap from."
                    : "Moving this hold would pass the user's monthly platform-exposure cap.";
                var flag = Audit(operation, "platform-exposure-review", now, ExposureActor);
                flag.Reason = operation.ExposureReviewReason;
                flag.PayloadJson = JsonSerializer.Serialize(new { operation.OperationId, CapUsd = cap, AlreadyMovedUsd = total.MovedUsd });
                session.Replace(LedgerKinds.UsageEvents, operation);
                session.Insert(LedgerKinds.UsageAudit, flag);
                return false;
            }

            ValidateAppRequestChargeBinding(operation);
            var entry = Audit(operation, PlatformExposed, now, ExposureActor);
            entry.Reason = "Provider outcome still unknown. The hold left the user's budget and is now flagged platform exposure.";
            // The request count stays: only the reserved money and tokens are released.
            entry.ReservedUnitsDelta = operation.MeterCategory == "ai.tokens" ? -operation.RequestedUnits : 0;
            entry.ReservedCostDeltaUsd = -operation.ReservedCostUsd;
            entry.ReservedOverageDeltaUsd = -operation.ReservedOverageUsd;
            entry.ReservedAppRequestOverageDeltaUsd = -operation.ReservedAppRequestOverageUsd;
            entry.PayloadJson = JsonSerializer.Serialize(new { operation.OperationId, HeldCostUsd = operation.ReservedCostUsd });
            if (operation.GrantId != null)
                await ApplyGrantDeltaAsync(session, operation, -DelegatedUsageGrantAccounting.ReservedCharge(operation), 0m, now, ct);
            await ApplyDeltaAsync(session, operation, entry, ct);
            operation.Status = PlatformExposed;
            total.MovedUsd += operation.ReservedCostUsd;
            session.Replace(LedgerKinds.PlatformExposureTotals, total);
            session.Insert(LedgerKinds.PlatformExposures, new PlatformExposureRecord {
                OperationId = operation.OperationId, UserId = operation.UserId, ConsumingService = operation.ConsumingService,
                Endpoint = operation.Endpoint, PlanId = operation.PlanId, GrantId = operation.GrantId, Month = month,
                HeldCostUsd = operation.ReservedCostUsd, HeldOverageUsd = operation.ReservedOverageUsd, MovedAtUtc = now
            });
            session.Replace(LedgerKinds.UsageEvents, operation);
            session.Insert(LedgerKinds.UsageAudit, entry);
            return true;
        }

        private async Task ResolvePlatformExposureAsync(LedgerSession session, SubscriptionUsageEvent operation, UsageSettlementRequest request, DateTime now, CancellationToken ct)
        {
            var record = await session.GetAsync(LedgerKinds.PlatformExposures, operation.OperationId, ct)
                ?? throw new InvalidOperationException("Platform exposure record is missing. Reconcile ledger before settling.");
            record.ActualCostUsd = request.ActualCostUsd.Value;
            record.Outcome = request.Outcome;
            record.Provider = request.Provider;
            record.ResolvedAtUtc = now;
            session.Replace(LedgerKinds.PlatformExposures, record);
        }

        public async Task<PlatformExposureReport> GetPlatformExposureAsync(PlatformExposureConfig rules, int months, CancellationToken cancellationToken)
        {
            Validate(rules);
            var now = _time.GetUtcNow().UtcDateTime;
            var records = new List<PlatformExposureRecord>();
            for (int back = 0; back < Math.Clamp(months, 1, 36); back++)
                records.AddRange(await ExposureRecordsAsync(MonthOf(now.AddMonths(-back)), cancellationToken));
            var report = new PlatformExposureReport {
                Months = records.GroupBy(x => x.Month).OrderByDescending(x => x.Key).Select(group => new PlatformExposureMonth {
                    Month = group.Key, Operations = group.Count(), Resolved = group.Count(x => x.ResolvedAtUtc != null),
                    UnresolvedHeldUsd = group.Where(x => x.ResolvedAtUtc == null).Sum(x => x.HeldCostUsd),
                    ResolvedActualUsd = group.Sum(x => x.ActualCostUsd ?? 0m),
                    ExposureUsd = group.Sum(x => x.ActualCostUsd ?? x.HeldCostUsd)
                }).ToList(),
                AwaitingAdministrator = (await ReadAsync((session, ct) => session.FindAsync(LedgerKinds.UsageEvents, row =>
                        CosmicQueryMetadata.Value<string>(row, LedgerKeys.Status) == "recovery-required" &&
                        CosmicQueryMetadata.Value<long>(row, LedgerKeys.ExposureReviewAtUtc) > 0,
                        q => q.OrderBy(row => CosmicQueryMetadata.Value<long>(row, LedgerKeys.ExposureReviewAtUtc)), 500, false, ct), cancellationToken))
                    .Select(x => new PlatformExposureReview {
                        OperationId = x.OperationId, UserId = x.UserId, Month = MonthOf(x.AuthorizedAtUtc), HeldCostUsd = x.ReservedCostUsd,
                        FlaggedAtUtc = x.ExposureReviewAtUtc.Value, Reason = x.ExposureReviewReason }).ToList()
            };

            var activation = await ReadAsync((session, ct) => session.GetAsync(LedgerKinds.PlatformExposureState, "activation", ct), cancellationToken);
            report.ActivatedAtUtc = activation?.ActivatedAtUtc;
            report.ExistingHolds.ApplyEnabled = rules.ApplyToExistingHolds;
            // Dry run: what moving the holds that predate the policy would do, computed without writing anything.
            long before = LedgerFields.Ticks(activation?.ActivatedAtUtc ?? now);
            long cutoff = LedgerFields.Ticks(now.AddHours(-rules.UnknownOutcomeHoldHours));
            var existing = await ReadAsync((session, ct) => session.FindAsync(LedgerKinds.UsageEvents, row =>
                    CosmicQueryMetadata.Value<string>(row, LedgerKeys.Status) == "recovery-required" &&
                    CosmicQueryMetadata.Value<long>(row, LedgerKeys.ExposureReviewAtUtc) == 0 &&
                    CosmicQueryMetadata.Value<long>(row, LedgerKeys.AuthorizedAtUtc) < before &&
                    CosmicQueryMetadata.Value<long>(row, LedgerKeys.ExpiresAtUtc) <= cutoff,
                q => q.OrderBy(row => CosmicQueryMetadata.Value<long>(row, LedgerKeys.ExpiresAtUtc)), 10000, false, ct), cancellationToken);
            var totals = new Dictionary<string, decimal>();
            foreach (var operation in existing)
            {
                string key = operation.UserId + ":" + MonthOf(operation.AuthorizedAtUtc);
                if (!totals.TryGetValue(key, out var running))
                    running = (await ReadAsync((session, ct) => session.GetAsync(LedgerKinds.PlatformExposureTotals, key, ct), cancellationToken))?.MovedUsd ?? 0m;
                bool fits = operation.AuthorizationPolicy != null && running + operation.ReservedCostUsd <= UserCap(rules, operation.AuthorizationPolicy);
                totals[key] = fits ? running + operation.ReservedCostUsd : running;
                if (fits) { report.ExistingHolds.WouldMove++; report.ExistingHolds.WouldMoveUsd += operation.ReservedCostUsd; }
                else { report.ExistingHolds.WouldFlag++; report.ExistingHolds.WouldFlagUsd += operation.ReservedCostUsd; }
            }
            return report;
        }

        internal static decimal UserCap(PlatformExposureConfig rules, SubscriptionUsagePolicy policy) =>
            policy != null && policy.MonthlyBudgetUsd > 0
                ? policy.MonthlyBudgetUsd * rules.MonthlyUserCapPercentOfAiBudget / 100m
                : rules.UnlimitedPlanMonthlyUserCapUsd;

        private static string MonthOf(DateTime value) => value.ToString("yyyy-MM", CultureInfo.InvariantCulture);

        private static void Validate(PlatformExposureConfig rules)
        {
            ArgumentNullException.ThrowIfNull(rules);
            if (rules.UnknownOutcomeHoldHours < 1 || rules.MonthlyUserCapPercentOfAiBudget is < 0 or > 100 ||
                rules.UnlimitedPlanMonthlyUserCapUsd < 0 || rules.MonthlyAlertThresholdUsd < 0)
                throw new InvalidOperationException("SubscriptionConfig.PlatformExposure is invalid: hours must be at least 1, the percentage 0-100 and amounts not negative.");
        }
    }
}
