using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using NextGenSoftware.OASIS.API.Core.Queries;
using NextGenSoftware.OASIS.API.Core.Services.Subscriptions;
using NextGenSoftware.OASIS.API.ONODE.WebAPI.Services.Subscription.Ledger;

namespace NextGenSoftware.OASIS.API.ONODE.WebAPI.Services.Subscription
{
    /// <summary>
    /// Delegated usage grants let an avatar authorize one consuming service to reserve usage on its behalf
    /// without a live bearer (scheduled runs, inbound channel messages). A grant never widens the avatar's
    /// own policy: reservations still pass every subscription limit, and additionally the grant's endpoint
    /// allow-list, per-operation cap, monthly budget, expiry and revocation. Grant budget movements commit in
    /// the same transaction as the usage operation they belong to.
    /// </summary>
    public sealed partial class MongoSubscriptionUsageRepository : IDelegatedUsageGrantRepository
    {
        public const int MaxActiveGrantsPerAvatar = 100;

        public Task<DelegatedUsageGrant> CreateGrantAsync(string userId, CreateDelegatedUsageGrantRequest request, CancellationToken cancellationToken)
        {
            var now = _time.GetUtcNow().UtcDateTime;
            DelegatedUsageGrantValidation.ValidateCreate(userId, request, now);
            long nowTicks = LedgerFields.Ticks(now);
            return TransactAsync(async (session, ct) =>
            {
                long active = await session.CountAsync(LedgerKinds.Grants, row => CosmicQueryMetadata.Value<string>(row, LedgerKeys.UserId) == userId &&
                    CosmicQueryMetadata.Value<long>(row, LedgerKeys.RevokedAtUtc) == 0 && CosmicQueryMetadata.Value<long>(row, LedgerKeys.ExpiresAtUtc) > nowTicks, ct);
                if (active >= MaxActiveGrantsPerAvatar)
                    throw new SubscriptionUsageLimitException("GRANT_LIMIT_REACHED", $"An avatar may hold at most {MaxActiveGrantsPerAvatar} active delegated grants.", 409);
                var grant = new GrantDocument
                {
                    GrantId = Guid.NewGuid().ToString("D"), UserId = userId, ConsumingService = request.ConsumingService.Trim().ToUpperInvariant(),
                    Scope = request.Scope.Trim(), Endpoints = request.Endpoints.Select(e => e.Trim()).Distinct(StringComparer.Ordinal).ToList(),
                    MonthlyBudgetUsd = request.MonthlyBudgetUsd, MaxOperationCostUsd = request.MaxOperationCostUsd,
                    CreatedAtUtc = now, ExpiresAtUtc = DateTime.SpecifyKind(request.ExpiresAtUtc, DateTimeKind.Utc)
                };
                session.Insert(LedgerKinds.Grants, grant);
                GrantAudit(session, grant, "grant-created", now, userId);
                return await ProjectAsync(session, grant, now, ct);
            }, cancellationToken);
        }

        public Task<IReadOnlyList<DelegatedUsageGrant>> ListGrantsAsync(string userId, CancellationToken cancellationToken) =>
            TransactAsync<IReadOnlyList<DelegatedUsageGrant>>(async (session, ct) =>
            {
                var now = _time.GetUtcNow().UtcDateTime;
                var grants = await session.FindAsync(LedgerKinds.Grants, row => CosmicQueryMetadata.Value<string>(row, LedgerKeys.UserId) == userId,
                    q => q.OrderByDescending(row => CosmicQueryMetadata.Value<long>(row, LedgerKeys.CreatedAtUtc)).Take(500), 500, track: false, token: ct);
                var result = new List<DelegatedUsageGrant>(grants.Count);
                foreach (var grant in grants) result.Add(await ProjectAsync(session, grant, now, ct));
                return result;
            }, cancellationToken);

        public Task<DelegatedUsageGrant> GetGrantAsync(string grantId, CancellationToken cancellationToken) =>
            TransactAsync(async (session, ct) =>
            {
                var grant = await session.GetAsync(LedgerKinds.Grants, grantId, ct)
                    ?? throw new KeyNotFoundException("The delegated usage grant was not found.");
                return await ProjectAsync(session, grant, _time.GetUtcNow().UtcDateTime, ct);
            }, cancellationToken);

        /// <summary>Revocation stops new reservations immediately; in-flight operations still settle so the ledger stays complete.</summary>
        public Task<DelegatedUsageGrant> RevokeGrantAsync(string userId, string grantId, CancellationToken cancellationToken) =>
            TransactAsync(async (session, ct) =>
            {
                var now = _time.GetUtcNow().UtcDateTime;
                var grant = await session.GetAsync(LedgerKinds.Grants, grantId, ct);
                if (grant == null || grant.UserId != userId) throw new KeyNotFoundException("The delegated usage grant was not found.");
                if (grant.RevokedAtUtc == null)
                {
                    grant.RevokedAtUtc = now;
                    session.Replace(LedgerKinds.Grants, grant);
                    GrantAudit(session, grant, "grant-revoked", now, userId);
                }
                return await ProjectAsync(session, grant, now, ct);
            }, cancellationToken);

        private async Task ReserveAgainstGrantAsync(LedgerSession session, SubscriptionUsageEvent usageEvent, CancellationToken ct)
        {
            var grant = await session.GetAsync(LedgerKinds.Grants, usageEvent.GrantId, ct)
                ?? throw new SubscriptionUsageLimitException("GRANT_NOT_FOUND", "The delegated usage grant was not found.", 403);
            var bucket = await LoadGrantBucketAsync(session, grant.GrantId, usageEvent.AuthorizedAtUtc, ct);
            DelegatedUsageGrantValidation.EnsureReservable(ToContract(grant, bucket), usageEvent);
            usageEvent.ReservedGrantChargeUsd = DelegatedUsageGrantAccounting.ChargeToReserve(usageEvent);
            await ApplyGrantDeltaAsync(session, usageEvent, usageEvent.ReservedGrantChargeUsd, 0m, usageEvent.AuthorizedAtUtc, ct);
        }

        /// <summary>
        /// One-off and idempotent: an operation reserved by an earlier build added only its cost to the grant bucket (no request fee) and has no stored
        /// grant charge. It is stamped with that figure, so settling or releasing it takes back exactly what it added.
        /// </summary>
        private void StampLegacyGrantCharges()
        {
            var filter = Builders<UsageEventDocument>.Filter.Type(x => x.GrantId, MongoDB.Bson.BsonType.String) &
                Builders<UsageEventDocument>.Filter.Exists("ReservedGrantChargeUsd", false);
            var stamp = new PipelineUpdateDefinition<UsageEventDocument>(new[]
            {
                new BsonDocument("$set", new BsonDocument("ReservedGrantChargeUsd", "$ReservedCostUsd"))
            });
            _events.UpdateMany(filter, stamp);
        }

        private async Task ApplyGrantDeltaAsync(LedgerSession session, SubscriptionUsageEvent operation, decimal reservedDelta, decimal settledDelta, DateTime now, CancellationToken ct)
        {
            var bucket = await LoadGrantBucketAsync(session, operation.GrantId, operation.AuthorizedAtUtc, ct);
            bucket.ReservedCostUsd = checked(bucket.ReservedCostUsd + reservedDelta);
            bucket.SettledCostUsd = checked(bucket.SettledCostUsd + settledDelta);
            if (bucket.ReservedCostUsd < 0 || bucket.SettledCostUsd < 0)
                throw new InvalidOperationException("Delegated grant bucket invariant violated. Reconcile ledger before accepting further writes.");
            bucket.UpdatedAtUtc = now;
            // A bucket read here is replaced against its revision; a missing one is created create-only.
            await session.PutAsync(LedgerKinds.GrantBuckets, bucket, ct);
        }

        private async Task<GrantBucket> LoadGrantBucketAsync(LedgerSession session, string grantId, DateTime time, CancellationToken ct)
        {
            string month = time.ToString("yyyy-MM", CultureInfo.InvariantCulture);
            string id = grantId + ":" + month;
            return await session.GetAsync(LedgerKinds.GrantBuckets, id, ct)
                ?? new GrantBucket { Id = id, GrantId = grantId, Month = month, UpdatedAtUtc = time };
        }

        private async Task<DelegatedUsageGrant> ProjectAsync(LedgerSession session, GrantDocument grant, DateTime now, CancellationToken ct)
        {
            return ToContract(grant, await LoadGrantBucketAsync(session, grant.GrantId, now, ct));
        }

        private static DelegatedUsageGrant ToContract(GrantDocument grant, GrantBucket bucket) =>
            new DelegatedUsageGrant
            {
                GrantId = grant.GrantId, UserId = grant.UserId, ConsumingService = grant.ConsumingService, Scope = grant.Scope,
                Endpoints = grant.Endpoints.ToList(), MonthlyBudgetUsd = grant.MonthlyBudgetUsd, MaxOperationCostUsd = grant.MaxOperationCostUsd,
                CreatedAtUtc = grant.CreatedAtUtc, ExpiresAtUtc = grant.ExpiresAtUtc, RevokedAtUtc = grant.RevokedAtUtc,
                MonthReservedCostUsd = bucket.ReservedCostUsd, MonthSettledCostUsd = bucket.SettledCostUsd
            };

        private static void GrantAudit(LedgerSession session, GrantDocument grant, string kind, DateTime now, string actor) =>
            session.Insert(LedgerKinds.UsageAudit, new SubscriptionUsageAuditEntry
            {
                Id = grant.GrantId + ":" + kind, OperationId = grant.GrantId, UserId = grant.UserId, ConsumingService = grant.ConsumingService,
                Kind = kind, Actor = actor, OccurredAtUtc = now,
                Month = now.ToString("yyyy-MM", CultureInfo.InvariantCulture), Day = now.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
                PayloadJson = JsonSerializer.Serialize(new { grant.Scope, grant.Endpoints, grant.MonthlyBudgetUsd, grant.MaxOperationCostUsd, grant.ExpiresAtUtc, grant.RevokedAtUtc })
            });
    }

    internal sealed class GrantDocument
    {
        public string GrantId { get; set; }
        public string UserId { get; set; }
        public string ConsumingService { get; set; }
        public string Scope { get; set; }
        public List<string> Endpoints { get; set; } = new();
        public decimal MonthlyBudgetUsd { get; set; }
        public decimal MaxOperationCostUsd { get; set; }
        public DateTime CreatedAtUtc { get; set; }
        public DateTime ExpiresAtUtc { get; set; }
        public DateTime? RevokedAtUtc { get; set; }
    }

    internal sealed class GrantBucket
    {
        public string Id { get; set; }
        public string GrantId { get; set; }
        public string Month { get; set; }
        public decimal ReservedCostUsd { get; set; }
        public decimal SettledCostUsd { get; set; }
        public DateTime UpdatedAtUtc { get; set; }
    }
}
