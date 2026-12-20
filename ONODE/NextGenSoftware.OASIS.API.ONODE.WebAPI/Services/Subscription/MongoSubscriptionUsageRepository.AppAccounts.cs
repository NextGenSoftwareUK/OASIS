using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using NextGenSoftware.OASIS.API.ONODE.WebAPI.Services.Subscription.Ledger;

namespace NextGenSoftware.OASIS.API.ONODE.WebAPI.Services.Subscription
{
    public sealed partial class MongoSubscriptionUsageRepository : IAppAccountRepository
    {
        // Ownership changes are rare; use the existing per-account gate rather than
        // adding another read/write to every metered request.
        private async Task FenceOpenAccountOwnershipAsync(LedgerSession session, string actor, CancellationToken ct)
        {
            await EnsureOpeningBalanceAsync(session, ct);
            if (Guid.TryParse(actor, out var accountId)) actor = accountId.ToString("D");
            var slotId = CheckoutSlotPrefix + actor;
            var slot = await session.GetAsync(LedgerKinds.BillingAudit, slotId, ct);
            if (slot != null && (slot.Text("UserId") != actor || slot.Has("AccountClosureOperationId") || slot.Has("AccountClosureStartedAtUtc")))
                throw new SubscriptionUsageConflictException("App ownership cannot be assigned to an account that is closing.");
            var now = _time.GetUtcNow().UtcDateTime;
            if (slot == null) slot = session.Insert(LedgerKinds.BillingAudit, Evidence(slotId, "checkout-reservation", actor, now));
            slot.Set("OccurredAtUtc", now).Set("OwnershipVersion", slot.Long("OwnershipVersion") + 1);
            session.Replace(LedgerKinds.BillingAudit, slot);
        }

        public Task<(AppAccountRecord Account, string ApiKey)> CreateAppAccountAsync(string appId, string name, string planId, string actor, string reason, bool pooledQuota = false, string perUserPlanId = null, CancellationToken cancellationToken = default)
        {
            AppAccountRules.ValidateAppId(appId);
            AppAccountRules.ValidateAppPlan(planId, pooledQuota);
            AppAccountRules.ValidatePerUserPlan(perUserPlanId);
            AppAccountRules.ValidateActorAndReason(actor, reason);
            if (string.IsNullOrWhiteSpace(name) || name.Trim().Length > 100) throw new ArgumentException("A name of up to 100 characters is required.");
            return TransactAsync(async (session, ct) =>
            {
                var now = _time.GetUtcNow().UtcDateTime;
                if (await session.GetAsync(LedgerKinds.AppAccounts, appId, ct) != null)
                    throw new SubscriptionUsageConflictException("An app account with this id already exists.");
                await FenceOpenAccountOwnershipAsync(session, actor, ct);
                string key = AppAccountRules.GenerateKey();
                var account = new AppAccountRecord
                {
                    AppId = appId, Name = name.Trim(), PlanId = planId, Status = "active", PooledQuota = pooledQuota, PerUserPlanId = pooledQuota ? (perUserPlanId ?? AppAccountRules.DefaultPerUserPlanId) : null,
                    KeyHashSha256 = AppAccountRules.Hash(key), KeyPrefix = key.Substring(0, 8),
                    CreatedAtUtc = now, CreatedBy = actor, UpdatedAtUtc = now, UpdatedBy = actor, Reason = reason.Trim()
                };
                session.Insert(LedgerKinds.AppAccounts, account);
                AppAccountAudit(session, "app-account-created", account, actor, reason.Trim(), now);
                return (account.Redacted(), key);
            }, cancellationToken);
        }

        public Task<(AppAccountRecord Account, string ApiKey)> RotateAppAccountKeyAsync(string appId, string actor, string reason, CancellationToken cancellationToken = default)
        {
            AppAccountRules.ValidateAppId(appId);
            AppAccountRules.ValidateActorAndReason(actor, reason);
            return TransactAsync(async (session, ct) =>
            {
                var now = _time.GetUtcNow().UtcDateTime;
                var account = await session.GetAsync(LedgerKinds.AppAccounts, appId, ct)
                    ?? throw new KeyNotFoundException("The app account was not found.");
                string key = AppAccountRules.GenerateKey();
                account.KeyHashSha256 = AppAccountRules.Hash(key); account.KeyPrefix = key.Substring(0, 8);
                account.UpdatedAtUtc = now; account.UpdatedBy = actor; account.Reason = reason.Trim();
                session.Replace(LedgerKinds.AppAccounts, account);
                AppAccountAudit(session, "app-account-key-rotated", account, actor, reason.Trim(), now);
                return (account.Redacted(), key);
            }, cancellationToken);
        }

        public Task<AppAccountRecord> UpdateAppAccountAsync(string appId, string planId, string status, string actor, string reason, bool? pooledQuota = null, string perUserPlanId = null, CancellationToken cancellationToken = default)
        {
            AppAccountRules.ValidateAppId(appId);
            AppAccountRules.ValidateActorAndReason(actor, reason);
            if (planId == null && status == null && pooledQuota == null && perUserPlanId == null) throw new ArgumentException("Provide a plan, status, pooled flag or per-user plan.");
            AppAccountRules.ValidatePerUserPlan(perUserPlanId);
            if (planId != null) AppAccountRules.ValidateAppPlan(planId, pooledQuota ?? true);
            if (status != null && status is not ("active" or "disabled")) throw new ArgumentException("Status must be active or disabled.");
            return TransactAsync(async (session, ct) =>
            {
                var now = _time.GetUtcNow().UtcDateTime;
                var account = await session.GetAsync(LedgerKinds.AppAccounts, appId, ct)
                    ?? throw new KeyNotFoundException("The app account was not found.");
                string previous = account.PlanId + "/" + account.Status;
                if (planId != null) account.PlanId = planId;
                if (pooledQuota != null) account.PooledQuota = pooledQuota.Value;
                if (perUserPlanId != null) account.PerUserPlanId = perUserPlanId;
                if (planId != null || pooledQuota != null) AppAccountRules.ValidateAppPlan(account.PlanId, account.PooledQuota);
                if (status != null) account.Status = status;
                account.UpdatedAtUtc = now; account.UpdatedBy = actor; account.Reason = reason.Trim();
                session.Replace(LedgerKinds.AppAccounts, account);
                AppAccountAudit(session, "app-account-updated", account, actor, reason.Trim(), now, previous);
                return account.Redacted();
            }, cancellationToken);
        }

        public async Task<AppAccountRecord> VerifyAppCredentialAsync(string appId, string apiKey, CancellationToken cancellationToken = default)
        {
            if (!AppAccountRules.IsValidAppId(appId) || string.IsNullOrWhiteSpace(apiKey)) return null;
            var account = await ReadAsync((session, ct) => session.GetAsync(LedgerKinds.AppAccounts, appId, ct), cancellationToken);
            if (account == null || account.Status != "active" || !AppAccountRules.KeyMatches(apiKey, account.KeyHashSha256)) return null;
            return account.Redacted();
        }

        public async Task<IReadOnlyList<AppAccountRecord>> ListAppAccountsAsync(CancellationToken cancellationToken = default)
        {
            var all = await ReadAsync((session, ct) => session.FindAsync(LedgerKinds.AppAccounts, null,
                q => q.OrderBy(row => NextGenSoftware.OASIS.API.Core.Queries.CosmicQueryMetadata.Value<string>(row, LedgerKeys.AppId)).Take(500), 500, track: false, token: ct), cancellationToken);
            return all.ConvertAll(a => a.Redacted());
        }

        private void AppAccountAudit(LedgerSession session, string kind, AppAccountRecord account, string actor, string reason, DateTime now, string previous = null) =>
            session.Insert(LedgerKinds.BillingAudit, Evidence(Guid.NewGuid().ToString(), kind, "app:" + account.AppId, now,
                JsonSerializer.Serialize(new { account.AppId, account.PlanId, account.Status, Actor = actor, Reason = reason, Previous = previous })));
    }
}
