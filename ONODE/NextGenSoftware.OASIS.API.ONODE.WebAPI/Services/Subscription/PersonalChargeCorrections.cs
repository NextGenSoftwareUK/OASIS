using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using NextGenSoftware.OASIS.API.Core.Queries;
using NextGenSoftware.OASIS.API.ONODE.WebAPI.Services.Subscription.Ledger;

namespace NextGenSoftware.OASIS.API.ONODE.WebAPI.Services.Subscription;

public sealed partial class MongoSubscriptionUsageRepository
{
    private sealed record PersonalCorrectionCandidate(SubscriptionUsageEvent Operation, decimal Before, decimal After,
        decimal OriginalActual, decimal TargetActual, decimal TargetWriteOff);

    private async Task ApplyOverageCorrectionAsync(LedgerSession session, SubscriptionUsageEvent operation,
        SubscriptionUsageAuditEntry correction, CancellationToken token)
    {
        // Request fees are immutable. Unit-only/app-request adjustments cannot change personal AI charges.
        if (correction.SettledCostDeltaUsd == 0) return;
        var start = MonthStart(correction.Month); var end = start.AddMonths(1);
        long startTicks = LedgerFields.Ticks(start), endTicks = LedgerFields.Ticks(end);
        string userId = operation.UserId, correctionMonth = correction.Month;
        if (!await session.AnyAsync(LedgerKinds.UsageEvents, row => CosmicQueryMetadata.Value<string>(row, LedgerKeys.UserId) == userId &&
            CosmicQueryMetadata.Value<string>(row, LedgerKeys.Status) == "settled" &&
            CosmicQueryMetadata.Value<long>(row, LedgerKeys.AuthorizedAtUtc) >= startTicks && CosmicQueryMetadata.Value<long>(row, LedgerKeys.AuthorizedAtUtc) < endTicks &&
            CosmicQueryMetadata.Value<string>(row, LedgerKeys.PaidOveragePricingVersion) != "", token)) return;
        var history = await session.FindAsync(LedgerKinds.UsageAudit, row => CosmicQueryMetadata.Value<string>(row, LedgerKeys.UserId) == userId &&
            CosmicQueryMetadata.Value<string>(row, LedgerKeys.Month) == correctionMonth && CosmicQueryMetadata.Value<string>(row, LedgerKeys.Kind) == "correction",
            track: false, token: token);
        if (history.Any(x => (x.SettledOverageDeltaUsd != 0 || x.OverageWriteOffDeltaUsd != 0) && x.PersonalChargeMovements == null))
            throw new SubscriptionUsageConflictException("PERSONAL_CORRECTION_LEGACY_REVIEW_REQUIRED: Historical personal corrections lack operation-level liability and writeoff attribution.");
        var offsets = history.GroupBy(x => x.OperationId).ToDictionary(x => x.Key, x => x.Sum(e => e.SettledCostDeltaUsd));
        decimal fees = 0;
        await foreach (var settled in session.StreamAsync(LedgerKinds.UsageEvents, row => CosmicQueryMetadata.Value<string>(row, LedgerKeys.UserId) == userId &&
            CosmicQueryMetadata.Value<string>(row, LedgerKeys.Status) == "settled" &&
            CosmicQueryMetadata.Value<long>(row, LedgerKeys.AuthorizedAtUtc) >= startTicks && CosmicQueryMetadata.Value<long>(row, LedgerKeys.AuthorizedAtUtc) < endTicks,
            q => q.OrderBy(row => CosmicQueryMetadata.Value<long>(row, LedgerKeys.AuthorizedAtUtc)).ThenBy(row => CosmicQueryMetadata.Value<string>(row, LedgerKeys.OperationId)), 500, token))
            fees = checked(fees + settled.SettledRequestOverageUsd);
        decimal beforeCost = 0, afterCost = 0, actualCharges = fees, writeoffs = 0;
        var candidates = new List<PersonalCorrectionCandidate>();
        var revisedIds = offsets.Keys.Append(operation.OperationId).ToArray();
        // Tracked: the personal charge fields of these operations are rewritten below.
        var costed = await session.FindAsync(LedgerKinds.UsageEvents, row => CosmicQueryMetadata.Value<string>(row, LedgerKeys.UserId) == userId &&
            CosmicQueryMetadata.Value<string>(row, LedgerKeys.Status) == "settled" &&
            CosmicQueryMetadata.Value<long>(row, LedgerKeys.AuthorizedAtUtc) >= startTicks && CosmicQueryMetadata.Value<long>(row, LedgerKeys.AuthorizedAtUtc) < endTicks &&
            (CosmicQueryMetadata.Value<bool>(row, LedgerKeys.SettledCost) == true || revisedIds.Contains(CosmicQueryMetadata.Value<string>(row, LedgerKeys.OperationId))),
            q => q.OrderBy(row => CosmicQueryMetadata.Value<long>(row, LedgerKeys.SettledSequence)).ThenBy(row => CosmicQueryMetadata.Value<long>(row, LedgerKeys.SettledAtUtc))
                .ThenBy(row => CosmicQueryMetadata.Value<string>(row, LedgerKeys.OperationId)), token: token);
        foreach (var current in costed) {
            var cost = checked(current.SettledCostUsd + offsets.GetValueOrDefault(current.OperationId));
            var revised = checked(cost + (current.OperationId == operation.OperationId ? correction.SettledCostDeltaUsd : 0));
            if (current.PaidOveragePricingVersion != null) {
                var bound = Math.Max(0, current.ReservedOverageUsd - current.SettledRequestOverageUsd);
                var before = Math.Min(bound, PaidOveragePricing.AiSettlement(current.AuthorizationPolicy, new() { SettledCostUsd = beforeCost }, cost));
                var after = Math.Min(bound, PaidOveragePricing.AiSettlement(current.AuthorizationPolicy, new() { SettledCostUsd = afterCost }, revised));
                var actual = checked(current.SettledAiOverageUsd + current.PersonalAiCorrectionUsd);
                if (actual < 0 || current.PersonalAiWriteOffUsd < 0 || before - current.PersonalAiWriteOffUsd != actual)
                    throw new SubscriptionUsageConflictException("PERSONAL_CORRECTION_HISTORY_CONFLICT: Original operation charges and attributed writeoffs do not balance.");
                actualCharges = checked(actualCharges + actual); writeoffs = checked(writeoffs + current.PersonalAiWriteOffUsd);
                var target = Math.Max(0, after - current.PersonalAiWriteOffUsd);
                var targetWriteoff = after - target;
                if (target != actual || targetWriteoff != current.PersonalAiWriteOffUsd)
                    candidates.Add(new(current, before, after, actual, target, targetWriteoff));
            }
            beforeCost = checked(beforeCost + cost); afterCost = checked(afterCost + revised);
        }
        var aggregate = await LoadAggregateAsync(session, operation.UserId, operation.AuthorizedAtUtc, token);
        if (actualCharges != aggregate.SettledOverageUsd || writeoffs != history.Sum(x => x.OverageWriteOffDeltaUsd))
            throw new SubscriptionUsageConflictException("PERSONAL_CORRECTION_HISTORY_CONFLICT: Personal monthly charge/writeoff history does not balance.");
        var payers = await ReadPersonalPayersAsync(session, operation.UserId, candidates.Select(x => x.Operation.PersonalOverageChargeTerms), token);
        var sourceIds = candidates.Where(x => x.Operation.BillingStatementId != null).Select(x => x.Operation.BillingStatementId).Distinct(StringComparer.Ordinal).ToArray();
        var sources = new List<PaidOverageStatement>();
        foreach (var sourceId in sourceIds)
            if (await session.GetAsync(LedgerKinds.OverageStatements, sourceId, token) is { } sourceStatement) sources.Add(sourceStatement);
        // A positive correction may never exceed the customer's currently approved cap: if they lowered it after
        // the original request, the lower cap wins over the cap bound into that request's terms.
        var currentCap = (await session.GetAsync(LedgerKinds.Subscriptions, operation.UserId, token))?.MonthlyOverageLimitUsd ?? 0;
        // Refunds release capacity before positive redistribution, in deterministic settlement order.
        var running = checked(aggregate.SettledOverageUsd + candidates.Sum(x => Math.Min(0, x.TargetActual - x.OriginalActual)));
        var movements = new List<PersonalChargeMovement>();
        foreach (var candidate in candidates) {
            var current = candidate.Operation;
            ValidatePersonalChargeBinding(current);
            var terms = current.PersonalOverageChargeTerms;
            var target = candidate.TargetActual;
            if (target > candidate.OriginalActual) {
                var available = Math.Max(0, Math.Min(terms.MonthlyCapUsd, currentCap) - running - aggregate.ReservedOverageUsd);
                var accepted = Math.Min(target - candidate.OriginalActual, available);
                target = checked(candidate.OriginalActual + accepted); running = checked(running + accepted);
            }
            var writeoff = candidate.After - target;
            var chargeDelta = target - candidate.OriginalActual;
            var writeoffDelta = writeoff - current.PersonalAiWriteOffUsd;
            if (current.BillingStatementId != null) {
                var source = sources.SingleOrDefault(x => x.Id == current.BillingStatementId);
                if (source == null || source.Scope != OverageScope || source.UserId != operation.UserId || source.Month != correction.Month ||
                    source.AppId != null || source.PayerAvatarId != null || source.StripeCustomerId != payers[terms.ConsentId].CustomerId ||
                    source.PersonalConsentIds == null || !source.PersonalConsentIds.Contains(terms.ConsentId, StringComparer.Ordinal) ||
                    source.OperationIds == null || !source.OperationIds.Contains(current.OperationId, StringComparer.Ordinal))
                    throw new SubscriptionUsageConflictException("PERSONAL_CORRECTION_SOURCE_CONFLICT: Original operation statement binding is unavailable or inconsistent.");
            }
            // Allocation writes the same event/version, so either commit order observes the original statement identity.
            current.PersonalAiCorrectionUsd = target - current.SettledAiOverageUsd;
            current.PersonalAiWriteOffUsd = writeoff;
            current.PersonalChargeVersion = checked(current.PersonalChargeVersion + 1);
            session.Replace(LedgerKinds.UsageEvents, current);
            movements.Add(new() { OperationId = current.OperationId, ConsentId = terms.ConsentId, SourceStatementId = current.BillingStatementId,
                ChargeDeltaUsd = chargeDelta, WriteOffDeltaUsd = writeoffDelta });
            if (chargeDelta != 0 && current.BillingStatementId != null)
                session.Insert(LedgerKinds.OverageAdjustments, new PaidOverageAdjustment {
                    Id = "personal-ai:" + correction.Id + ":" + current.OperationId, UserId = operation.UserId, Month = correction.Month,
                    Scope = OverageScope, SourceStatementId = current.BillingStatementId, SourceOperationId = current.OperationId,
                    PersonalOverageChargeTerms = terms, AmountUsd = chargeDelta, Reason = correction.Reason,
                    EvidenceReference = correction.ExternalReference, CreatedAtUtc = correction.OccurredAtUtc
                });
        }
        correction.PersonalChargeMovements = movements.ToArray();
        correction.SettledOverageDeltaUsd = movements.Sum(x => x.ChargeDeltaUsd);
        correction.OverageWriteOffDeltaUsd = movements.Sum(x => x.WriteOffDeltaUsd);
        if (checked(aggregate.SettledOverageUsd + correction.SettledOverageDeltaUsd) != running)
            throw new SubscriptionUsageConflictException("PERSONAL_CORRECTION_CONSERVATION_CONFLICT: Attributed personal movements do not conserve monthly liability.");
    }
}
