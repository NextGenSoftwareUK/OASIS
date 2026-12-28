using MongoDB.Bson;
using MongoDB.Driver;
using NextGenSoftware.OASIS.API.Core.Services.Subscriptions;
using NextGenSoftware.OASIS.API.DNA;
using NextGenSoftware.OASIS.API.ONODE.WebAPI.Services.Subscription;
using Xunit;

namespace SubscriptionLedger.ProtocolTests;

/// <summary>Unknown-outcome holds leave the user's budget after a period and become platform exposure.</summary>
public sealed class PlatformExposureTests : IAsyncLifetime
{
    private readonly string _databaseName = "exposure_tests_" + Guid.NewGuid().ToString("N");
    private MongoClient _client;
    private MongoSubscriptionUsageRepository _ledger;
    private readonly LedgerClock _clock = new();
    // Long ago: late evidence is billed unless a test sets the date it wants.
    private DateTime? _chargesFrom = DateTime.UnixEpoch;
    private readonly string _user = Guid.NewGuid().ToString("D");
    // A $4 budget at the default 25% allows $1 of platform exposure per user per month.
    private readonly PlatformExposureConfig _rules = new();

    public async Task InitializeAsync()
    {
        string uri = Environment.GetEnvironmentVariable("SUBSCRIPTION_TEST_MONGODB_URI");
        if (string.IsNullOrWhiteSpace(uri)) throw new InvalidOperationException("SUBSCRIPTION_TEST_MONGODB_URI must point to a disposable replica set; integration coverage is never silently skipped.");
        _client = new MongoClient(uri);
        _ledger = new MongoSubscriptionUsageRepository(_client, _databaseName, _clock, _policy, chargesFromUtc: () => _chargesFrom);
        var inventory = await _ledger.GetMigrationInventoryAsync(default);
        await _ledger.ImportOpeningBalanceAsync("test-admin", new UsageOpeningBalanceManifest { MigrationId = Guid.NewGuid().ToString(), ApprovedBy = "test-admin", SourceDigest = inventory.SourceDigest, EvidenceSha256 = new string('a', 64), Signature = new string('b', 64) }, default);
        await _client.GetDatabase(_databaseName).GetCollection<BsonDocument>("subscription_records").InsertOneAsync(
            new BsonDocument { { "_id", _user }, { "PlanId", "enterprise" }, { "Status", "active" } });
    }
    public Task DisposeAsync() => _client == null ? Task.CompletedTask : _client.DropDatabaseAsync(_databaseName);

    private sealed class BudgetPolicy : ISubscriptionUsagePolicyProvider
    {
        public decimal Budget = 4m;
        public SubscriptionUsagePolicy GetPolicy(string planId, int karma) => new() { MonthlyRequestLimit = -1, MonthlyBudgetUsd = Budget };
    }
    private readonly BudgetPolicy _policy = new();

    private Task<PlatformExposureScan> Scan() => _ledger.MoveUnknownOutcomeHoldsAsync(_rules, _clock.Now, 100, default);

    private async Task<SubscriptionUsageEvent> StuckHold(decimal cost = .4m, string grantId = null)
    {
        var op = new SubscriptionUsageEvent {
            OperationId = Guid.NewGuid().ToString("D"), UserId = _user, ConsumingService = "WEB6", GrantId = grantId,
            Endpoint = "POST:/v1/agent/run", MeterCategory = "ai.tokens", Status = "authorized", RequestFingerprint = new string('a', 64),
            RequestedUnits = 100, ReservedCostUsd = cost, AuthorizedAtUtc = _clock.Now, ExpiresAtUtc = _clock.Now.AddMinutes(15) };
        await _ledger.AuthorizeAsync(op, 0, default);
        await _ledger.StartAsync(new UsageStartRequest { OperationId = op.OperationId, UserId = _user, ConsumingService = "WEB6" }, default);
        return op;
    }

    private async Task Expire(TimeSpan afterLease)
    {
        _clock.Now = _clock.Now.AddMinutes(16);
        await _ledger.ExpireAsync(_clock.Now, 100, default);
        _clock.Now = _clock.Now.Add(afterLease);
    }

    private static UsageSettlementRequest Settlement(SubscriptionUsageEvent op, decimal cost) => new() {
        OperationId = op.OperationId, UserId = op.UserId, ConsumingService = op.ConsumingService, Outcome = "succeeded",
        Provider = "test-provider", Model = "test-model", ProviderRequestId = op.OperationId, PromptTokens = 10, Units = 1,
        ActualCostUsd = cost, EstimatedCostUsd = op.ReservedCostUsd, CostSource = "provider-invoice", PricingCatalogueVersion = "test-v1",
        ProviderReceipts = new() { new() { Provider = "test-provider", Model = "test-model", ProviderRequestId = op.OperationId,
            PromptTokens = 10, Units = 1, ActualCostUsd = cost, CostSource = "provider-invoice", PricingCatalogueVersion = "test-v1" } }
    };

    private async Task<string> Status(SubscriptionUsageEvent op) =>
        (await _ledger.GetEventsAsync(_user, 500, default)).Single(x => x.OperationId == op.OperationId).Status;

    private Task<SubscriptionUsageAggregate> Usage(SubscriptionUsageEvent op) => _ledger.GetAggregateForPeriodAsync(_user, op.AuthorizedAtUtc, default);

    [Fact]
    public async Task OnlyRequestsAuthorisedFromTheSwitchOnDateAreBilled()
    {
        // An ordinary request that got an error and a delivered scheduled run look the same: neither is billed.
        var before = await StuckHold();
        _clock.Now = _clock.Now.AddMinutes(1);
        _chargesFrom = _clock.Now;
        var after = await StuckHold();
        _clock.Now = _clock.Now.AddMinutes(20);

        await _ledger.SettleAsync(_user, Settlement(before, .3m), default);
        await _ledger.SettleAsync(_user, Settlement(after, .3m), default);

        Assert.Equal("platform-settled", await Status(before));
        Assert.Equal("settled", await Status(after));
        var usage = await Usage(after);
        Assert.Equal(.3m, usage.SettledCostUsd);
        Assert.Equal(0m, usage.ReservedCostUsd);
    }

    [Fact]
    public async Task ATwentyMinuteCallWithNoDateIsCharged()
    {
        _chargesFrom = null;
        var op = await StuckHold();
        _clock.Now = _clock.Now.AddMinutes(20);

        await _ledger.SettleAsync(_user, Settlement(op, .3m), default);

        Assert.Equal("settled", await Status(op));
    }

    [Fact]
    public async Task ACallSettledWithinItsLeaseIsChargedEvenWithAFutureDate()
    {
        _chargesFrom = _clock.Now.AddDays(30);
        var op = await StuckHold();

        await _ledger.SettleAsync(_user, Settlement(op, .3m), default);

        Assert.Equal("settled", await Status(op));
    }

    [Fact]
    public async Task WithNoDateASettlementADayPastItsLeaseIsNotBilled()
    {
        _chargesFrom = null;
        var op = await StuckHold();
        await Expire(TimeSpan.FromHours(_rules.UnknownOutcomeHoldHours));

        await _ledger.SettleAsync(_user, Settlement(op, .3m), default);

        Assert.Equal("platform-settled", await Status(op));
    }

    [Fact]
    public async Task TwoWorkersAndARestartSettleAnOldChargeOnceAndBillNothing()
    {
        var first = await StuckHold();
        var second = await StuckHold();
        _clock.Now = _clock.Now.AddMinutes(1);
        _chargesFrom = _clock.Now;
        _clock.Now = _clock.Now.AddMinutes(20);

        await Task.WhenAll(_ledger.SettleAsync(_user, Settlement(first, .3m), default), _ledger.SettleAsync(_user, Settlement(first, .3m), default));
        var restarted = new MongoSubscriptionUsageRepository(_client, _databaseName, _clock, _policy, chargesFromUtc: () => _chargesFrom);
        await restarted.SettleAsync(_user, Settlement(first, .3m), default);
        await restarted.SettleAsync(_user, Settlement(second, .2m), default);

        var usage = await Usage(first);
        Assert.Equal(0m, usage.SettledCostUsd);
        Assert.Equal(0m, usage.ReservedCostUsd);
        Assert.Equal("platform-settled", await Status(first));
        Assert.Equal("platform-settled", await Status(second));
    }

    [Fact]
    public async Task HoldMovesOnlyAfterThePeriodAndLeavesBudgetAndGrant()
    {
        await Scan();
        var grant = await _ledger.CreateGrantAsync(_user, new CreateDelegatedUsageGrantRequest {
            ConsumingService = "WEB6", Scope = "web6:schedule:test", Endpoints = new() { "POST:/v1/agent/run" },
            MonthlyBudgetUsd = 1m, MaxOperationCostUsd = .5m, ExpiresAtUtc = _clock.Now.AddDays(30) }, default);
        var op = await StuckHold(grantId: grant.GrantId);
        await Expire(TimeSpan.FromHours(23));
        Assert.Equal(0, (await Scan()).Moved);
        Assert.Equal(.4m, (await Usage(op)).ReservedCostUsd);

        _clock.Now = _clock.Now.AddHours(1);
        Assert.Equal(1, (await Scan()).Moved);

        Assert.Equal("platform-exposure", await Status(op));
        Assert.Equal(0m, (await Usage(op)).ReservedCostUsd);
        Assert.Equal(1, (await Usage(op)).MonthlyRequests);
        Assert.Equal(0m, (await _ledger.GetGrantAsync(grant.GrantId, default)).MonthReservedCostUsd);
        var month = Assert.Single((await _ledger.GetPlatformExposureAsync(_rules, 12, default)).Months);
        Assert.Equal(.4m, month.ExposureUsd);
        Assert.Equal(.4m, month.UnresolvedHeldUsd);
        var record = await _client.GetDatabase(_databaseName).GetCollection<PlatformExposureRecord>("subscription_platform_exposure").Find(x => x.OperationId == op.OperationId).SingleAsync();
        Assert.Null(record.ActualCostUsd);
    }

    [Fact]
    public async Task ThePeriodIsConfigurable()
    {
        _rules.UnknownOutcomeHoldHours = 1;
        await Scan();
        await StuckHold();
        await Expire(TimeSpan.FromHours(1));
        Assert.Equal(1, (await Scan()).Moved);
        _rules.UnknownOutcomeHoldHours = 0;
        await Assert.ThrowsAsync<InvalidOperationException>(Scan);
    }

    [Fact]
    public async Task LateEvidenceIsRecordedOnThePlatformAndNeverChargesTheUser()
    {
        await Scan();
        var op = await StuckHold();
        await Expire(TimeSpan.FromHours(25));
        await Scan();

        var settled = await _ledger.SettleAsync(_user, Settlement(op, .3m), default);
        Assert.False(settled.AlreadySettled);
        Assert.True((await _ledger.SettleAsync(_user, Settlement(op, .3m), default)).AlreadySettled);

        Assert.Equal("platform-settled", await Status(op));
        Assert.Equal(0m, (await Usage(op)).SettledCostUsd);
        Assert.Equal(0m, (await Usage(op)).ReservedCostUsd);
        var month = Assert.Single((await _ledger.GetPlatformExposureAsync(_rules, 12, default)).Months);
        Assert.Equal(.3m, month.ResolvedActualUsd);
        Assert.Equal(.3m, month.ExposureUsd);
        Assert.Equal(0m, month.UnresolvedHeldUsd);
    }

    [Fact]
    public async Task AboveTheMonthlyCapTheHoldStaysAndIsFlaggedOnce()
    {
        await Scan();
        var ops = new[] { await StuckHold(), await StuckHold(), await StuckHold() };
        await Expire(TimeSpan.FromHours(25));

        var scan = await Scan();
        Assert.Equal(2, scan.Moved);
        Assert.Equal(1, scan.Flagged);
        Assert.Equal(0, (await Scan()).Flagged);
        Assert.Equal(.4m, (await Usage(ops[0])).ReservedCostUsd);
        var review = Assert.Single((await _ledger.GetPlatformExposureAsync(_rules, 12, default)).AwaitingAdministrator);
        Assert.Equal("recovery-required", await Status(ops.Single(x => x.OperationId == review.OperationId)));

        // A flagged hold still settles normally when evidence arrives.
        var flagged = ops.Single(x => x.OperationId == review.OperationId);
        await _ledger.SettleAsync(_user, Settlement(flagged, .2m), default);
        Assert.Equal(.2m, (await Usage(flagged)).SettledCostUsd);
    }

    [Fact]
    public async Task APlanWithNoBudgetHasItsOwnCapNeitherZeroNorUnlimited()
    {
        _policy.Budget = 0m; // Enterprise: 0 means unlimited.
        await Scan();
        await StuckHold(30m);
        await StuckHold(30m);
        await Expire(TimeSpan.FromHours(25));
        var scan = await Scan();
        Assert.Equal(50m, _rules.UnlimitedPlanMonthlyUserCapUsd);
        Assert.Equal(1, scan.Moved);
        Assert.Equal(1, scan.Flagged);
    }

    [Fact]
    public async Task ConcurrentScansCannotPassTheCap()
    {
        await Scan();
        for (int i = 0; i < 6; i++) await StuckHold();
        await Expire(TimeSpan.FromHours(25));
        var scans = await Task.WhenAll(Scan(), Scan(), Scan());
        Assert.Equal(2, scans.Sum(x => x.Moved));
        Assert.Equal(4, scans.Sum(x => x.Flagged));
    }

    [Fact]
    public async Task TheMoveAndALateSettlementRaceToExactlyOneOutcome()
    {
        _rules.UnlimitedPlanMonthlyUserCapUsd = 100m;
        _rules.MonthlyUserCapPercentOfAiBudget = 100m;
        await Scan();
        var ops = new List<SubscriptionUsageEvent>();
        for (int i = 0; i < 8; i++) ops.Add(await StuckHold());
        await Expire(TimeSpan.FromHours(25));

        await Task.WhenAll(ops.Select(op => Task.Run(() => _ledger.SettleAsync(_user, Settlement(op, .1m), default))).Cast<Task>().Append(Scan()));

        var usage = await Usage(ops[0]);
        Assert.Equal(0m, usage.ReservedCostUsd);
        var statuses = new List<string>();
        foreach (var op in ops) statuses.Add(await Status(op));
        Assert.All(statuses, status => Assert.Contains(status, new[] { "settled", "platform-settled" }));
        // Whoever won, each cost is counted once: against the user or against the platform.
        Assert.Equal(.1m * statuses.Count(x => x == "settled"), usage.SettledCostUsd);
        var platform = (await _ledger.GetPlatformExposureAsync(_rules, 12, default)).Months.Sum(x => x.ResolvedActualUsd);
        Assert.Equal(.1m * statuses.Count(x => x == "platform-settled"), platform);
    }

    [Fact]
    public async Task TheCapAndTheReportFollowTheMonthTheUsageWasAuthorizedIn()
    {
        _clock.Now = new DateTime(2026, 11, 30, 22, 0, 0, DateTimeKind.Utc);
        await Scan();
        var november = new[] { await StuckHold(.5m), await StuckHold(.5m) };
        _clock.Now = new DateTime(2026, 12, 1, 1, 0, 0, DateTimeKind.Utc);
        var december = await StuckHold(.5m);
        await Expire(TimeSpan.FromHours(25));

        Assert.Equal(3, (await Scan()).Moved);
        var months = (await _ledger.GetPlatformExposureAsync(_rules, 12, default)).Months;
        Assert.Equal(new[] { "2026-12", "2026-11" }, months.Select(x => x.Month));
        Assert.Equal(.5m, months[0].ExposureUsd);
        Assert.Equal(1m, months[1].ExposureUsd);
        Assert.Equal(0m, (await Usage(november[0])).ReservedCostUsd);
        Assert.Equal(0m, (await Usage(december)).ReservedCostUsd);
    }

    [Fact]
    public async Task HoldsThatPredateThePolicyAreOnlyReportedUntilApplied()
    {
        var op = await StuckHold();
        await Expire(TimeSpan.FromHours(25));

        Assert.Equal(0, (await Scan()).Moved);
        var report = await _ledger.GetPlatformExposureAsync(_rules, 12, default);
        Assert.Equal(1, report.ExistingHolds.WouldMove);
        Assert.Equal(.4m, report.ExistingHolds.WouldMoveUsd);
        Assert.False(report.ExistingHolds.ApplyEnabled);
        Assert.Equal("recovery-required", await Status(op));
        Assert.Equal(.4m, (await Usage(op)).ReservedCostUsd);

        _rules.ApplyToExistingHolds = true;
        Assert.Equal(1, (await Scan()).Moved);
    }

    [Fact]
    public async Task PassingTheMonthlyThresholdIsReportedToTheWorker()
    {
        _rules.MonthlyAlertThresholdUsd = .5m;
        await Scan();
        var first = await StuckHold();
        await Expire(TimeSpan.FromHours(25));
        Assert.Empty((await Scan()).MonthsOverThreshold);
        await StuckHold();
        await Expire(TimeSpan.FromHours(25));
        var over = Assert.Single((await Scan()).MonthsOverThreshold);
        Assert.Equal(first.AuthorizedAtUtc.ToString("yyyy-MM"), over.Key);
        Assert.Equal(.8m, over.Value);
    }
}

/// <summary>The dollar caps David approved on 6 December 2026, derived from the budgets WEB4 enforces.</summary>
public sealed class PlatformExposureApprovedCapTests
{
    [Theory]
    [InlineData("free", 0.25)]
    [InlineData("bronze", 1)]
    [InlineData("silver", 3.50)]
    [InlineData("gold", 12.50)]
    [InlineData("enterprise", 50)]
    public void DefaultCapFromTheEnforcedBudgetIsTheApprovedAmount(string plan, double approved) =>
        Assert.Equal((decimal)approved, MongoSubscriptionUsageRepository.UserCap(
            new PlatformExposureConfig(), new SubscriptionUsagePolicyProvider().GetPolicy(plan, 0)));
}
