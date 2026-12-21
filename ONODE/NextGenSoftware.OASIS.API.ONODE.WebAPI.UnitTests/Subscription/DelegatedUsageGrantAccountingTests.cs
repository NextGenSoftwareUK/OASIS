using System;
using NextGenSoftware.OASIS.API.Core.Services.Subscriptions;
using NextGenSoftware.OASIS.API.ONODE.WebAPI.Services.Subscription;
using Xunit;

namespace NextGenSoftware.OASIS.API.ONODE.WebAPI.UnitTests.Subscription;

/// <summary>A delegated grant is charged for everything an operation bills the avatar, including the per-request fee.</summary>
public class DelegatedUsageGrantAccountingTests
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
    public void SettlementNeverChargesTheGrantMoreThanWasReserved()
    {
        var grant = Grant(1m, 1m);
        var operation = Operation(grant, 0.10m, 0.01m);
        operation.SettledRequestOverageUsd = 0.01m;
        Assert.Equal(0.11m, DelegatedUsageGrantAccounting.ReservedCharge(operation));
        Assert.Equal(0.11m, DelegatedUsageGrantAccounting.SettledCharge(operation, 5m));
        Assert.Equal(0.05m, DelegatedUsageGrantAccounting.SettledCharge(operation, 0.04m));
    }

    [Fact]
    public void FailedRequestSettlesWithoutTheRequestFee()
    {
        var grant = Grant(1m, 1m);
        var operation = Operation(grant, 0m, 0.01m);
        operation.SettledRequestOverageUsd = 0m;
        Assert.Equal(0m, DelegatedUsageGrantAccounting.SettledCharge(operation, 0m));
    }
}
