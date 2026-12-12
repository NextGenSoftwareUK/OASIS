using System;

namespace NextGenSoftware.OASIS.API.ONODE.WebAPI.Services.Subscription
{
    public interface ISubscriptionUsagePolicyProvider
    {
        SubscriptionUsagePolicy GetPolicy(string planId, int karma);
    }
    public sealed class SubscriptionUsagePolicyProvider : ISubscriptionUsagePolicyProvider
    {
        public SubscriptionUsagePolicy GetPolicy(string planId, int karma)
        {
            // Each budget stays well below the plan price (Bronze $9, Silver $29, Gold $99), so a user at the limit never costs more than they pay.
            // After changing a value here run Scripts/check_plan_limits_sync.py: the docs and sites quote these numbers.
            var (monthly, daily, tokens, budget) = planId?.ToLowerInvariant() switch {
                "free" => (30_000, 1_000, 50_000L, 1m), "bronze" => (300_000, 10_000, 250_000L, 4m),
                "silver" => (3_000_000, 100_000, 1_000_000L, 14m), "gold" => (30_000_000, 1_000_000, 5_000_000L, 50m),
                "enterprise" => (-1, 0, 0L, 0m), _ => throw new InvalidOperationException("The subscription plan is not recognized by WEB4.")
            };
            if (daily > 0) daily = checked((int)(daily * KarmaMultiplier(karma)));
            return new SubscriptionUsagePolicy { MonthlyRequestLimit = monthly, DailyCallLimit = daily, DailyTokenLimit = tokens, MonthlyBudgetUsd = budget };
        }
        public static decimal KarmaMultiplier(int karma) => karma switch {
            >= 100_000 => 3m, >= 20_000 => 2m, >= 5_000 => 1.5m, >= 1_000 => 1.25m, >= 500 => 1.1m, _ => 1m
        };
    }
}
