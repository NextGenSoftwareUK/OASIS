using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Extensions.Logging;
using NextGenSoftware.OASIS.API.Core.Services.Subscriptions;
using SubscriptionAuthorizationDecision = NextGenSoftware.OASIS.API.Core.Services.Subscriptions.SubscriptionAuthorizationResult;

namespace NextGenSoftware.OASIS.API.ONODE.WebAPI.Services.Subscription
{
    /// <summary>WEB4 owns subscription records, billing history and usage in one durable MongoDB authority.</summary>
    public class SubscriptionService : ISubscriptionService
    {
        private readonly ISubscriptionUsageRepository _usageRepository;
        private readonly ISubscriptionBillingRepository _billing;
        private readonly TimeProvider _clock;
        private readonly ILogger<SubscriptionService> _logger;
        public SubscriptionService(ILogger<SubscriptionService> logger, ISubscriptionUsageRepository usageRepository, ISubscriptionBillingRepository billing,
            TimeProvider clock = null)
        { _logger = logger; _usageRepository = usageRepository; _billing = billing; _clock = clock ?? TimeProvider.System; }

        public Task<SubscriptionRecord> GetSubscriptionAsync(string userId) => _billing.GetSubscriptionAsync(userId);
        public Task<SubscriptionRecord> GetSubscriptionByStripeCustomerIdAsync(string stripeCustomerId) => _billing.FindSubscriptionAsync(stripeCustomerId, true);
        public Task<SubscriptionRecord> GetSubscriptionByStripeSubscriptionIdAsync(string stripeSubscriptionId) => _billing.FindSubscriptionAsync(stripeSubscriptionId, false);
        // A plan switch never clears a block raised by an uncollected overage statement: the billing repository keeps it inside the save transaction.
        public Task UpsertSubscriptionAsync(SubscriptionRecord record) => _billing.SaveSubscriptionAsync(record);
        public Task SetPayAsYouGoAsync(string userId, bool enabled) => _billing.SetPayAsYouGoAsync(userId, enabled);
        public Task<List<OrderRecord>> GetOrdersAsync(string userId) => _billing.GetOrdersAsync(userId);
        public Task AddOrderAsync(OrderRecord order) => _billing.AddOrderAsync(order);
        private Task<SubscriptionRecord> LoadSubscriptionAsync(Guid avatarId) => _billing.GetSubscriptionAsync(avatarId.ToString("D"));
        // ── Usage ───────────────────────────────────────────────────────────

        public async Task<UsageRecord> GetUsageAsync(string userId, int year, int month)
        {
            if (!Guid.TryParseExact(userId, "D", out _)) throw new ArgumentException("Invalid avatar id.", nameof(userId));
            var aggregate = await _usageRepository.GetAggregateForPeriodAsync(userId, new DateTime(year, month, 1, 0, 0, 0, DateTimeKind.Utc), CancellationToken.None);
            return new UsageRecord { UserId = userId, Year = year, Month = month, RequestCount = aggregate.MonthlyRequests, LastUpdated = aggregate.UpdatedAtUtc };
        }
        public Task<SubscriptionAuthorizationDecision> AuthorizeUsageAsync(
            string userId, int karma, UsageAuthorizationRequest request, CancellationToken cancellationToken) =>
            AuthorizeUsageAsync(userId, karma, request, null, cancellationToken);

        public async Task<SubscriptionAuthorizationDecision> AuthorizeUsageAsync(
            string userId, int karma, UsageAuthorizationRequest request, AppAccountRecord app, CancellationToken cancellationToken)
        {
            if (!Guid.TryParse(userId, out var avatarId))
                return Denied(401, "INVALID_AVATAR", "The authenticated avatar ID is invalid.");
            if (request == null || !Guid.TryParseExact(request.OperationId, "D", out _) ||
                string.IsNullOrWhiteSpace(request.ConsumingService) || string.IsNullOrWhiteSpace(request.Endpoint) ||
                request.MeterCategory is not ("ai.tokens" or "api.request") || request.RequestedUnits < 0 || (request.MeterCategory == "ai.tokens" && request.RequestedUnits == 0) || request.EstimatedCostUsd < 0 ||
                request.RequestFingerprint == null || !System.Text.RegularExpressions.Regex.IsMatch(request.RequestFingerprint, "^[a-f0-9]{64}$"))
                return Denied(400, "INVALID_USAGE_AUTHORIZATION", "OperationId must be a UUID; service, endpoint, and meter category are required; reservation values cannot be negative.");
            string normalizedService = request.ConsumingService.Trim().ToUpperInvariant();
            if (!SubscriptionServiceIdentity.IsService(normalizedService))
                return Denied(400, "INVALID_CONSUMING_SERVICE", "ConsumingService must be a supported WEB4-WEB10 ledger identity.");

            var now = _clock.GetUtcNow().UtcDateTime;
            var usageEvent = new SubscriptionUsageEvent
            {
                OperationId = request.OperationId,
                AppId = app?.AppId,
                AppPlanId = app == null ? null : AppAccountRules.UsesPool(app) ? AppAccountRules.PerUserPlan(app) : app.PlanId,
                PooledAppId = AppAccountRules.UsesPool(app) ? app.AppId : null,
                PooledAppPlanId = AppAccountRules.UsesPool(app) ? app.PlanId : null,
                UserId = userId,
                ConsumingService = normalizedService,
                Endpoint = request.Endpoint?.Trim(),
                MeterCategory = request.MeterCategory?.Trim(),
                Status = "authorized",
                RequestedUnits = request.RequestedUnits,
                ReservedCostUsd = request.EstimatedCostUsd,
                RequestFingerprint = request.RequestFingerprint,
                GrantId = request.GrantId,
                ExpiresAtUtc = now.AddMinutes(15),
                AuthorizedAtUtc = now
            };

            try
            {
                SubscriptionUsageEvent operation; SubscriptionUsageAggregate aggregate;
                try { (operation, aggregate) = await _usageRepository.AuthorizeAsync(usageEvent, karma, cancellationToken); }
                catch (SubscriptionUsageLimitException ex) when (ex.Code == "SUBSCRIPTION_REQUIRED" && Guid.TryParseExact(userId, "D", out _))
                {
                    // Every avatar is entitled to the free plan, but plain registration creates no subscription record. It is
                    // provisioned on first use only, so an existing customer's request never loads the subscription twice.
                    await ProvisionFreePlanAsync(userId, now);
                    (operation, aggregate) = await _usageRepository.AuthorizeAsync(usageEvent, karma, cancellationToken);
                }
                return BuildDecision(operation.PlanId, operation.Karma, operation, aggregate, operation.AuthorizationPolicy);
            }
            catch (SubscriptionUsageLimitException ex)
            {
                var denied = Denied(ex.StatusCode, ex.Code, ex.Message);
                denied.OperationId = request.OperationId;
                return denied;
            }
            catch (SubscriptionUsageConflictException ex)
            {
                return Denied(409, "OPERATION_ID_CONFLICT", ex.Message);
            }
        }

        /// <summary>SaveSubscriptionAsync is idempotent for an existing free plan and refuses to overwrite a paid one; a
        /// failure here leaves the retried authorization to deny with SUBSCRIPTION_REQUIRED.</summary>
        private async Task ProvisionFreePlanAsync(string userId, DateTime now)
        {
            try
            {
                if (await _billing.GetSubscriptionAsync(userId) == null)
                    await _billing.SaveSubscriptionAsync(new SubscriptionRecord
                    {
                        UserId = userId,
                        PlanId = "free",
                        Status = "active",
                        CurrentPeriodStart = now,
                        CurrentPeriodEnd = now.AddYears(10)
                    });
            }
            catch (Exception ex)
            {
                _logger?.LogWarning(ex, "Could not auto-provision the free plan for avatar {AvatarId}.", userId);
            }
        }

        public async Task<UsageSettlementResult> SettleUsageAsync(
            string userId, UsageSettlementRequest request, CancellationToken cancellationToken)
        {
            UsageLedgerValidation.ValidateSettlement(userId, request);

            var (_, _, alreadySettled) = await _usageRepository.SettleAsync(userId, request, cancellationToken);
            return new UsageSettlementResult
            {
                Settled = true,
                AlreadySettled = alreadySettled,
                OperationId = request.OperationId,
                Message = alreadySettled ? "Usage was already settled." : "Usage settled."
            };
        }

        public async Task<SubscriptionUsageSummary> GetUsageSummaryAsync(string userId, int karma, CancellationToken cancellationToken)
        {
            if (!Guid.TryParse(userId, out var avatarId)) throw new ArgumentException("Invalid avatar id.", nameof(userId));
            var subscription = await LoadSubscriptionAsync(avatarId) ?? throw new InvalidOperationException("A valid OASIS subscription is required.");
            var policy = SandboxSubscriptionRules.EffectivePolicy(GetUsagePolicy(subscription.PlanId, karma),
                subscription, _clock.GetUtcNow().UtcDateTime);
            var aggregate = await _usageRepository.GetAggregateAsync(userId, cancellationToken);
            return new SubscriptionUsageSummary
            {
                UserId=userId, PlanId=subscription.PlanId, Karma=karma, MonthlyRequests=aggregate.MonthlyRequests,
                HasActivePaidPlan=NftMintPermission.HasActivePaidPlan(subscription, _clock.GetUtcNow().UtcDateTime),
                DailyCalls=aggregate.DailyCalls, DailyTokens=aggregate.DailyTokens, ReservedTokens=aggregate.ReservedUnits,
                MonthlySpendUsd=aggregate.SettledCostUsd + aggregate.ReservedCostUsd,
                DailyCallLimit=policy.DailyCallLimit, DailyTokenLimit=policy.DailyTokenLimit, MonthlyBudgetUsd=policy.MonthlyBudgetUsd,
                DailyCallsRemaining=Remaining(policy.DailyCallLimit, aggregate.DailyCalls),
                DailyTokensRemaining=Remaining(policy.DailyTokenLimit, checked(aggregate.DailyTokens + aggregate.ReservedUnits)),
                MonthlyBudgetRemainingUsd=policy.MonthlyBudgetUsd <= 0 ? -1 : Math.Max(0, policy.MonthlyBudgetUsd - aggregate.SettledCostUsd - aggregate.ReservedCostUsd),
                UpdatedAtUtc=aggregate.UpdatedAtUtc
            };
        }

        public Task<IReadOnlyList<SubscriptionUsageEvent>> GetUsageEventsAsync(string userId, int limit, CancellationToken cancellationToken) =>
            _usageRepository.GetEventsAsync(userId, limit, cancellationToken);

        public static SubscriptionUsagePolicy GetUsagePolicy(string planId, int karma) => new SubscriptionUsagePolicyProvider().GetPolicy(planId, karma);
        public static decimal KarmaMultiplier(int karma) => SubscriptionUsagePolicyProvider.KarmaMultiplier(karma);

        private static SubscriptionAuthorizationDecision BuildDecision(string planId, int karma, SubscriptionUsageEvent operation, SubscriptionUsageAggregate aggregate, SubscriptionUsagePolicy policy) => new()
        {
            Allowed=true, StatusCode=200, Code="AUTHORIZED", Message="Usage authorized.", PlanId=planId,
            OperationId=operation.OperationId, UserId=operation.UserId, AlreadyAuthorized=operation.AlreadyAuthorized,
            Status=operation.Status, ExpiresAtUtc=operation.ExpiresAtUtc, Karma=karma, CurrentUsage=aggregate.MonthlyRequests, Limit=policy.MonthlyRequestLimit,
            Remaining=Remaining(policy.MonthlyRequestLimit, aggregate.MonthlyRequests), DailyCallLimit=policy.DailyCallLimit,
            DailyCallsRemaining=checked((int)Remaining(policy.DailyCallLimit, aggregate.DailyCalls)), DailyTokenLimit=policy.DailyTokenLimit,
            DailyTokensRemaining=Remaining(policy.DailyTokenLimit, checked(aggregate.DailyTokens + aggregate.ReservedUnits)), MonthlyBudgetUsd=policy.MonthlyBudgetUsd,
            MonthlyBudgetRemainingUsd=policy.MonthlyBudgetUsd <= 0 ? -1 : Math.Max(0, policy.MonthlyBudgetUsd - aggregate.ReservedCostUsd - aggregate.SettledCostUsd)
        };

        private static long Remaining(long limit, long used) => limit <= 0 ? -1 : Math.Max(0, limit - used);

        private static SubscriptionAuthorizationDecision Denied(int status, string code, string message, string planId = null) =>
            new() { Allowed = false, StatusCode = status, Code = code, Message = message, PlanId = planId, Limit = 0, Remaining = 0 };

    }
}
