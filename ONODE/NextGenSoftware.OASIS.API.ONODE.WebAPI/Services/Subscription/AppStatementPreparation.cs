using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Security.Cryptography;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using NextGenSoftware.OASIS.API.Core.Queries;
using NextGenSoftware.OASIS.API.ONODE.WebAPI.Services.Subscription.Ledger;

namespace NextGenSoftware.OASIS.API.ONODE.WebAPI.Services.Subscription;

public sealed partial class MongoSubscriptionUsageRepository
{
    private sealed record FrozenAppPayer(string AvatarId, string CustomerId, string SubscriptionId);

    private static FrozenAppPayer ReadOriginalAppPayer(LedgerDocument document, AppRequestChargeTerms terms, string appId)
    {
        if (terms == null || terms.AppId != appId || terms.Currency != "USD" ||
            !Guid.TryParseExact(terms.ConsentId, "D", out var consentId) || consentId == Guid.Empty ||
            string.IsNullOrWhiteSpace(terms.PricingVersion) || terms.PricingSha256?.Length != 64 ||
            !terms.PricingSha256.All(c => c is >= '0' and <= '9' or >= 'a' and <= 'f') ||
            terms.RatePerRequestUsd <= 0 || terms.RatePerRequestUsd > 1 || terms.MonthlyCapUsd < 0.5m ||
            terms.MonthlyCapUsd > 1000000m || decimal.Round(terms.MonthlyCapUsd, 2) != terms.MonthlyCapUsd ||
            document == null || document.Kind != "app-payg-settings-changed" ||
            document.Text("UserId") != PoolSubject(appId))
            throw new SubscriptionUsageConflictException("APP_STATEMENT_CONSENT_REQUIRED: Original app terms and protected consent evidence are required.");
        var envelope = JsonSerializer.Deserialize<AppBillingConsentAudit>(document.Text("PayloadJson"));
        var original = envelope?.Settings;
        if (envelope?.AppId != appId || original == null || !original.Enabled || original.ConsentSchemaVersion != 1 ||
            original.ConsentId != terms.ConsentId || original.PricingVersion != terms.PricingVersion ||
            original.PricingSha256 != terms.PricingSha256 || original.Currency != terms.Currency ||
            original.RatePerRequestUsd != terms.RatePerRequestUsd || original.MonthlyCapUsd != terms.MonthlyCapUsd ||
            !Guid.TryParseExact(original.BillingAvatarId, "D", out var payerId) || payerId == Guid.Empty ||
            envelope.Actor != original.BillingAvatarId || original.ConsentBy != original.BillingAvatarId ||
            !original.ConsentAtUtc.HasValue || !original.PaymentVerifiedAtUtc.HasValue ||
            original.PaymentVerifiedAtUtc > original.ConsentAtUtc ||
            original.ConsentAtUtc.Value - original.PaymentVerifiedAtUtc.Value > TimeSpan.FromMinutes(5) ||
            original.BillingAuthorizationVersion <= 0 || string.IsNullOrWhiteSpace(original.VerifiedStripeCustomerId) ||
            string.IsNullOrWhiteSpace(original.VerifiedStripeSubscriptionId))
            throw new SubscriptionUsageConflictException("APP_STATEMENT_CONSENT_CONFLICT: Original consent does not authorize these frozen terms and payer.");
        return new(original.BillingAvatarId, original.VerifiedStripeCustomerId, original.VerifiedStripeSubscriptionId);
    }

    /// <summary>Owner-triggered allocation shares the worker's immutable accounting transaction.</summary>
    public Task<PaidOverageStatement> PrepareAppStatementForOwnerAsync(string appId, string month, string requestKey,
        string actor, bool administrator, CancellationToken token = default)
    {
        if (!Guid.TryParseExact(actor, "D", out var avatar) || avatar == Guid.Empty)
            throw new UnauthorizedAccessException("An authenticated avatar is required.");
        if (!Guid.TryParseExact(requestKey, "D", out var key) || key == Guid.Empty)
            throw new ArgumentException("A unique billing request UUID is required.");
        return PrepareAppStatementAsync(appId, month, requestKey, false, token, avatar.ToString("D"), administrator);
    }

    /// <summary>Recover collection of a previously allocated statement without allocating new usage.</summary>
    public Task<PaidOverageStatement> GetAppStatementForOwnerAsync(string appId, string statementId,
        string actor, bool administrator, CancellationToken token = default)
    {
        AppAccountRules.ValidateAppId(appId);
        if (!Guid.TryParseExact(actor, "D", out var avatar) || avatar == Guid.Empty)
            throw new UnauthorizedAccessException("An authenticated avatar is required.");
        if (statementId == null || statementId.Length != 69 || !statementId.StartsWith("ovga_", StringComparison.Ordinal) ||
            !statementId.AsSpan(5).ToString().All(c => c is >= '0' and <= '9' or >= 'a' and <= 'f'))
            throw new ArgumentException("A valid app statement identity is required.");
        return TransactAsync(async (session, ct) => {
            var app = await session.GetAsync(LedgerKinds.AppAccounts, appId, ct);
            RequireAppStatementOwner(app, avatar.ToString("D"), administrator);
            var statement = await session.GetAsync(LedgerKinds.OverageStatements, statementId, ct);
            return statement != null && statement.AppId == appId && statement.UserId == PoolSubject(appId) && statement.Scope == OverageScope
                ? statement : throw new KeyNotFoundException("The app billing statement was not found.");
        }, token);
    }

    private static void RequireAppStatementOwner(AppAccountRecord app, string actor, bool administrator)
    {
        if (actor != null && !administrator && !(app?.OwnerAvatarIds?.Contains(actor, StringComparer.OrdinalIgnoreCase) ?? false))
            throw new UnauthorizedAccessException("Only an app owner or approved administrator may prepare app billing.");
        if (app == null) throw new KeyNotFoundException("The app billing account was not found.");
    }

    private Task<PaidOverageStatement> PrepareAppStatementAsync(string appId, string month, string requestKey, bool creditsOnly,
        CancellationToken token, string actor = null, bool administrator = false)
    {
        AppAccountRules.ValidateAppId(appId);
        if (string.IsNullOrWhiteSpace(requestKey) || requestKey.Length > 200)
            throw new ArgumentException("An app billing request identity is required.");
        var start = MonthStart(month); var end = start.AddMonths(1);
        if (start > _time.GetUtcNow().UtcDateTime) throw new ArgumentException("Future usage cannot be invoiced.");
        long startTicks = LedgerFields.Ticks(start), endTicks = LedgerFields.Ticks(end);
        var subject = PoolSubject(appId);
        var id = "ovga_" + Convert.ToHexStringLower(SHA256.HashData(JsonSerializer.SerializeToUtf8Bytes(new {
            Scope = OverageScope, Subject = subject, Month = month, RequestKey = requestKey
        })));
        return TransactAsync(async (session, ct) => {
            await EnsureOpeningBalanceAsync(session, ct);
            var app = await session.GetAsync(LedgerKinds.AppAccounts, appId, ct);
            // Check every attempt, including idempotent replay, before exposing an existing statement.
            RequireAppStatementOwner(app, actor, administrator);
            var existing = await session.GetAsync(LedgerKinds.OverageStatements, id, ct);
            if (existing != null) {
                if (existing.AppId != appId || existing.Scope != OverageScope || existing.CreditsOnly != creditsOnly)
                    throw new SubscriptionUsageConflictException("APP_STATEMENT_REQUEST_CONFLICT: Billing request identity was reused with different preparation intent.");
                return existing;
            }
            var operations = creditsOnly ? new List<SubscriptionUsageEvent>() : await session.FindAsync(LedgerKinds.UsageEvents,
                row => CosmicQueryMetadata.Value<string>(row, LedgerKeys.PooledAppId) == appId &&
                    CosmicQueryMetadata.Value<long>(row, LedgerKeys.AuthorizedAtUtc) >= startTicks && CosmicQueryMetadata.Value<long>(row, LedgerKeys.AuthorizedAtUtc) < endTicks &&
                    CosmicQueryMetadata.Value<string>(row, LedgerKeys.Status) == "settled" && CosmicQueryMetadata.Value<string>(row, LedgerKeys.AppBillingStatementId) == "" &&
                    CosmicQueryMetadata.Value<bool>(row, LedgerKeys.AppRequestCharge) == true,
                q => q.OrderBy(row => CosmicQueryMetadata.Value<long>(row, LedgerKeys.AuthorizedAtUtc)).ThenBy(row => CosmicQueryMetadata.Value<string>(row, LedgerKeys.OperationId)).Take(500),
                500, token: ct);
            var adjustments = creditsOnly
                ? await session.FindAsync(LedgerKinds.OverageAdjustments, row => CosmicQueryMetadata.Value<string>(row, LedgerKeys.UserId) == subject &&
                    CosmicQueryMetadata.Value<string>(row, LedgerKeys.Month) == month && CosmicQueryMetadata.Value<string>(row, LedgerKeys.BillingStatementId) == "" &&
                    CosmicQueryMetadata.Value<bool>(row, LedgerKeys.Credit) == true,
                    q => q.OrderBy(row => CosmicQueryMetadata.Value<long>(row, LedgerKeys.CreatedAtUtc)).ThenBy(row => CosmicQueryMetadata.Value<string>(row, LedgerKeys.Id)).Take(500), 500, token: ct)
                : await session.FindAsync(LedgerKinds.OverageAdjustments, row => CosmicQueryMetadata.Value<string>(row, LedgerKeys.UserId) == subject &&
                    CosmicQueryMetadata.Value<string>(row, LedgerKeys.Month) == month && CosmicQueryMetadata.Value<string>(row, LedgerKeys.BillingStatementId) == "",
                    q => q.OrderBy(row => CosmicQueryMetadata.Value<long>(row, LedgerKeys.CreatedAtUtc)).ThenBy(row => CosmicQueryMetadata.Value<string>(row, LedgerKeys.Id)).Take(500), 500, token: ct);
            if (operations.Count == 0 && adjustments.Count == 0) return null;
            var terms = operations.Select(x => x.AppRequestChargeTerms).Concat(adjustments.Select(x => x.AppRequestChargeTerms)).ToArray();
            if (terms.Any(x => x == null)) throw new SubscriptionUsageConflictException("APP_STATEMENT_CONSENT_REQUIRED: App entries lack original terms.");
            var consentIds = terms.Select(x => x.ConsentId).Distinct(StringComparer.Ordinal).ToArray();
            var evidence = new Dictionary<string, LedgerDocument>(StringComparer.Ordinal);
            foreach (var consentId in consentIds) {
                var evidenceId = AppConsentAuditId(consentId);
                var document = await session.GetAsync(LedgerKinds.BillingAudit, evidenceId, ct);
                if (document != null) evidence[evidenceId] = document;
            }
            var payers = new Dictionary<string, FrozenAppPayer>(StringComparer.Ordinal);
            foreach (var item in terms) {
                evidence.TryGetValue(AppConsentAuditId(item.ConsentId), out var original);
                var payer = ReadOriginalAppPayer(original, item, appId);
                if (payers.TryGetValue(item.ConsentId, out var priorStatements) && priorStatements != payer)
                    throw new SubscriptionUsageConflictException("APP_STATEMENT_CONSENT_CONFLICT: One consent has inconsistent payer evidence.");
                payers[item.ConsentId] = payer;
            }
            var anchor = payers[terms[0].ConsentId];
            // Billing currency rounds per original customer account, including subscription changes.
            bool SameAccount(AppRequestChargeTerms item) => payers[item.ConsentId].AvatarId == anchor.AvatarId && payers[item.ConsentId].CustomerId == anchor.CustomerId;
            operations = operations.Where(x => SameAccount(x.AppRequestChargeTerms)).ToList();
            adjustments = adjustments.Where(x => SameAccount(x.AppRequestChargeTerms)).ToList();
            foreach (var operation in operations) {
                BoundPoolSubject(operation); ValidateAppRequestChargeBinding(operation);
                if (operation.AppRequestChargeTerms.AppPlanId != operation.PooledAppPlanId ||
                    operation.SettledAppRequestOverageUsd > operation.ReservedAppRequestOverageUsd)
                    throw new SubscriptionUsageConflictException("APP_STATEMENT_CHARGE_INVALID: Original settled app charge exceeds its binding.");
            }
            // This fence serializes concurrent app preparations, without writing on empty polls.
            app.AuthorizationVersion = checked(app.AuthorizationVersion + 1);
            session.Replace(LedgerKinds.AppAccounts, app);
            // Detect unresolved legacy billing identity before calculating any new liability.
            var sameMonth = await session.FindAsync(LedgerKinds.OverageStatements, row => CosmicQueryMetadata.Value<string>(row, LedgerKeys.UserId) == subject &&
                CosmicQueryMetadata.Value<string>(row, LedgerKeys.Month) == month, track: false, token: ct);
            if (sameMonth.Any(x => x.AppId != appId || x.Scope != OverageScope || !Guid.TryParseExact(x.PayerAvatarId, "D", out _) ||
                string.IsNullOrEmpty(x.StripeCustomerId) || string.IsNullOrEmpty(x.StripeSubscriptionId) ||
                x.AppConsentIds == null || x.AppConsentIds.Length == 0 || x.AiChargesUsd != 0))
                throw new SubscriptionUsageConflictException("APP_STATEMENT_LEGACY_REVIEW_REQUIRED: Existing app statements lack immutable billing identity or terms.");
            var sources = new List<PaidOverageStatement>();
            foreach (var sourceId in adjustments.Select(x => x.SourceStatementId).Distinct(StringComparer.Ordinal))
                if (await session.GetAsync(LedgerKinds.OverageStatements, sourceId, ct) is { } source) sources.Add(source);
            foreach (var adjustment in adjustments) {
                var source = sources.SingleOrDefault(x => x.Id == adjustment.SourceStatementId);
                if (adjustment.Scope != OverageScope || source == null || source.Scope != OverageScope || source.AppId != appId ||
                    source.UserId != subject || source.Month != month || source.PayerAvatarId != anchor.AvatarId ||
                    source.StripeCustomerId != anchor.CustomerId || source.AppConsentIds == null || source.OperationIds == null ||
                    !source.AppConsentIds.Contains(adjustment.AppRequestChargeTerms.ConsentId, StringComparer.Ordinal) ||
                    !source.OperationIds.Contains(adjustment.SourceOperationId, StringComparer.Ordinal))
                    throw new SubscriptionUsageConflictException("APP_STATEMENT_ADJUSTMENT_CONFLICT: Credit/debit does not belong to the original app/payer/operation statement.");
            }
            var operationIds = operations.Select(x => x.OperationId).ToArray();
            var corrections = new Dictionary<string, decimal>(StringComparer.Ordinal);
            foreach (var row in await AuditForOperationsAsync(session, operationIds, "correction", ct))
                corrections[row.OperationId] = corrections.GetValueOrDefault(row.OperationId) + row.SettledAppRequestOverageDeltaUsd;
            decimal requests = 0;
            foreach (var operation in operations) {
                var net = checked(operation.SettledAppRequestOverageUsd + corrections.GetValueOrDefault(operation.OperationId));
                if (net < 0 || net > operation.SettledAppRequestOverageUsd)
                    throw new SubscriptionUsageConflictException("APP_STATEMENT_CHARGE_INVALID: Audited app corrections exceed the original charge.");
                requests = checked(requests + net);
            }
            requests = checked(requests + adjustments.Sum(x => x.AmountUsd));
            // Fold the immutable history of this original payer and month (every prior pay-now invoice).
            string anchorAvatar = anchor.AvatarId, anchorCustomer = anchor.CustomerId, scope = OverageScope;
            var prior = await session.FindAsync(LedgerKinds.OverageStatements, row => CosmicQueryMetadata.Value<string>(row, LedgerKeys.Scope) == scope &&
                CosmicQueryMetadata.Value<string>(row, LedgerKeys.AppId) == appId && CosmicQueryMetadata.Value<string>(row, LedgerKeys.Month) == month &&
                CosmicQueryMetadata.Value<string>(row, LedgerKeys.PayerAvatarId) == anchorAvatar && CosmicQueryMetadata.Value<string>(row, LedgerKeys.StripeCustomerId) == anchorCustomer,
                track: false, token: ct);
            var cumulative = checked(prior.Sum(x => x.RequestChargesUsd) + requests);
            if (cumulative < 0) throw new SubscriptionUsageConflictException("APP_STATEMENT_CHARGE_INVALID: Cumulative customer liability is negative.");
            // Round cumulatively across consent/price/subscription changes for this original customer.
            var cents = checked(PaidOveragePricing.MinorUnits(cumulative) - prior.Sum(x => x.AmountMinorUsd));
            var selectedTerms = operations.Select(x => x.AppRequestChargeTerms).Concat(adjustments.Select(x => x.AppRequestChargeTerms)).ToArray();
            var now = _time.GetUtcNow().UtcDateTime;
            var statement = new PaidOverageStatement {
                Id = id, UserId = subject, AppId = appId, PayerAvatarId = anchor.AvatarId, Month = month, Scope = OverageScope, CreditsOnly = creditsOnly,
                StripeCustomerId = anchor.CustomerId, StripeSubscriptionId = anchor.SubscriptionId,
                AppConsentIds = selectedTerms.Select(x => x.ConsentId).Distinct(StringComparer.Ordinal).OrderBy(x => x, StringComparer.Ordinal).ToArray(),
                PricingVersions = selectedTerms.Select(x => x.PricingVersion).Distinct(StringComparer.Ordinal).OrderBy(x => x, StringComparer.Ordinal).ToArray(),
                RequestChargesUsd = requests, AiChargesUsd = 0, AmountMinorUsd = cents, OperationIds = operationIds,
                AdjustmentIds = adjustments.Select(x => x.Id).ToArray(), CreatedAtUtc = now, UpdatedAtUtc = now, NextAttemptAtUtc = now
            };
            session.Insert(LedgerKinds.OverageStatements, statement);
            foreach (var operation in operations) {
                if (operation.AppBillingStatementId != null) throw new SubscriptionUsageConflictException("APP_STATEMENT_ALLOCATION_CONFLICT: Operation allocation changed.");
                operation.AppBillingStatementId = id;
                operation.AppChargeVersion = checked(operation.AppChargeVersion + 1);
                session.Replace(LedgerKinds.UsageEvents, operation);
            }
            foreach (var adjustment in adjustments) {
                if (adjustment.BillingStatementId != null) throw new SubscriptionUsageConflictException("APP_STATEMENT_ALLOCATION_CONFLICT: Adjustment allocation changed.");
                adjustment.BillingStatementId = id;
                session.Replace(LedgerKinds.OverageAdjustments, adjustment);
            }
            session.Insert(LedgerKinds.BillingAudit, Evidence("app-overage-statement:" + id, "app-overage-statement", subject, now,
                JsonSerializer.Serialize(statement), ("Actor", actor)));
            return statement;
        }, token);
    }
}
