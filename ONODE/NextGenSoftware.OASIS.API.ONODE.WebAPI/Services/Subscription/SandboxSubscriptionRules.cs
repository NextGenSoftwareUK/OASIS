using System;

namespace NextGenSoftware.OASIS.API.ONODE.WebAPI.Services.Subscription;

/// <summary>Server-owned temporary subscription classification and demo allowance.</summary>
public static class SandboxSubscriptionRules
{
    public const int DailyDemoCalls = 200;

    // These fields are issued by SandboxSubscriptionLifecycle, never taken from
    // query bodies, avatar metadata, role hints or a client-supplied plan.
    public static bool IsIssuedFreeSubscription(SubscriptionRecord record) =>
        record != null && record.SandboxExpiresAtUtc.HasValue && record.CurrentPeriodEnd == record.SandboxExpiresAtUtc &&
        record.PlanId == "free" && record.Status is "free" or "active" && !record.PayAsYouGoEnabled &&
        record.StripeCustomerId == null && record.StripeSubscriptionId == null;

    internal static void ValidateIssuance(string avatarId, DateTime createdUtc, DateTime expiresUtc, DateTime utcNow)
    {
        if (!Guid.TryParseExact(avatarId, "D", out var id) || id == Guid.Empty ||
            createdUtc.Kind != DateTimeKind.Utc || expiresUtc.Kind != DateTimeKind.Utc ||
            createdUtc.Ticks % TimeSpan.TicksPerMillisecond != 0 || expiresUtc.Ticks % TimeSpan.TicksPerMillisecond != 0 ||
            createdUtc > utcNow || expiresUtc <= createdUtc || expiresUtc <= utcNow)
            throw new ArgumentException("A canonical demo identity and an unexpired UTC lifetime are required.");
    }

    internal static SubscriptionRecord CreateIssuedFreeSubscription(string avatarId, DateTime createdUtc,
        DateTime expiresUtc, DateTime now) =>
        new SubscriptionRecord {
            UserId = avatarId, PlanId = "free", Status = "free", PayAsYouGoEnabled = false,
            CreatedAt = createdUtc, UpdatedAt = now, FreePlanActivatedAtUtc = now,
            CurrentPeriodStart = createdUtc, CurrentPeriodEnd = expiresUtc, SandboxExpiresAtUtc = expiresUtc
        };

    public static SubscriptionUsagePolicy EffectivePolicy(SubscriptionUsagePolicy ordinary,
        SubscriptionRecord subscription, DateTime utcNow)
    {
        ArgumentNullException.ThrowIfNull(ordinary);
        if (!IsIssuedFreeSubscription(subscription) || subscription.CreatedAt == default ||
            subscription.CurrentPeriodStart != subscription.CreatedAt || subscription.CreatedAt > utcNow ||
            subscription.SandboxExpiresAtUtc <= utcNow) return ordinary;

        // Return a captured policy, without mutating the shared ordinary plan
        // or resetting this avatar's usage, subscription lifetime or balance.
        return new SubscriptionUsagePolicy
        {
            MonthlyRequestLimit = ordinary.MonthlyRequestLimit,
            // The demo allowance only ever raises the plan's daily limit, never lowers it.
            DailyCallLimit = ordinary.DailyCallLimit == 0 ? 0 : Math.Max(ordinary.DailyCallLimit, DailyDemoCalls),
            DailyTokenLimit = ordinary.DailyTokenLimit,
            MonthlyBudgetUsd = ordinary.MonthlyBudgetUsd
        };
    }
}
