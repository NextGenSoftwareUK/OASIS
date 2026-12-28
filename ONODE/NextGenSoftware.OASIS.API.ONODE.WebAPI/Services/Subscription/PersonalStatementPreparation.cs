using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using System.Threading;
using System.Threading;
using System.Threading.Tasks;
using NextGenSoftware.OASIS.API.Core.Queries;
using NextGenSoftware.OASIS.API.ONODE.WebAPI.Services.Subscription.Ledger;

namespace NextGenSoftware.OASIS.API.ONODE.WebAPI.Services.Subscription;

public sealed partial class MongoSubscriptionUsageRepository
{
    private Task<PaidOverageStatement> PreparePersonalStatementAsync(string userId, string month, string requestKey,
        bool creditsOnly, CancellationToken token)
    {
        if (!Guid.TryParseExact(userId, "D", out var user) || user == Guid.Empty ||
            string.IsNullOrWhiteSpace(requestKey) || requestKey.Length > 200)
            throw new ArgumentException("A canonical subscriber, month and billing request identity are required.");
        var start = MonthStart(month); var end = start.AddMonths(1);
        if (start > _time.GetUtcNow().UtcDateTime) throw new ArgumentException("Future usage cannot be invoiced.");
        long startTicks = LedgerFields.Ticks(start), endTicks = LedgerFields.Ticks(end);
        return TransactAsync(async (session, ct) => {
            await EnsureOpeningBalanceAsync(session, ct);
            var id = StatementId(userId, month, requestKey);
            var existing = await session.GetAsync(LedgerKinds.OverageStatements, id, ct);
            if (existing != null) {
                if (existing.Scope != OverageScope || existing.UserId != userId || existing.AppId != null || existing.PayerAvatarId != null)
                    throw new SubscriptionUsageConflictException("PERSONAL_STATEMENT_BINDING_REQUIRED: Statement does not belong to this subscriber and billing scope.");
                if (existing.CreditsOnly != creditsOnly)
                    throw new SubscriptionUsageConflictException("PERSONAL_STATEMENT_REQUEST_CONFLICT: Billing request identity was reused with different preparation intent.");
                return existing;
            }
            var subscriber = await session.GetAsync(LedgerKinds.Subscriptions, userId, ct)
                ?? throw new KeyNotFoundException("Subscriber billing account was not found.");
            var operations = creditsOnly ? new List<SubscriptionUsageEvent>() : await session.FindAsync(LedgerKinds.UsageEvents,
                row => CosmicQueryMetadata.Value<string>(row, LedgerKeys.UserId) == userId &&
                    CosmicQueryMetadata.Value<long>(row, LedgerKeys.AuthorizedAtUtc) >= startTicks && CosmicQueryMetadata.Value<long>(row, LedgerKeys.AuthorizedAtUtc) < endTicks &&
                    CosmicQueryMetadata.Value<string>(row, LedgerKeys.Status) == "settled" && CosmicQueryMetadata.Value<string>(row, LedgerKeys.PaidOveragePricingVersion) != "" &&
                    CosmicQueryMetadata.Value<string>(row, LedgerKeys.BillingStatementId) == "" && CosmicQueryMetadata.Value<bool>(row, LedgerKeys.PersonalOverageCharge) == true,
                q => q.OrderBy(row => CosmicQueryMetadata.Value<long>(row, LedgerKeys.AuthorizedAtUtc)).ThenBy(row => CosmicQueryMetadata.Value<string>(row, LedgerKeys.OperationId)).Take(500),
                500, token: ct);
            var adjustments = creditsOnly
                ? await session.FindAsync(LedgerKinds.OverageAdjustments, row => CosmicQueryMetadata.Value<string>(row, LedgerKeys.UserId) == userId &&
                    CosmicQueryMetadata.Value<string>(row, LedgerKeys.Month) == month && CosmicQueryMetadata.Value<string>(row, LedgerKeys.BillingStatementId) == "" &&
                    CosmicQueryMetadata.Value<bool>(row, LedgerKeys.Credit) == true,
                    q => q.OrderBy(row => CosmicQueryMetadata.Value<long>(row, LedgerKeys.CreatedAtUtc)).ThenBy(row => CosmicQueryMetadata.Value<string>(row, LedgerKeys.Id)).Take(500), 500, token: ct)
                : await session.FindAsync(LedgerKinds.OverageAdjustments, row => CosmicQueryMetadata.Value<string>(row, LedgerKeys.UserId) == userId &&
                    CosmicQueryMetadata.Value<string>(row, LedgerKeys.Month) == month && CosmicQueryMetadata.Value<string>(row, LedgerKeys.BillingStatementId) == "",
                    q => q.OrderBy(row => CosmicQueryMetadata.Value<long>(row, LedgerKeys.CreatedAtUtc)).ThenBy(row => CosmicQueryMetadata.Value<string>(row, LedgerKeys.Id)).Take(500), 500, token: ct);
            if (operations.Count == 0 && adjustments.Count == 0) return null;
            var terms = operations.Select(x => x.PersonalOverageChargeTerms).Concat(adjustments.Select(x => x.PersonalOverageChargeTerms)).ToArray();
            var payers = await ReadPersonalPayersAsync(session, userId, terms, ct);
            var anchor = payers[terms[0].ConsentId];
            bool SameAccount(PersonalOverageChargeTerms item) => payers[item.ConsentId].CustomerId == anchor.CustomerId;
            operations = operations.Where(x => SameAccount(x.PersonalOverageChargeTerms)).ToList();
            adjustments = adjustments.Where(x => SameAccount(x.PersonalOverageChargeTerms)).ToList();
            foreach (var operation in operations) ValidatePersonalChargeBinding(operation);
            // Legacy totals must not be silently assigned to a newly proved original account.
            var sameMonth = await session.FindAsync(LedgerKinds.OverageStatements, row => CosmicQueryMetadata.Value<string>(row, LedgerKeys.UserId) == userId &&
                CosmicQueryMetadata.Value<string>(row, LedgerKeys.Month) == month, track: false, token: ct);
            if (sameMonth.Any(x => x.Scope != OverageScope || x.AppId != null || x.PayerAvatarId != null ||
                string.IsNullOrEmpty(x.StripeCustomerId) || string.IsNullOrEmpty(x.StripeSubscriptionId) ||
                x.PersonalConsentIds == null || x.PersonalConsentIds.Length == 0))
                throw new SubscriptionUsageConflictException("PERSONAL_STATEMENT_LEGACY_REVIEW_REQUIRED: Earlier statements lack original personal consent binding.");
            var sources = new List<PaidOverageStatement>();
            foreach (var sourceId in adjustments.Select(x => x.SourceStatementId).Distinct(StringComparer.Ordinal))
                if (await session.GetAsync(LedgerKinds.OverageStatements, sourceId, ct) is { } sourceStatement) sources.Add(sourceStatement);
            var corrected = new List<SubscriptionUsageEvent>();
            foreach (var correctedId in adjustments.Select(x => x.SourceOperationId).Distinct(StringComparer.Ordinal))
                if (await session.GetAsync(LedgerKinds.UsageEvents, correctedId, ct) is { } correctedOperation) corrected.Add(correctedOperation);
            foreach (var adjustment in adjustments) {
                var source = sources.SingleOrDefault(x => x.Id == adjustment.SourceStatementId);
                var operation = corrected.SingleOrDefault(x => x.OperationId == adjustment.SourceOperationId);
                if (adjustment.Scope != OverageScope || source == null || source.Scope != OverageScope || source.UserId != userId ||
                    source.AppId != null || source.PayerAvatarId != null || source.Month != month || source.StripeCustomerId != anchor.CustomerId ||
                    source.PersonalConsentIds == null || !source.PersonalConsentIds.Contains(adjustment.PersonalOverageChargeTerms.ConsentId, StringComparer.Ordinal) ||
                    source.OperationIds == null || !source.OperationIds.Contains(adjustment.SourceOperationId, StringComparer.Ordinal) ||
                    operation == null || operation.UserId != userId || operation.BillingStatementId != source.Id ||
                    operation.PersonalOverageChargeTerms?.ConsentId != adjustment.PersonalOverageChargeTerms.ConsentId)
                    throw new SubscriptionUsageConflictException("PERSONAL_STATEMENT_ADJUSTMENT_CONFLICT: Adjustment does not belong to its original account, operation and statement.");
            }
            // Nonempty preparations serialize with settings/reservations. Corrections also write each allocated event below.
            subscriber.AuthorizationVersion = checked(subscriber.AuthorizationVersion + 1);
            session.Replace(LedgerKinds.Subscriptions, subscriber);
            decimal requests = operations.Sum(x => x.SettledRequestOverageUsd);
            decimal ai = checked(operations.Sum(x => x.SettledAiOverageUsd + x.PersonalAiCorrectionUsd) + adjustments.Sum(x => x.AmountUsd));
            string anchorCustomer = anchor.CustomerId, scope = OverageScope;
            var prior = await session.FindAsync(LedgerKinds.OverageStatements, row => CosmicQueryMetadata.Value<string>(row, LedgerKeys.UserId) == userId &&
                CosmicQueryMetadata.Value<string>(row, LedgerKeys.Scope) == scope && CosmicQueryMetadata.Value<string>(row, LedgerKeys.Month) == month &&
                CosmicQueryMetadata.Value<string>(row, LedgerKeys.AppId) == "" && CosmicQueryMetadata.Value<string>(row, LedgerKeys.PayerAvatarId) == "" &&
                CosmicQueryMetadata.Value<string>(row, LedgerKeys.StripeCustomerId) == anchorCustomer, track: false, token: ct);
            var cumulative = checked(prior.Sum(x => x.RequestChargesUsd) + prior.Sum(x => x.AiChargesUsd) + requests + ai);
            if (cumulative < 0) throw new SubscriptionUsageConflictException("PERSONAL_STATEMENT_CHARGE_INVALID: Original account liability cannot be negative.");
            var cents = checked(PaidOveragePricing.MinorUnits(cumulative) - prior.Sum(x => x.AmountMinorUsd));
            var selectedTerms = operations.Select(x => x.PersonalOverageChargeTerms).Concat(adjustments.Select(x => x.PersonalOverageChargeTerms)).ToArray();
            var now = _time.GetUtcNow().UtcDateTime;
            var statement = new PaidOverageStatement {
                Id = id, UserId = userId, Scope = OverageScope, Month = month, CreditsOnly = creditsOnly,
                StripeCustomerId = anchor.CustomerId, StripeSubscriptionId = anchor.SubscriptionId,
                PersonalConsentIds = selectedTerms.Select(x => x.ConsentId).Distinct(StringComparer.Ordinal).OrderBy(x => x, StringComparer.Ordinal).ToArray(),
                PricingVersions = selectedTerms.Select(x => x.PricingVersion).Distinct(StringComparer.Ordinal).OrderBy(x => x, StringComparer.Ordinal).ToArray(),
                OperationIds = operations.Select(x => x.OperationId).ToArray(), AdjustmentIds = adjustments.Select(x => x.Id).ToArray(),
                RequestChargesUsd = requests, AiChargesUsd = ai, AmountMinorUsd = cents,
                CreatedAtUtc = now, UpdatedAtUtc = now, NextAttemptAtUtc = now
            };
            session.Insert(LedgerKinds.OverageStatements, statement);
            foreach (var operation in operations) {
                if (operation.BillingStatementId != null) throw new SubscriptionUsageConflictException("PERSONAL_STATEMENT_ALLOCATION_CONFLICT: Operation allocation changed.");
                operation.BillingStatementId = id;
                operation.PersonalChargeVersion = checked(operation.PersonalChargeVersion + 1);
                session.Replace(LedgerKinds.UsageEvents, operation);
            }
            foreach (var adjustment in adjustments) {
                if (adjustment.BillingStatementId != null) throw new SubscriptionUsageConflictException("PERSONAL_STATEMENT_ALLOCATION_CONFLICT: Adjustment allocation changed.");
                adjustment.BillingStatementId = id;
                session.Replace(LedgerKinds.OverageAdjustments, adjustment);
            }
            session.Insert(LedgerKinds.BillingAudit, Evidence("overage-statement:" + id, "overage-statement", userId, now, JsonSerializer.Serialize(statement)));
            return statement;
        }, token);
    }
}
