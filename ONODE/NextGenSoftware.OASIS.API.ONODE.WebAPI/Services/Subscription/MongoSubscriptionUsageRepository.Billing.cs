using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using NextGenSoftware.OASIS.API.Core.Queries;
using NextGenSoftware.OASIS.API.ONODE.WebAPI.Services.Subscription.Ledger;

namespace NextGenSoftware.OASIS.API.ONODE.WebAPI.Services.Subscription
{
    public sealed partial class MongoSubscriptionUsageRepository : ISubscriptionBillingRepository
    {
        /// <summary>A billing audit/evidence row (id, kind, avatar, time, optional payload and extra fields).</summary>
        private static LedgerDocument Evidence(string id, string kind, string userId, DateTime occurredAtUtc, string payloadJson = null,
            params (string Name, object Value)[] more)
        {
            var document = LedgerDocument.Create(id, kind, ("UserId", userId), ("OccurredAtUtc", occurredAtUtc));
            if (payloadJson != null) document.Set("PayloadJson", payloadJson);
            foreach (var (name, value) in more) document.Set(name, value);
            return document;
        }

        public Task<SubscriptionRecord> GetSubscriptionAsync(string userId, CancellationToken cancellationToken = default) =>
            ReadAsync((session, ct) => session.GetAsync(LedgerKinds.Subscriptions, userId, ct), cancellationToken);

        public Task<SubscriptionRecord> FindSubscriptionAsync(string stripeId, bool customer, CancellationToken cancellationToken = default) =>
            ReadAsync((session, ct) => customer
                ? session.FirstOrDefaultAsync(LedgerKinds.Subscriptions, row => CosmicQueryMetadata.Value<string>(row, LedgerKeys.StripeCustomerId) == stripeId, track: false, token: ct)
                : session.FirstOrDefaultAsync(LedgerKinds.Subscriptions, row => CosmicQueryMetadata.Value<string>(row, LedgerKeys.StripeSubscriptionId) == stripeId, track: false, token: ct),
                cancellationToken);

        public Task SaveSubscriptionAsync(SubscriptionRecord record, CancellationToken cancellationToken = default)
        {
            ValidateSubscription(record);
            if (!record.IsBillingAdmissionOpen) throw new ArgumentException("Closure state is managed by the account closure protocol.");
            if (record.PlanId != "free" || record.StripeSubscriptionId != null)
                throw new ArgumentException("Paid subscription state must arrive through the authenticated Stripe event protocol.");
            // The ledger may rerun the whole callback after a lost race. Keep the
            // request immutable and create each attempt's working state from it.
            string requestJson = JsonSerializer.Serialize(record);
            return TransactAsync(async (session, ct) =>
            {
                await EnsureOpeningBalanceAsync(session, ct);
                var candidate = JsonSerializer.Deserialize<SubscriptionRecord>(requestJson);
                var existing = await session.GetAsync(LedgerKinds.Subscriptions, candidate.UserId, ct);
                if (existing?.IsBillingAdmissionOpen == false)
                    throw new SubscriptionUsageConflictException("Billing admission is closed for this account.");
                if (existing?.PlanId == "free" && existing.Status is "active" or "free") return true;
                if (existing?.StripeSubscriptionId != null && existing.PlanId != "free" && existing.Status is "active" or "trialing")
                    throw new SubscriptionUsageConflictException("An active Stripe subscription can only be changed by its canonical Stripe state; cancel it before activating a free plan.");
                candidate.UpdatedAt = _time.GetUtcNow().UtcDateTime;
                candidate.FreePlanActivatedAtUtc = candidate.UpdatedAt;
                candidate.StripeCustomerId = existing?.StripeCustomerId;
                candidate.StripeSubscriptionId = existing?.StripeSubscriptionId;
                candidate.StripeSubscriptionCreatedAtUtc = existing?.StripeSubscriptionCreatedAtUtc;
                candidate.AuthorizationVersion = existing?.AuthorizationVersion ?? 0;
                candidate.LeaseVersion = existing?.LeaseVersion ?? 0;
                candidate.CreatedAt = existing?.CreatedAt ?? candidate.CreatedAt;
                candidate.OveragePaymentBlocked = existing?.OveragePaymentBlocked ?? false;
                candidate.PaidOverageConsentId=existing?.PaidOverageConsentId;
                candidate.PaidOverageConsentSchemaVersion=existing?.PaidOverageConsentSchemaVersion ?? 0;
                candidate.PaidOverageConsentPlanId=existing?.PaidOverageConsentPlanId;
                candidate.PaidOverageConsentPreferenceVersion=existing?.PaidOverageConsentPreferenceVersion ?? 0;
                candidate.PaidOveragePreferenceVersion=checked((existing?.PaidOveragePreferenceVersion ?? 0)+1);
                candidate.PayAsYouGoEnabled = false;
                await session.PutAsync(LedgerKinds.Subscriptions, candidate, ct);
                session.Insert(LedgerKinds.BillingAudit, Evidence(Guid.NewGuid().ToString(), "free-plan-activation", candidate.UserId,
                    candidate.UpdatedAt, JsonSerializer.Serialize(candidate)));
                return true;
            }, cancellationToken);
        }

        public Task SetPaidOverageConsentAsync(string userId,PersonalBillingPayerSnapshot verifiedPayer,string pricingVersion,string pricingSha256,decimal monthlyLimitUsd,CancellationToken cancellationToken=default)
        {
            var consentId=Guid.NewGuid().ToString("D");
            return TransactAsync(async(session,ct)=>
            {
                await EnsureOpeningBalanceAsync(session,ct);
                if(monthlyLimitUsd<0.50m || monthlyLimitUsd>1000000m || monthlyLimitUsd!=Math.Round(monthlyLimitUsd,2))throw new ArgumentException("Choose a monthly USD overage cap between 0.50 and 1,000,000.");
                var pricing=_overagePricing ?? PaidOveragePricing.Load();
                if(pricing.Version!=pricingVersion || pricing.PricingSha256!=pricingSha256)throw new SubscriptionUsageConflictException("Overage terms changed; review the current published version.");
                var record=await session.GetAsync(LedgerKinds.Subscriptions,userId,ct)
                    ?? throw new KeyNotFoundException("An active paid subscription is required.");
                PaidOverageConsentRules.RequireNoFailedPayment(record);
                var now=PersonalChargeConsent.CanonicalUtc(_time.GetUtcNow().UtcDateTime);
                if(!Guid.TryParseExact(userId,"D",out var avatar) || avatar==Guid.Empty || verifiedPayer==null ||
                    verifiedPayer.UserId!=userId || verifiedPayer.PlanId!=record.PlanId ||
                    verifiedPayer.PreferenceVersion!=record.PaidOveragePreferenceVersion ||
                    verifiedPayer.CustomerId!=record.StripeCustomerId || verifiedPayer.SubscriptionId!=record.StripeSubscriptionId ||
                    verifiedPayer.VerifiedAtUtc.Kind!=DateTimeKind.Utc || verifiedPayer.VerifiedAtUtc>now ||
                    now-verifiedPayer.VerifiedAtUtc>TimeSpan.FromMinutes(5) ||
                    record.Status is not ("active" or "trialing") || !record.IsActiveAt(now) ||
                    string.IsNullOrWhiteSpace(record.StripeCustomerId) || string.IsNullOrWhiteSpace(record.StripeSubscriptionId))
                    throw new SubscriptionUsageConflictException("The verified paid subscription changed; refresh billing before accepting overages.");
                pricing.Rate(record.PlanId);
                var aggregate=await LoadAggregateAsync(session,userId,_time.GetUtcNow().UtcDateTime,ct);
                if(monthlyLimitUsd<aggregate.ReservedOverageUsd+aggregate.SettledOverageUsd)
                    throw new SubscriptionUsageConflictException("The spending cap cannot be below already charged or reserved exposure.");
                record.PayAsYouGoEnabled=true;record.PaidOverageTermsVersion=pricing.Version;record.PaidOverageTermsSha256=pricing.PricingSha256;
                record.PaidOverageTermsAcceptedAtUtc=now;record.MonthlyOverageLimitUsd=monthlyLimitUsd;
                record.PaidOveragePreferenceVersion=checked(record.PaidOveragePreferenceVersion+1);
                record.PaidOverageConsentPreferenceVersion=record.PaidOveragePreferenceVersion;
                record.PaidOverageConsentId=consentId;record.PaidOverageConsentSchemaVersion=1;record.PaidOverageConsentPlanId=record.PlanId;
                var terms=new PersonalOverageChargeTerms {ConsentSchemaVersion=1,ConsentId=consentId,UserId=userId,PlanId=record.PlanId,
                    PreferenceVersion=record.PaidOverageConsentPreferenceVersion,PricingVersion=pricing.Version,
                    PricingSha256=pricing.PricingSha256,Currency=pricing.Currency,RatePerRequestUsd=pricing.Rate(record.PlanId),
                    MonthlyCapUsd=monthlyLimitUsd,AcceptedAtUtc=now};
                record.UpdatedAt=now;
                session.Replace(LedgerKinds.Subscriptions,record);
                session.Insert(LedgerKinds.BillingAudit,Evidence(PersonalChargeConsent.AuditId(consentId),"overage-consent",userId,now,
                    JsonSerializer.Serialize(new PersonalChargeConsentAudit {
                        UserId=userId,Actor=userId,Terms=terms,VerifiedPayer=verifiedPayer})));
                return true;
            },cancellationToken);
        }

        public Task SetPayAsYouGoAsync(string userId, bool enabled, CancellationToken cancellationToken = default) =>
            TransactAsync(async (session, ct) =>
            {
                await EnsureOpeningBalanceAsync(session, ct);
                var existing = await session.GetAsync(LedgerKinds.Subscriptions, userId, ct)
                    ?? throw new KeyNotFoundException("A subscription is required before changing billing preferences.");
                if(enabled)
                {
                    if(existing.PayAsYouGoEnabled && PersonalChargeConsent.HasCurrentTerms(existing,_overagePricing ?? PaidOveragePricing.Load()))return true;
                    throw new SubscriptionUsageConflictException("Fresh verified consent is required to enable personal overages.");
                }
                existing.PaidOveragePreferenceVersion=checked(existing.PaidOveragePreferenceVersion+1);
                existing.PayAsYouGoEnabled = enabled; existing.UpdatedAt = _time.GetUtcNow().UtcDateTime;
                session.Replace(LedgerKinds.Subscriptions, existing);
                session.Insert(LedgerKinds.BillingAudit, Evidence(Guid.NewGuid().ToString(), "billing-preference", userId, existing.UpdatedAt,
                    JsonSerializer.Serialize(new { PayAsYouGoEnabled = enabled })));
                return true;
            }, cancellationToken);

        public Task<List<OrderRecord>> GetOrdersAsync(string userId, CancellationToken cancellationToken = default) =>
            ReadAsync((session, ct) => session.FindAsync(LedgerKinds.Orders,
                row => CosmicQueryMetadata.Value<string>(row, LedgerKeys.UserId) == userId,
                q => q.OrderByDescending(row => CosmicQueryMetadata.Value<long>(row, LedgerKeys.CreatedAt))
                    .ThenByDescending(row => CosmicQueryMetadata.Value<string>(row, LedgerKeys.Id)),
                track: false, token: ct), cancellationToken);

        public Task AddOrderAsync(OrderRecord order, CancellationToken cancellationToken = default) =>
            TransactAsync(async (session, ct) => { await EnsureOpeningBalanceAsync(session, ct); await InsertInvoiceAsync(session, order, ct); return true; }, cancellationToken);

        private async Task InsertInvoiceAsync(LedgerSession session, OrderRecord invoice, CancellationToken ct)
        {
            if (invoice == null || !Guid.TryParseExact(invoice.UserId, "D", out _) || string.IsNullOrWhiteSpace(invoice.StripeInvoiceId) ||
                !invoice.StripeInvoiceId.StartsWith("in_", StringComparison.Ordinal) || invoice.Amount < 0 || string.IsNullOrWhiteSpace(invoice.Currency))
                throw new ArgumentException("A measured Stripe invoice, avatar id, nonnegative amount and currency are required.");
            var existing = await session.GetAsync(LedgerKinds.Orders, invoice.StripeInvoiceId, ct);
            if (existing != null)
            {
                if (existing.UserId != invoice.UserId || existing.Amount != invoice.Amount || existing.Currency != invoice.Currency || existing.Status != invoice.Status)
                    throw new SubscriptionUsageConflictException("Invoice id was already recorded with a different owner, amount, currency or payment status.");
                return;
            }
            var stored = JsonSerializer.Deserialize<OrderRecord>(JsonSerializer.Serialize(invoice));
            stored.Id = invoice.StripeInvoiceId;
            session.Insert(LedgerKinds.Orders, stored);
            session.Insert(LedgerKinds.BillingAudit, Evidence("invoice:" + invoice.StripeInvoiceId, "invoice-paid", invoice.UserId,
                _time.GetUtcNow().UtcDateTime, JsonSerializer.Serialize(invoice)));
        }

        public Task<bool> ApplyStripeEventAsync(string eventId, string sourceFingerprint, string userId, DateTime eventCreatedAtUtc,
            Func<CancellationToken, Task<SubscriptionRecord>> fetchCanonicalSubscription, OrderRecord invoice, CancellationToken cancellationToken = default)
        {
            if (string.IsNullOrWhiteSpace(eventId) || !eventId.StartsWith("evt_", StringComparison.Ordinal) || sourceFingerprint?.Length != 64 || !Guid.TryParseExact(userId, "D", out _))
                throw new ArgumentException("Stripe event identity, signed payload hash and canonical avatar identity are required.");
            return TransactAsync(async (session, ct) =>
            {
                await EnsureOpeningBalanceAsync(session, ct);
                var seen = await session.GetAsync(LedgerKinds.BillingAudit, "stripe:" + eventId, ct);
                if (seen != null)
                {
                    if (seen.Text("SourceFingerprint") != sourceFingerprint || seen.Text("UserId") != userId)
                        throw new SubscriptionUsageConflictException("Stripe event id was reused with a different signed payload or avatar.");
                    return false;
                }
                // Reading before the canonical Stripe lookup ensures concurrent subscription writes
                // fail this attempt's revision check. The ledger retry then reads Stripe again.
                var current = await session.GetAsync(LedgerKinds.Subscriptions, userId, ct);
                var canonical = await fetchCanonicalSubscription(ct);
                ValidateSubscription(canonical);
                if (canonical.UserId != userId || string.IsNullOrWhiteSpace(canonical.StripeCustomerId) || string.IsNullOrWhiteSpace(canonical.StripeSubscriptionId) || !canonical.StripeSubscriptionCreatedAtUtc.HasValue)
                    throw new SubscriptionUsageConflictException("Canonical Stripe subscription identity does not match the event avatar.");
                if (current?.StripeSubscriptionId != null && current.StripeSubscriptionId != canonical.StripeSubscriptionId &&
                    current.StripeSubscriptionCreatedAtUtc == canonical.StripeSubscriptionCreatedAtUtc)
                    throw new SubscriptionUsageConflictException("Two Stripe subscriptions have the same creation time; explicitly reconcile duplicate subscriptions before selecting the active plan.");
                string canonicalSubscription = canonical.StripeSubscriptionId, canonicalCustomer = canonical.StripeCustomerId;
                var otherOwner = await session.AnyAsync(LedgerKinds.Subscriptions, row => CosmicQueryMetadata.Value<string>(row, LedgerKeys.UserId) != userId &&
                    (CosmicQueryMetadata.Value<string>(row, LedgerKeys.StripeSubscriptionId) == canonicalSubscription ||
                     CosmicQueryMetadata.Value<string>(row, LedgerKeys.StripeCustomerId) == canonicalCustomer), ct);
                if (otherOwner) throw new SubscriptionUsageConflictException("Stripe customer or subscription is already owned by another avatar.");
                bool superseded = current?.StripeSubscriptionId != null && current.StripeSubscriptionId != canonical.StripeSubscriptionId &&
                    (current.StripeSubscriptionCreatedAtUtc ?? DateTime.MinValue) >= canonical.StripeSubscriptionCreatedAtUtc.Value;
                if (current?.FreePlanActivatedAtUtc != null && canonical.StripeSubscriptionCreatedAtUtc <= current.StripeSubscriptionCreatedAtUtc) superseded = true;
                if (!superseded)
                {
                    canonical.AuthorizationVersion = current?.AuthorizationVersion ?? 0;
                    canonical.LeaseVersion = current?.LeaseVersion ?? 0;
                    canonical.AccountClosureOperationId = current?.AccountClosureOperationId;
                    canonical.AccountClosureStartedAtUtc = current?.AccountClosureStartedAtUtc;
                    canonical.PayAsYouGoEnabled = current?.PayAsYouGoEnabled ?? false;
                    canonical.OveragePaymentBlocked = current?.OveragePaymentBlocked ?? false;
                    canonical.PaidOverageConsentId = current?.PaidOverageConsentId;
                    canonical.PaidOverageConsentSchemaVersion = current?.PaidOverageConsentSchemaVersion ?? 0;
                    canonical.PaidOverageConsentPlanId = current?.PaidOverageConsentPlanId;
                    canonical.PaidOverageConsentPreferenceVersion = current?.PaidOverageConsentPreferenceVersion ?? 0;
                    canonical.PaidOveragePreferenceVersion = current?.PaidOveragePreferenceVersion ?? 0;
                    if(current!=null && (canonical.StripeCustomerId!=current.StripeCustomerId || canonical.StripeSubscriptionId!=current.StripeSubscriptionId || canonical.PlanId!=current.PlanId))
                        canonical.PaidOveragePreferenceVersion=checked(canonical.PaidOveragePreferenceVersion+1);
                    canonical.PaidOverageTermsVersion = current?.PaidOverageTermsVersion;
                    canonical.PaidOverageTermsSha256 = current?.PaidOverageTermsSha256;
                    canonical.PaidOverageTermsAcceptedAtUtc = current?.PaidOverageTermsAcceptedAtUtc;
                    canonical.MonthlyOverageLimitUsd = current?.MonthlyOverageLimitUsd ?? 0;
                    canonical.CreatedAt = current?.CreatedAt ?? canonical.CreatedAt;
                    canonical.UpdatedAt = _time.GetUtcNow().UtcDateTime;
                    canonical.LastStripeEventId = eventId;
                    canonical.LastStripeEventCreatedAtUtc = eventCreatedAtUtc;
                    await session.PutAsync(LedgerKinds.Subscriptions, canonical, ct);
                }
                if (invoice != null)
                {
                    if (invoice.UserId != userId) throw new SubscriptionUsageConflictException("Invoice owner does not match the signed event avatar.");
                    await InsertInvoiceAsync(session, invoice, ct);
                }
                session.Insert(LedgerKinds.BillingAudit, Evidence("stripe:" + eventId, "stripe-event", userId, _time.GetUtcNow().UtcDateTime,
                    JsonSerializer.Serialize(canonical), ("SourceFingerprint", sourceFingerprint), ("EventCreatedAtUtc", eventCreatedAtUtc), ("Superseded", superseded)));
                return true;
            }, cancellationToken);
        }

        private static void ValidateSubscription(SubscriptionRecord record)
        {
            if (record == null || !Guid.TryParseExact(record.UserId, "D", out _) || record.PlanId is not ("free" or "bronze" or "silver" or "gold" or "enterprise") ||
                string.IsNullOrWhiteSpace(record.Status) || (record.StripeSubscriptionId != null && (!record.StripeSubscriptionCreatedAtUtc.HasValue || string.IsNullOrWhiteSpace(record.StripeCustomerId)))) throw new ArgumentException("A valid subscription avatar, explicit plan and status are required.");
        }
    }
}
