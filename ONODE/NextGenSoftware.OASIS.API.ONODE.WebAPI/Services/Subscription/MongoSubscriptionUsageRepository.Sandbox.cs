using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using NextGenSoftware.OASIS.API.Core.Queries;
using NextGenSoftware.OASIS.API.ONODE.WebAPI.Services.Subscription.Ledger;

namespace NextGenSoftware.OASIS.API.ONODE.WebAPI.Services.Subscription;

public sealed partial class MongoSubscriptionUsageRepository : ISandboxSubscriptionStore
{
    public Task CreateSandboxSubscriptionAsync(string avatarId, DateTime createdUtc, DateTime expiresUtc, CancellationToken token)
    {
        if (!Guid.TryParseExact(avatarId, "D", out var id) || id == Guid.Empty ||
            createdUtc.Kind != DateTimeKind.Utc || expiresUtc.Kind != DateTimeKind.Utc ||
            createdUtc.Ticks % TimeSpan.TicksPerMillisecond != 0 || expiresUtc.Ticks % TimeSpan.TicksPerMillisecond != 0 ||
            createdUtc > _time.GetUtcNow().UtcDateTime || expiresUtc <= createdUtc || expiresUtc <= _time.GetUtcNow().UtcDateTime)
            throw new ArgumentException("A canonical demo identity and an unexpired UTC lifetime are required.");

        return TransactAsync(async (session, ct) => {
            await EnsureOpeningBalanceAsync(session, ct);
            var existing = await session.GetAsync(LedgerKinds.Subscriptions, avatarId, ct);
            if (existing != null) {
                if (SandboxSubscriptionRules.IsIssuedFreeSubscription(existing) && existing.CreatedAt == createdUtc && existing.SandboxExpiresAtUtc == expiresUtc)
                    return true; // Same issuance is idempotent; it never extends a lifetime.
                throw new SubscriptionUsageConflictException("Sandbox issuance cannot replace an existing subscription or change its lifetime.");
            }
            var now = _time.GetUtcNow().UtcDateTime;
            var record = new SubscriptionRecord {
                UserId = avatarId, PlanId = "free", Status = "free", PayAsYouGoEnabled = false,
                CreatedAt = createdUtc, UpdatedAt = now, FreePlanActivatedAtUtc = now,
                CurrentPeriodStart = createdUtc, CurrentPeriodEnd = expiresUtc, SandboxExpiresAtUtc = expiresUtc
            };
            session.Insert(LedgerKinds.Subscriptions, record);
            session.Insert(LedgerKinds.BillingAudit, Evidence(Guid.NewGuid().ToString("D"), "sandbox-free-plan-activation", avatarId, now,
                JsonSerializer.Serialize(record)));
            return true;
        }, token);
    }

    public async Task<SandboxSubscriptionSweep> RetireSandboxSubscriptionsAsync(int maximumRecords, CancellationToken token)
    {
        if (maximumRecords < 1 || maximumRecords > 1000) throw new ArgumentOutOfRangeException(nameof(maximumRecords));
        var now = _time.GetUtcNow().UtcDateTime;
        long nowTicks = LedgerFields.Ticks(now);
        // Exclude unresolved work before taking the retirement page. Otherwise a full
        // page of old recovery cases would indefinitely starve later eligible records.
        var candidates = new List<SubscriptionRecord>();
        int removed = 0, deferred = 0;
        await ReadAsync(async (session, ct) =>
        {
            await foreach (var record in session.StreamAsync(LedgerKinds.Subscriptions,
                row => CosmicQueryMetadata.Value<long>(row, LedgerKeys.SandboxExpiresAtUtc) > 0
                    && CosmicQueryMetadata.Value<long>(row, LedgerKeys.SandboxExpiresAtUtc) <= nowTicks
                    && CosmicQueryMetadata.Value<string>(row, LedgerKeys.StripeCustomerId) == ""
                    && CosmicQueryMetadata.Value<string>(row, LedgerKeys.StripeSubscriptionId) == "",
                q => q.OrderBy(row => CosmicQueryMetadata.Value<long>(row, LedgerKeys.SandboxExpiresAtUtc))
                    .ThenBy(row => CosmicQueryMetadata.Value<string>(row, LedgerKeys.UserId)), 500, ct))
            {
                if (record.SandboxExpiresAtUtc is not { } expires || expires > now || record.PlanId != "free" ||
                    record.Status is not ("free" or "active") || record.PayAsYouGoEnabled ||
                    record.StripeCustomerId != null || record.StripeSubscriptionId != null || !record.IsBillingAdmissionOpen)
                    continue;
                string userId = record.UserId;
                bool pending = await session.AnyAsync(LedgerKinds.UsageEvents, row =>
                    CosmicQueryMetadata.Value<string>(row, LedgerKeys.UserId) == userId &&
                    CosmicQueryMetadata.Value<string>(row, LedgerKeys.Status) != "settled" &&
                    CosmicQueryMetadata.Value<string>(row, LedgerKeys.Status) != "expired" &&
            CosmicQueryMetadata.Value<string>(row, LedgerKeys.Status) != PlatformExposed && CosmicQueryMetadata.Value<string>(row, LedgerKeys.Status) != PlatformSettled, ct);
                if (pending) { if (deferred < maximumRecords) deferred++; }
                else candidates.Add(record);
                if (candidates.Count >= maximumRecords) break;
            }
            return true;
        }, token);
        foreach (var candidate in candidates) {
            var retired = await TransactAsync(async (session, ct) => {
                await EnsureOpeningBalanceAsync(session, ct);
                var record = await session.GetAsync(LedgerKinds.Subscriptions, candidate.UserId, ct);
                if (!SandboxSubscriptionRules.IsIssuedFreeSubscription(record) || !record.IsBillingAdmissionOpen || record.SandboxExpiresAtUtc > _time.GetUtcNow().UtcDateTime) return false;
                // Authorize also writes this subscription document, so its revision check serializes
                // retirement against a concurrent reservation; unresolved work is never orphaned.
                string userId = record.UserId;
                if (await session.AnyAsync(LedgerKinds.UsageEvents, row =>
                    CosmicQueryMetadata.Value<string>(row, LedgerKeys.UserId) == userId &&
                    CosmicQueryMetadata.Value<string>(row, LedgerKeys.Status) != "settled" &&
                    CosmicQueryMetadata.Value<string>(row, LedgerKeys.Status) != "expired" &&
            CosmicQueryMetadata.Value<string>(row, LedgerKeys.Status) != PlatformExposed && CosmicQueryMetadata.Value<string>(row, LedgerKeys.Status) != PlatformSettled, ct)) return false;
                session.Delete(LedgerKinds.Subscriptions, record);
                session.Insert(LedgerKinds.BillingAudit, Evidence(Guid.NewGuid().ToString("D"), "sandbox-free-plan-retirement", record.UserId,
                    _time.GetUtcNow().UtcDateTime, JsonSerializer.Serialize(record)));
                return true;
            }, token);
            if (retired) removed++; else deferred++;
        }
        return new(removed, deferred);
    }
}
