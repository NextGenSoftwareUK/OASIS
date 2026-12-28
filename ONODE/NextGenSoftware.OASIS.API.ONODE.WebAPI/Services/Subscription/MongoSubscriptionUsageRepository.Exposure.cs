using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using MongoDB.Driver;
using NextGenSoftware.OASIS.API.Core.Services.Subscriptions;
using NextGenSoftware.OASIS.API.DNA;

namespace NextGenSoftware.OASIS.API.ONODE.WebAPI.Services.Subscription
{
    public sealed partial class MongoSubscriptionUsageRepository : IPlatformExposureStore
    {
        private const string PlatformExposed = "platform-exposure";
        private const string PlatformSettled = "platform-settled";
        private const string ExposureActor = "WEB4:platform-exposure";

        private IMongoCollection<PlatformExposureRecord> Exposures => _database.GetCollection<PlatformExposureRecord>("subscription_platform_exposure");
        private IMongoCollection<PlatformExposureUserTotal> ExposureTotals => _database.GetCollection<PlatformExposureUserTotal>("subscription_platform_exposure_totals");
        private IMongoCollection<PlatformExposureActivation> ExposureState => _database.GetCollection<PlatformExposureActivation>("subscription_platform_exposure_state");

        private void InitializePlatformExposureIndexes()
        {
            EnsureSubscriptionIndexes(Exposures, new CreateIndexModel<PlatformExposureRecord>(
                Builders<PlatformExposureRecord>.IndexKeys.Ascending(x => x.Month), new CreateIndexOptions { Name = "ix_exposure_month" }));
            EnsureSubscriptionIndexes(ExposureTotals, new CreateIndexModel<PlatformExposureUserTotal>(
                Builders<PlatformExposureUserTotal>.IndexKeys.Ascending(x => x.Month), new CreateIndexOptions { Name = "ix_exposure_total_month" }));
        }

        public async Task<PlatformExposureScan> MoveUnknownOutcomeHoldsAsync(PlatformExposureConfig rules, DateTime now, int batchSize, CancellationToken cancellationToken)
        {
            Validate(rules);
            // The first scan fixes which holds already existed; those are left alone unless the node opts in.
            await ExposureState.UpdateOneAsync(x => x.Id == "activation",
                Builders<PlatformExposureActivation>.Update.SetOnInsert(x => x.ActivatedAtUtc, now),
                new UpdateOptions { IsUpsert = true }, cancellationToken);
            var activated = (await ExposureState.Find(x => x.Id == "activation").SingleAsync(cancellationToken)).ActivatedAtUtc;
            var cutoff = now.AddHours(-rules.UnknownOutcomeHoldHours);
            var filter = Builders<UsageEventDocument>.Filter.Where(x => x.Status == "recovery-required" && x.ExpiresAtUtc <= cutoff && x.ExposureReviewAtUtc == null);
            if (!rules.ApplyToExistingHolds) filter &= Builders<UsageEventDocument>.Filter.Gte(x => x.AuthorizedAtUtc, activated);
            var due = await _events.Find(filter).SortBy(x => x.ExpiresAtUtc).Limit(Math.Clamp(batchSize, 1, 1000)).ToListAsync(cancellationToken);

            var scan = new PlatformExposureScan();
            var months = new HashSet<string>();
            foreach (var candidate in due)
            {
                var moved = await TransactAsync(async (session, ct) =>
                {
                    // Re-read inside the transaction: a settlement that won the race leaves nothing to move.
                    var operation = await _events.Find(session, x => x.OperationId == candidate.OperationId).FirstOrDefaultAsync(ct);
                    if (operation == null || operation.Status != "recovery-required" || operation.ExposureReviewAtUtc != null) return (bool?)null;
                    return await MoveHoldAsync(session, operation, rules, now, ct);
                }, cancellationToken);
                if (moved == true) { scan.Moved++; scan.MovedUsd += candidate.ReservedCostUsd; months.Add(MonthOf(candidate.AuthorizedAtUtc)); }
                else if (moved == false) scan.Flagged++;
            }
            foreach (var month in months)
            {
                var total = (await Exposures.Find(x => x.Month == month).ToListAsync(cancellationToken)).Sum(x => x.ActualCostUsd ?? x.HeldCostUsd);
                if (total > rules.MonthlyAlertThresholdUsd) scan.MonthsOverThreshold[month] = total;
            }
            return scan;
        }

        /// <summary>See <see cref="PlatformExposureConfig.SettlementChargesFromUtc"/>.</summary>
        private bool NotChargeable(UsageEventDocument operation)
        {
            var now = _time.GetUtcNow().UtcDateTime;
            // A settlement within the lease is an ordinary charge, whatever the date says.
            if (operation.ExpiresAtUtc > now) return false;
            var from = _chargesFromUtc();
            // A configured date without a zone is UTC, not the machine's local time.
            if (from?.Kind == DateTimeKind.Unspecified) from = DateTime.SpecifyKind(from.Value, DateTimeKind.Utc);
            from = from?.ToUniversalTime();
            if (from <= now) return operation.AuthorizedAtUtc < from;
            // No usable date: a long call may outlive its lease, so only one that is as old as an unknown outcome is let off.
            return now >= operation.ExpiresAtUtc.AddHours(ExposureRules().UnknownOutcomeHoldHours);
        }

        /// <returns>True when the hold moved; false when it was flagged for an administrator.</returns>
        private async Task<bool> MoveHoldAsync(IClientSessionHandle session, UsageEventDocument operation, PlatformExposureConfig rules, DateTime now, CancellationToken ct, bool forgiven = false)
        {
            string month = MonthOf(operation.AuthorizedAtUtc);
            string totalId = operation.UserId + ":" + month;
            // One counter per user and month: concurrent moves write the same document, so the cap cannot be overshot.
            var total = await ExposureTotals.Find(session, x => x.Id == totalId).FirstOrDefaultAsync(ct)
                ?? new PlatformExposureUserTotal { Id = totalId, UserId = operation.UserId, Month = month };
            decimal cap = UserCap(rules, operation.AuthorizationPolicy);
            if (!forgiven && (operation.AuthorizationPolicy == null || total.MovedUsd + operation.ReservedCostUsd > cap))
            {
                operation.ExposureReviewAtUtc = now;
                operation.ExposureReviewReason = operation.AuthorizationPolicy == null
                    ? "The operation has no authorization policy to size the cap from."
                    : "Moving this hold would pass the user's monthly platform-exposure cap.";
                var flag = Audit(operation, "platform-exposure-review", now, ExposureActor);
                flag.Reason = operation.ExposureReviewReason;
                flag.PayloadJson = JsonSerializer.Serialize(new { operation.OperationId, CapUsd = cap, AlreadyMovedUsd = total.MovedUsd });
                await _events.ReplaceOneAsync(session, x => x.OperationId == operation.OperationId, operation, cancellationToken: ct);
                await _audit.InsertOneAsync(session, flag, cancellationToken: ct);
                return false;
            }

            ValidateAppRequestChargeBinding(operation);
            var entry = Audit(operation, PlatformExposed, now, ExposureActor);
            entry.Reason = forgiven ? "Settlement arrived too late to be billed. The platform bears the cost."
                : "Provider outcome still unknown. The hold left the user's budget and is now flagged platform exposure.";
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
            // Forgiven charges do not use up the user's cap for holds of unknown outcome.
            if (!forgiven) total.MovedUsd += operation.ReservedCostUsd;
            await ExposureTotals.ReplaceOneAsync(session, x => x.Id == totalId, total, new ReplaceOptions { IsUpsert = true }, ct);
            await Exposures.InsertOneAsync(session, new PlatformExposureRecord {
                OperationId = operation.OperationId, UserId = operation.UserId, ConsumingService = operation.ConsumingService,
                Endpoint = operation.Endpoint, PlanId = operation.PlanId, GrantId = operation.GrantId, Month = month,
                HeldCostUsd = operation.ReservedCostUsd, HeldOverageUsd = operation.ReservedOverageUsd, MovedAtUtc = now
            }, cancellationToken: ct);
            await _events.ReplaceOneAsync(session, x => x.OperationId == operation.OperationId, operation, cancellationToken: ct);
            await _audit.InsertOneAsync(session, entry, cancellationToken: ct);
            return true;
        }

        private async Task ResolvePlatformExposureAsync(IClientSessionHandle session, SubscriptionUsageEvent operation, UsageSettlementRequest request, DateTime now, CancellationToken ct)
        {
            var result = await Exposures.UpdateOneAsync(session, x => x.OperationId == operation.OperationId,
                Builders<PlatformExposureRecord>.Update.Set(x => x.ActualCostUsd, request.ActualCostUsd.Value)
                    .Set(x => x.Outcome, request.Outcome).Set(x => x.Provider, request.Provider).Set(x => x.ResolvedAtUtc, now),
                cancellationToken: ct);
            if (result.MatchedCount != 1) throw new InvalidOperationException("Platform exposure record is missing. Reconcile ledger before settling.");
        }

        public async Task<PlatformExposureReport> GetPlatformExposureAsync(PlatformExposureConfig rules, int months, CancellationToken cancellationToken)
        {
            Validate(rules);
            var now = _time.GetUtcNow().UtcDateTime;
            string first = MonthOf(now.AddMonths(1 - Math.Clamp(months, 1, 36)));
            var records = await Exposures.Find(Builders<PlatformExposureRecord>.Filter.Gte(x => x.Month, first)).ToListAsync(cancellationToken);
            var report = new PlatformExposureReport {
                Months = records.GroupBy(x => x.Month).OrderByDescending(x => x.Key).Select(group => new PlatformExposureMonth {
                    Month = group.Key, Operations = group.Count(), Resolved = group.Count(x => x.ResolvedAtUtc != null),
                    UnresolvedHeldUsd = group.Where(x => x.ResolvedAtUtc == null).Sum(x => x.HeldCostUsd),
                    ResolvedActualUsd = group.Sum(x => x.ActualCostUsd ?? 0m),
                    ExposureUsd = group.Sum(x => x.ActualCostUsd ?? x.HeldCostUsd)
                }).ToList(),
                AwaitingAdministrator = (await _events.Find(x => x.Status == "recovery-required" && x.ExposureReviewAtUtc != null)
                    .SortBy(x => x.ExposureReviewAtUtc).Limit(500).ToListAsync(cancellationToken)).Select(x => new PlatformExposureReview {
                        OperationId = x.OperationId, UserId = x.UserId, Month = MonthOf(x.AuthorizedAtUtc), HeldCostUsd = x.ReservedCostUsd,
                        FlaggedAtUtc = x.ExposureReviewAtUtc.Value, Reason = x.ExposureReviewReason }).ToList()
            };

            var activation = await ExposureState.Find(x => x.Id == "activation").FirstOrDefaultAsync(cancellationToken);
            report.ActivatedAtUtc = activation?.ActivatedAtUtc;
            report.ExistingHolds.ApplyEnabled = rules.ApplyToExistingHolds;
            // Dry run: what moving the holds that predate the policy would do, computed without writing anything.
            var before = activation?.ActivatedAtUtc ?? now;
            var cutoff = now.AddHours(-rules.UnknownOutcomeHoldHours);
            var existing = await _events.Find(x => x.Status == "recovery-required" && x.ExposureReviewAtUtc == null &&
                x.AuthorizedAtUtc < before && x.ExpiresAtUtc <= cutoff).SortBy(x => x.ExpiresAtUtc).Limit(10000).ToListAsync(cancellationToken);
            var totals = new Dictionary<string, decimal>();
            foreach (var operation in existing)
            {
                string key = operation.UserId + ":" + MonthOf(operation.AuthorizedAtUtc);
                if (!totals.TryGetValue(key, out var running))
                    running = (await ExposureTotals.Find(x => x.Id == key).FirstOrDefaultAsync(cancellationToken))?.MovedUsd ?? 0m;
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
