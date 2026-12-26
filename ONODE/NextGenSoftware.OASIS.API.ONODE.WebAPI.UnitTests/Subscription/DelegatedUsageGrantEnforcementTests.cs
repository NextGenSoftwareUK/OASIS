using System;
using NextGenSoftware.OASIS.API.Core.Services.Subscriptions;
using NextGenSoftware.OASIS.API.ONODE.WebAPI.Services.Subscription;
using Xunit;

namespace NextGenSoftware.OASIS.API.ONODE.WebAPI.UnitTests.Subscription;

/// <summary>A delegated grant is charged for everything an operation bills the avatar, including the per-request fee.</summary>
public class DelegatedUsageGrantEnforcementTests
{
    private static readonly DateTime Now = new(2026, 12, 21, 10, 0, 0, DateTimeKind.Utc);
    private const string Endpoint = "api.request";

    private static DelegatedUsageGrant Grant(decimal monthly, decimal perOperation) => new()
    {
        GrantId = Guid.NewGuid().ToString("D"), UserId = Guid.NewGuid().ToString("D"), ConsumingService = "WEB5",
        Endpoints = new() { Endpoint }, MonthlyBudgetUsd = monthly, MaxOperationCostUsd = perOperation,
        CreatedAtUtc = Now.AddDays(-1), ExpiresAtUtc = Now.AddDays(30)
    };

    private static SubscriptionUsageEvent Operation(DelegatedUsageGrant grant, decimal estimate, decimal requestFee) => new()
    {
        OperationId = Guid.NewGuid().ToString("D"), UserId = grant.UserId, ConsumingService = grant.ConsumingService, GrantId = grant.GrantId,
        Endpoint = Endpoint, ReservedCostUsd = estimate, ReservedRequestOverageUsd = requestFee, AuthorizedAtUtc = Now
    };

    [Fact]
    public void ZeroEstimateRequestsStillExhaustTheGrantBudgetThroughTheirRequestFee()
    {
        var grant = Grant(monthly: 0.05m, perOperation: 0.05m);
        int admitted = 0;
        for (int i = 0; i < 6; i++)
        {
            var operation = Operation(grant, 0m, 0.01m);
            if (i < 5) { DelegatedUsageGrantValidation.EnsureReservable(grant, operation); admitted++; }
            else
            {
                var ex = Assert.Throws<SubscriptionUsageLimitException>(() => DelegatedUsageGrantValidation.EnsureReservable(grant, operation));
                Assert.Equal("GRANT_BUDGET_EXCEEDED", ex.Code);
            }
            grant.MonthReservedCostUsd += operation.ReservedCostUsd + operation.ReservedRequestOverageUsd;
        }
        Assert.Equal(5, admitted);
    }

    [Fact]
    public void RequestFeeCountsAgainstThePerOperationCap()
    {
        var grant = Grant(monthly: 10m, perOperation: 0.02m);
        var ex = Assert.Throws<SubscriptionUsageLimitException>(() =>
            DelegatedUsageGrantValidation.EnsureReservable(grant, Operation(grant, 0.015m, 0.01m)));
        Assert.Equal("GRANT_OPERATION_CAP_EXCEEDED", ex.Code);
    }
}
