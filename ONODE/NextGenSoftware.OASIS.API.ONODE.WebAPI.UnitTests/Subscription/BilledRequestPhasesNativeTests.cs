using NextGenSoftware.OASIS.API.Core.Queries;
using NextGenSoftware.OASIS.API.Core.Services.Subscriptions;
using NextGenSoftware.OASIS.API.ONODE.WebAPI.Services.Subscription;
using NextGenSoftware.OASIS.API.ONODE.WebAPI.Services.Subscription.Ledger;
using NextGenSoftware.OASIS.API.ONODE.WebAPI.UnitTests;

namespace NextGenSoftware.OASIS.API.ONODE.WebAPI.UnitTests.Subscription;

/// <summary>The three phases of one billed request (authorize, start, settle) on the holon ledger over a real MongoDB replica set:
/// what each phase writes and which audit rows exist. Start is one write of the operation and no audit row; authorize keeps its
/// balance deltas without a second copy of the operation.</summary>
public class BilledRequestPhasesNativeTests : IAsyncLifetime
{
    private sealed class Clock : TimeProvider {
        public DateTime Now = new(2026, 12, 23, 12, 0, 0, DateTimeKind.Utc);
        public override DateTimeOffset GetUtcNow() => new(Now);
    }
    private readonly Clock clock = new();
    private TestLedger store = null!;
    private MongoSubscriptionUsageRepository ledger = null!;

    public async Task InitializeAsync()
    {
        store = await TestLedger.Create("billed_request_phases");
        ledger = new MongoSubscriptionUsageRepository(store.Store, "billed-request-phases-tests", clock, initializeEmptyLedger: true);
    }

    public async Task DisposeAsync() => await store.DisposeAsync();

    private async Task<(string User, string Operation)> Authorized()
    {
        var user = Guid.NewGuid().ToString("D"); var operation = Guid.NewGuid().ToString("D");
        await ledger.SaveSubscriptionAsync(new SubscriptionRecord { UserId = user, PlanId = "free", Status = "active" });
        await ledger.AuthorizeAsync(new SubscriptionUsageEvent {
            OperationId = operation, UserId = user, ConsumingService = "WEB4", Endpoint = "GET /billed-request",
            MeterCategory = "api.request", Status = "authorized", RequestedUnits = 1, ReservedCostUsd = 0,
            RequestFingerprint = new string('a', 64), AuthorizedAtUtc = clock.Now, ExpiresAtUtc = clock.Now.AddMinutes(15)
        }, 0, default);
        return (user, operation);
    }

    private static UsageSettlementRequest Settlement(string user, string operation) => new()
    {
        OperationId = operation, UserId = user, ConsumingService = "WEB4", Outcome = "succeeded", Provider = "test", Model = "test-model", ProviderRequestId = operation,
        PromptTokens = 1, ActualCostUsd = 0, EstimatedCostUsd = 0, Units = 1, CostSource = "test-measurement", PricingCatalogueVersion = "test-v1",
        ProviderReceipts = new() { new() { Provider = "test", Model = "test-model", ProviderRequestId = operation, PromptTokens = 1, Units = 1, ActualCostUsd = 0,
            CostSource = "test-measurement", PricingCatalogueVersion = "test-v1" } }
    };

    private Task<List<SubscriptionUsageAuditEntry>> Audit(string user) =>
        store.All(LedgerKinds.UsageAudit, row => CosmicQueryMetadata.Value<string>(row, LedgerKeys.UserId) == user);

    [OurWorldNativeFact]
    public async Task StartMarksTheOperationOnItsOwnRecordAndAddsNoAuditRow()
    {
        var (user, operation) = await Authorized();
        var authorizedAudit = await Audit(user);
        var authorized = Assert.Single(authorizedAudit);
        Assert.Equal("authorized", authorized.Kind);
        Assert.Null(authorized.PayloadJson); // the operation holon is the full authorization record
        Assert.Equal(1, authorized.RequestsDelta);

        clock.Now = clock.Now.AddSeconds(5);
        var started = await ledger.StartAsync(new UsageStartRequest { UserId = user, OperationId = operation, ConsumingService = "WEB4" }, default);
        Assert.True(started.Started); Assert.False(started.AlreadyStarted); Assert.Equal("executing", started.Status);

        var persisted = await store.Get(LedgerKinds.UsageEvents, operation);
        Assert.Equal("executing", persisted.Status);
        Assert.Equal(clock.Now, persisted.ExecutionStartedAtUtc);
        Assert.Single(await Audit(user)); // still only the authorize entry: start moves no balance

        clock.Now = clock.Now.AddSeconds(5);
        var again = await ledger.StartAsync(new UsageStartRequest { UserId = user, OperationId = operation, ConsumingService = "WEB4" }, default);
        Assert.True(again.Started); Assert.True(again.AlreadyStarted);
        Assert.Equal(clock.Now.AddSeconds(-5), (await store.Get(LedgerKinds.UsageEvents, operation)).ExecutionStartedAtUtc);
    }

    [OurWorldNativeFact]
    public async Task SettleAfterStartLeavesTheAuditTrailOfEveryBalanceMovementAndNothingElse()
    {
        var (user, operation) = await Authorized();
        await ledger.StartAsync(new UsageStartRequest { UserId = user, OperationId = operation, ConsumingService = "WEB4" }, default);
        var (settled, aggregate, already) = await ledger.SettleAsync(user, Settlement(user, operation), default);
        Assert.False(already); Assert.Equal("settled", settled.Status);
        Assert.Equal(1, aggregate.MonthlyRequests);
        Assert.Equal(new[] { "authorized", "settled" }, (await Audit(user)).Select(entry => entry.Kind).Order().ToArray());
        var replay = await ledger.SettleAsync(user, Settlement(user, operation), default);
        Assert.True(replay.AlreadySettled);
        Assert.Equal(2, (await Audit(user)).Count);
    }

    [OurWorldNativeFact]
    public async Task AnExecutingOperationThatLapsesIsRecoveryRequiredAndKeepsItsExposureWithoutAStartAuditRow()
    {
        var (user, operation) = await Authorized();
        await ledger.StartAsync(new UsageStartRequest { UserId = user, OperationId = operation, ConsumingService = "WEB4" }, default);
        clock.Now = clock.Now.AddMinutes(20);
        Assert.Equal(1, await ledger.ExpireAsync(clock.Now, 50, default));
        Assert.Equal("recovery-required", (await store.Get(LedgerKinds.UsageEvents, operation)).Status);
        Assert.Equal(new[] { "authorized", "recovery-required" }, (await Audit(user)).Select(entry => entry.Kind).Order().ToArray());
        Assert.Equal(1, (await ledger.GetAggregateAsync(user, default)).MonthlyRequests); // an executed operation keeps its request count
    }

    [OurWorldNativeFact]
    public async Task AMissingOpeningBalanceMarkerIsRefusedEveryTimeAndOnlyACommittedMarkerIsRemembered()
    {
        var strict = new MongoSubscriptionUsageRepository(store.Store, "billed-request-phases-strict", clock, initializeEmptyLedger: false);
        var user = Guid.NewGuid().ToString("D");
        var request = new UsageStartRequest { UserId = user, OperationId = Guid.NewGuid().ToString("D"), ConsumingService = "WEB4" };
        for (int attempt = 0; attempt < 2; attempt++)
            Assert.Contains("LEGACY_OPENING_BALANCE_REQUIRED", (await Assert.ThrowsAsync<SubscriptionUsageConflictException>(() => strict.StartAsync(request, default))).Message);
        await store.Insert(LedgerKinds.UsageMigrations, new UsageMigrationRecord {
            Id = UsageMigrationRecord.MarkerId, InitializationMode = "test", Actor = "test", CompletedAtUtc = clock.Now });
        // With the marker committed the opening-balance check passes; the operation itself does not exist.
        await Assert.ThrowsAsync<KeyNotFoundException>(() => strict.StartAsync(request, default));
        await Assert.ThrowsAsync<KeyNotFoundException>(() => strict.StartAsync(request, default));
    }
}
