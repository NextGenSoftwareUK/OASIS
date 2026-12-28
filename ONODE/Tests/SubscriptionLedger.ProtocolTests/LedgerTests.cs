using System.Security.Claims;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.Configuration;
using NextGenSoftware.OASIS.API.Core.Services.Subscriptions;
using NextGenSoftware.OASIS.API.ONODE.WebAPI.Services.Subscription;
using NextGenSoftware.OASIS.API.ONODE.WebAPI.Services.Subscription.Ledger;
using NextGenSoftware.OASIS.API.ONODE.WebAPI.UnitTests;
using NextGenSoftware.OASIS.API.ONODE.WebAPI.UnitTests.Subscription;
using Xunit;
using Xunit.Abstractions;
using static SubscriptionLedger.ProtocolTests.LedgerTestSupport;

namespace SubscriptionLedger.ProtocolTests;

// PORT NOTES (holon ledger). These protocol tests used to drive the raw-MongoDB ledger through a MongoClient, raw collections,
// listIndexes/createIndexes events, Decimal128 inspection and failCommand fail points. The ledger now keeps every record as a holon
// through LedgerStore, so each test runs the real MongoSubscriptionUsageRepository on a real replica-set ledger (TestLedger, one
// throwaway database, dropped on disposal) and arranges/inspects state through TestLedger and LedgerKinds. Every assertion below
// was kept except these, which are intrinsically about raw MongoDB and have no equivalent on holons:
//
//  * ExistingSubscriptionIndexesAreVerifiedWithoutCreatingIndexes: the ledger owns no collections or indexes any more (the one holon
//    store is shared and its structures are Core's), so "verify indexes, never create them" has nothing to observe. Replaced by
//    ConstructingARepositoryWritesNothing: building the repository reads and writes nothing in any ledger kind.
//  * AdminAnalyticsReturnsGroupsInsteadOfNativeLedgerRows: asserted that a Mongo aggregation reply carried 2 grouped rows instead of
//    4096 event rows (command-reply byte counts). Analytics now folds pages of 500 holons in memory with exact decimals; replaced by
//    AdminAnalyticsFoldsEveryPageOfALargeLedgerExactly, which checks the totals and groups over more than two pages.
//  * Decimal128PreservesFractionalCostExactly: asserted the BSON type of the stored cost. Records are stored as one JSON document;
//    the equivalent is DecimalCostSurvivesTheHolonDocumentExactly (event, month bucket and day counter all round-trip the exact decimal).
//  * TransactionFailureRollsBackEventBucketsAndAuditTogether: injected a failCommand error on insert. There is no raw insert to fail;
//    the equivalent is DomainFailureRollsBackEventBucketsAndAuditTogether, which fails a unit of work after it wrote the three kinds.
//  * FreeActivationTransactionRetryPreservesRequestAndRetiredStripeIdentity (now FreeActivationRetryPreservesRequestAndRetiredStripeIdentity): injected a TransientTransactionError on update to force a
//    retry. A retry is now forced by real contention (concurrent first saves of the same record lose a create-only race and re-run).
//  * MigrationBatchesPreserveLegacyExposureAndDoNotOpenGateEarly (now MigrationBatchesDoNotOpenGateEarlyAndCarryOpeningExposure): the legacy raw collections (operations, aggregates, archive) it
//    seeded no longer exist; the reviewed legacy source is canonically empty. The legacy-operation exposure and archive-count assertions
//    have no equivalent and were dropped; batch ordering, gate, replay, digest and carried opening balances are kept.
//  * OpeningBalanceSourceDriftAndIncompleteCoverageAreRejected (now OpeningBalanceSourceDriftAndInvalidBatchPlansAreRejected): "drift" is now a manifest whose digest is not the reviewed source;
//    "incomplete coverage of legacy rows" has no legacy rows to cover and was dropped.

public sealed class MongoLedgerTests : IAsyncLifetime
{
    private const string Scope = "ledger-protocol-tests";
    private TestLedger _store;
    private MongoSubscriptionUsageRepository _ledger;
    private readonly LedgerClock _clock = new();
    private readonly string _user = Guid.NewGuid().ToString("D");
    private readonly FixedPolicyProvider _policy = new();
    private readonly SemaphoreSlim _seedLock = new(1, 1);
    private bool _seeded;
    private readonly ITestOutputHelper _output;
    private static readonly SubscriptionUsagePolicy Unlimited = new() { MonthlyRequestLimit = -1 };

    public MongoLedgerTests(ITestOutputHelper output) => _output = output;

    public async Task InitializeAsync()
    {
        _store = await TestLedger.Create("ledger_protocol");
        _ledger = new MongoSubscriptionUsageRepository(_store.Store, Scope, _clock, _policy);
        await OpenGateAsync(_ledger);
    }

<<<<<<< ../m4/x.ours
    [Fact]
    public async Task TheLegacyOperationCheckUsesAnIndex()
    {
        var plan = await _client.GetDatabase(_databaseName).RunCommandAsync<MongoDB.Bson.BsonDocument>(new MongoDB.Bson.BsonDocument("explain",
            new MongoDB.Bson.BsonDocument { { "find", "subscription_usage_events" }, { "filter", new MongoDB.Bson.BsonDocument("RequestFingerprint", MongoDB.Bson.BsonNull.Value) } }));
        var winning = plan["queryPlanner"]["winningPlan"].ToString();
        Assert.Contains("ix_request_fingerprint", winning);
        Assert.DoesNotContain("COLLSCAN", winning);
    }

    [Fact]
    public void ExistingSubscriptionIndexesAreVerifiedWithoutCreatingIndexes()
    {
        var settings = MongoClientSettings.FromConnectionString(Environment.GetEnvironmentVariable("SUBSCRIPTION_TEST_MONGODB_URI"));
        var observed = new System.Collections.Concurrent.ConcurrentQueue<string>();
        settings.ClusterConfigurator = cluster => cluster.Subscribe<MongoDB.Driver.Core.Events.CommandStartedEvent>(command =>
            observed.Enqueue(command.CommandName));
=======
    public async Task DisposeAsync() { if (_store != null) await _store.DisposeAsync(); }
>>>>>>> ../m4/x.theirs

    private async Task<(TestLedger Store, MongoSubscriptionUsageRepository Ledger)> GatedLedger(string label)
    {
        var store = await TestLedger.Create(label);
        return (store, new MongoSubscriptionUsageRepository(store.Store, "ledger-protocol-" + label, _clock, _policy));
    }

    [OurWorldNativeFact]
    public async Task ConstructingARepositoryWritesNothing()
    {
        await using var store = await TestLedger.Create("ledger_construct");
        _ = new MongoSubscriptionUsageRepository(store.Store, "construct", _clock, _policy);
        _ = new MongoSubscriptionUsageRepository(store.Store, "construct", _clock, _policy, initializeEmptyLedger: true);
        foreach (var kind in new ILedgerKind[] { LedgerKinds.UsageEvents, LedgerKinds.UsageBuckets, LedgerKinds.UsageAudit, LedgerKinds.UsageReceipts,
                     LedgerKinds.UsageMigrations, LedgerKinds.Subscriptions, LedgerKinds.Orders, LedgerKinds.BillingAudit })
            Assert.Equal(0, await store.Count(kind));
    }

    [OurWorldNativeFact]
    public async Task AdminAnalyticsAggregatesNativeBillingAndUsageGroups()
    {
        var from = _clock.Now;
        var to = from.AddDays(1);
        var empty = await _ledger.GetAdminAnalyticsAsync(from, to, default);
        Assert.Equal(0L, empty.UsageOperations);
        Assert.Empty(empty.RevenueByCurrency);

        await _store.Insert(LedgerKinds.Subscriptions,
            new SubscriptionRecord { UserId = _user, PlanId = "bronze", Status = "active" },
            new SubscriptionRecord { UserId = "trial", PlanId = "bronze", Status = "trialing" },
            new SubscriptionRecord { UserId = "former", Status = "cancelled" });
        OrderRecord Order(string id, DateTime at, string currency, decimal amount, string status = "paid") =>
            new() { Id = id, StripeInvoiceId = id, CreatedAt = at, Currency = currency, Amount = amount, Status = status };
        await _store.Insert(LedgerKinds.Orders,
            Order("in_lower", from, "usd", 1.25m), Order("in_upper", from, "USD", 2.50m), Order("in_gbp", from, "GBP", 9.00m),
            Order("in_outside", to, "USD", 100m), Order("in_open", from, "USD", 100m, "open"));
        SubscriptionUsageEvent Usage(DateTime at, string status, long units, decimal cost) => new()
        {
            OperationId = Guid.NewGuid().ToString("D"), AuthorizedAtUtc = at, Status = status, Units = units, SettledCostUsd = cost
        };
        var settled = Usage(from, "settled", 7, .031m); settled.Provider = "real"; settled.Model = "model";
        var failed = Usage(from.AddHours(1), "settled", 2, .002m); failed.Provider = "real"; failed.Model = "model"; failed.Outcome = "failed";
        await _store.Insert(LedgerKinds.UsageEvents, settled, failed, Usage(from.AddHours(2), "expired", 0, 0m), Usage(to, "failed", 100, 100m));

        var report = await _ledger.GetAdminAnalyticsAsync(from, to, default);
        Assert.Equal(3L, report.Customers);
        Assert.Equal(2L, report.ActiveSubscriptions);
        Assert.Equal(2L, report.SubscriptionsByPlan["bronze"]);
        Assert.Equal(1L, report.SubscriptionsByPlan["unknown"]);
        Assert.Equal(3L, report.UsageOperations);
        Assert.Equal(2L, report.FailedOperations);
        Assert.Equal(9L, report.SettledUnits);
        Assert.Equal(.033m, report.UsageCostUsd);
        Assert.Equal(3.75m, report.RevenueUsd);
        Assert.Equal(9m, report.RevenueByCurrency["GBP"]);
        Assert.Equal(2L, report.OperationsByProvider["real"]);
        Assert.Equal(2L, report.OperationsByModel["model"]);
        Assert.Equal(1L, report.OperationsByProvider["unknown"]);
        Assert.Equal(2L, report.OperationsByStatus["settled"]);
    }

    [OurWorldNativeFact]
    public async Task AdminAnalyticsFoldsEveryPageOfALargeLedgerExactly()
    {
        // More than two pages of 500: every page must be folded, none counted twice, with exact decimal totals.
        const int eventCount = 1100;
        var from = _clock.Now;
        var to = from.AddDays(1);
        var fixture = Enumerable.Range(0, eventCount).Select(index => new SubscriptionUsageEvent
        {
            OperationId = Guid.NewGuid().ToString("D"), AuthorizedAtUtc = from.AddSeconds(index), Status = "settled", Units = 1, SettledCostUsd = .001m,
            Provider = index % 2 == 0 ? "native-a" : "native-b", Model = "model"
        }).ToArray();
        foreach (var chunk in fixture.Chunk(50)) await _store.Insert(LedgerKinds.UsageEvents, chunk);

        var report = await _ledger.GetAdminAnalyticsAsync(from, to, default);
        Assert.Equal((long)eventCount, report.UsageOperations);
        Assert.Equal((long)eventCount, report.SettledUnits);
        Assert.Equal(eventCount * .001m, report.UsageCostUsd);
        Assert.Equal(eventCount / 2L, report.OperationsByProvider["native-a"]);
        Assert.Equal(eventCount / 2L, report.OperationsByProvider["native-b"]);
        Assert.Equal((long)eventCount, report.OperationsByStatus["settled"]);
        _output.WriteLine($"Folded {eventCount} usage holons over {(eventCount + 499) / 500} pages into 2 provider groups.");
    }

    private sealed class FixedPolicyProvider : ISubscriptionUsagePolicyProvider
    {
        public SubscriptionUsagePolicy Current = Unlimited;
        public SubscriptionUsagePolicy GetPolicy(string planId, int karma) => Current;
    }

    private async Task EnsureSubscription()
    {
        await _seedLock.WaitAsync();
        try
        {
            if (_seeded) return;
            await _store.Insert(LedgerKinds.Subscriptions, ActiveSubscription(_user));
            _seeded = true;
        }
        finally { _seedLock.Release(); }
    }
    private async Task<(SubscriptionUsageEvent Event, SubscriptionUsageAggregate Aggregate)> Authorize(SubscriptionUsageEvent operation, SubscriptionUsagePolicy policy, CancellationToken ct)
    {
        _policy.Current = policy;
        await EnsureSubscription();
        return await Contended(() => _ledger.AuthorizeAsync(operation, 0, ct));
    }
    private SubscriptionUsageEvent Reservation(long units = 10, decimal cost = .05m, string service = "WEB6") => new() {
        OperationId = Guid.NewGuid().ToString("D"), UserId = _user, ConsumingService = service,
        Endpoint = "POST:/api/chat", MeterCategory = "ai.tokens", Status = "authorized", RequestFingerprint = new string('a', 64),
        RequestedUnits = units, ReservedCostUsd = cost, AuthorizedAtUtc = _clock.Now, ExpiresAtUtc = _clock.Now.AddMinutes(15)
    };
    private UsageSettlementRequest Settlement(SubscriptionUsageEvent op, decimal cost = .03m, long tokens = 7, string outcome = "succeeded") => new() {
        OperationId = op.OperationId, UserId = op.UserId, ConsumingService = op.ConsumingService, Outcome = outcome,
        Provider = "test-provider", Model = "test-model", ProviderRequestId = op.OperationId,
        PromptTokens = tokens, CompletionTokens = 0, Units = 1, ActualCostUsd = cost, EstimatedCostUsd = op.ReservedCostUsd,
        CostSource = "provider-invoice", PricingCatalogueVersion = "test-v1",
        ProviderReceipts = new() { new() { Provider = "test-provider", Model = "test-model", ProviderRequestId = op.OperationId,
            PromptTokens = tokens, Units = 1, ActualCostUsd = cost, CostSource = "provider-invoice", PricingCatalogueVersion = "test-v1" } }
    };
    private async Task Start(SubscriptionUsageEvent op) => await _ledger.StartAsync(new UsageStartRequest {
        OperationId = op.OperationId, UserId = op.UserId, ConsumingService = op.ConsumingService }, default);
    private async Task<SubscriptionUsageEvent> AuthorizeAndStart()
    {
        var op = Reservation();
        await Authorize(op, Unlimited, default);
        await Start(op);
        return op;
    }

    [OurWorldNativeTheory]
    [InlineData("WEB4")][InlineData("WEB5")][InlineData("WEB6")][InlineData("WEB7")][InlineData("WEB8")][InlineData("WEB9")][InlineData("WEB10")]
    public async Task EveryServiceUsesSameLedgerProtocol(string service)
    {
        var op = Reservation(service: service);
        await Authorize(op, Unlimited, default); await Start(op);
        var result = await _ledger.SettleAsync(_user, Settlement(op), default);
        Assert.False(result.AlreadySettled); Assert.Equal("settled", result.Event.Status);
        Assert.Equal(7, result.Aggregate.DailyTokens); Assert.Equal(0, result.Aggregate.ReservedUnits);
        Assert.Equal(.03m, result.Aggregate.SettledCostUsd); Assert.Equal(0, result.Aggregate.ReservedCostUsd);
        // authorized + settled: starting an operation writes only the operation, no audit row.
        Assert.Equal(2, (await _ledger.GetAuditAsync(_user, null, 100, default)).Count);
    }

    [OurWorldNativeFact]
    public async Task ConcurrentFirstBucketCreationNeverOversubscribesTokenReservation()
    {
        var policy = new SubscriptionUsagePolicy { MonthlyRequestLimit = -1, DailyTokenLimit = 100 };
        var results = await Task.WhenAll(Enumerable.Range(0, 40).Select(async _ => {
            try { await Authorize(Reservation(), policy, default); return true; }
            catch (SubscriptionUsageLimitException ex) { Assert.Equal("DAILY_TOKEN_LIMIT_EXCEEDED", ex.Code); return false; }
        }));
        Assert.Equal(10, results.Count(x => x));
        var aggregate = await _ledger.GetAggregateAsync(_user, default);
        Assert.Equal(10, aggregate.MonthlyRequests); Assert.Equal(100, aggregate.ReservedUnits);
        Assert.Equal(10, (await _ledger.GetAuditAsync(_user, null, 100, default)).Count);
    }

    [OurWorldNativeTheory]
    [InlineData("monthly")][InlineData("daily")][InlineData("budget")]
    public async Task ConcurrentReservationLimitsAreAtomic(string dimension)
    {
        var policy = new SubscriptionUsagePolicy { MonthlyRequestLimit = dimension == "monthly" ? 3 : -1,
            DailyCallLimit = dimension == "daily" ? 3 : 0, MonthlyBudgetUsd = dimension == "budget" ? .15m : 0 };
        var outcomes = await Task.WhenAll(Enumerable.Range(0, 12).Select(async _ => {
            try { await Authorize(Reservation(), policy, default); return true; }
            catch (SubscriptionUsageLimitException) { return false; }
        }));
        Assert.Equal(3, outcomes.Count(x => x));
    }

    [OurWorldNativeFact]
    public async Task ConcurrentSameIdRetriesChargeExactlyOnce()
    {
        var op = Reservation();
        var reservations = await Task.WhenAll(Enumerable.Range(0, 20).Select(_ => Authorize(op, Unlimited, default)));
        Assert.Single(reservations, x => !x.Event.AlreadyAuthorized);
        await Start(op);
        var settlement = Settlement(op);
        var settlements = await Task.WhenAll(Enumerable.Range(0, 20).Select(_ => Contended(() => _ledger.SettleAsync(_user, settlement, default))));
        Assert.Single(settlements, x => !x.AlreadySettled);
        Assert.Equal(.03m, (await _ledger.GetAggregateAsync(_user, default)).SettledCostUsd);
        Assert.Equal(2, (await _ledger.GetAuditAsync(_user, null, 100, default)).Count);
    }

    [OurWorldNativeFact]
    public async Task DifferentAuthorizationPayloadCannotReuseOperationId()
    {
        var op = Reservation(); await Authorize(op, Unlimited, default);
        op.RequestFingerprint = new string('b', 64);
        await Assert.ThrowsAsync<SubscriptionUsageConflictException>(() => Authorize(op, Unlimited, default));
    }

    [OurWorldNativeTheory]
    [InlineData("user")][InlineData("service")]
    public async Task OwnershipAppliesToReserveStartAndSettlement(string attack)
    {
        var op = await AuthorizeAndStart();
        var settlement = Settlement(op);
        if (attack == "user") { op.UserId = Guid.NewGuid().ToString("D"); settlement.UserId = op.UserId; }
        else { op.ConsumingService = "WEB7"; settlement.ConsumingService = op.ConsumingService; }
        await Assert.ThrowsAsync<SubscriptionUsageConflictException>(() => Authorize(op, Unlimited, default));
        await Assert.ThrowsAsync<SubscriptionUsageConflictException>(() => Start(op));
        await Assert.ThrowsAsync<SubscriptionUsageConflictException>(() => _ledger.SettleAsync(op.UserId, settlement, default));
    }

    [OurWorldNativeTheory]
    [InlineData("succeeded")][InlineData("failed")][InlineData("cancelled")]
    public async Task EveryOutcomePreservesActualProviderCharge(string outcome)
    {
        var op = await AuthorizeAndStart();
        await _ledger.SettleAsync(_user, Settlement(op, outcome: outcome), default);
        var aggregate = await _ledger.GetAggregateAsync(_user, default);
        Assert.Equal(.03m, aggregate.SettledCostUsd); Assert.Equal(7, aggregate.DailyTokens);
    }

    [OurWorldNativeFact]
    public async Task SettlementRequiresExecutionStart()
    {
        var op = Reservation(); await Authorize(op, Unlimited, default);
        await Assert.ThrowsAsync<SubscriptionUsageConflictException>(() => _ledger.SettleAsync(_user, Settlement(op), default));
    }

    [OurWorldNativeFact]
    public async Task ExpiryReleasesOnlyUnstartedReservationsAndCannotReauthorize()
    {
        var op = Reservation(); await Authorize(op, Unlimited, default);
        _clock.Now = _clock.Now.AddHours(1);
        Assert.Equal(1, await _ledger.ExpireAsync(_clock.Now, 50, default));
        Assert.Equal(0, await _ledger.ExpireAsync(_clock.Now, 50, default));
        var aggregate = await _ledger.GetAggregateAsync(_user, default);
        Assert.Equal(0, aggregate.MonthlyRequests); Assert.Equal(0, aggregate.ReservedUnits); Assert.Equal(0, aggregate.ReservedCostUsd);
        await Assert.ThrowsAsync<SubscriptionUsageConflictException>(() => Start(op));
        var retry = await Authorize(op, Unlimited, default);
        Assert.True(retry.Event.AlreadyAuthorized); Assert.Equal("expired", retry.Event.Status);
    }

    [OurWorldNativeFact]
    public async Task ExpiredExecutionKeepsExposureAndCanSettleAfterCrash()
    {
        var op = await AuthorizeAndStart(); _clock.Now = _clock.Now.AddHours(1);
        await _ledger.ExpireAsync(_clock.Now, 50, default);
        var aggregate = await _ledger.GetAggregateAsync(_user, default);
        Assert.Equal(.05m, aggregate.ReservedCostUsd); Assert.Equal(10, aggregate.ReservedUnits);
        Assert.Equal("recovery-required", (await _ledger.GetEventsAsync(_user, 1, default))[0].Status);
        // A new repository instance models process restart; no in-memory state is necessary.
        _ledger = new MongoSubscriptionUsageRepository(_store.Store, Scope, _clock, _policy);
        await _ledger.SettleAsync(_user, Settlement(op), default);
        Assert.Equal(.03m, (await _ledger.GetAggregateAsync(_user, default)).SettledCostUsd);
    }

    [OurWorldNativeFact]
    public async Task SettlementAndExpiryRaceNeverLoseOrDoubleReleaseReservation()
    {
        var op = await AuthorizeAndStart(); _clock.Now = _clock.Now.AddHours(1);
        await Task.WhenAll(Contended(() => _ledger.ExpireAsync(_clock.Now, 50, default)), Contended(() => _ledger.SettleAsync(_user, Settlement(op), default)));
        var aggregate = await _ledger.GetAggregateAsync(_user, default);
        Assert.Equal(0, aggregate.ReservedCostUsd); Assert.Equal(0, aggregate.ReservedUnits); Assert.Equal(.03m, aggregate.SettledCostUsd);
    }

    [OurWorldNativeFact]
    public async Task LateSettlementNeverResetsCurrentDailyOrMonthlyCounters()
    {
        _clock.Now = new DateTime(2026, 9, 30, 23, 59, 0, DateTimeKind.Utc);
        var old = await AuthorizeAndStart(); _clock.Now = _clock.Now.AddMinutes(2);
        var current = await AuthorizeAndStart();
        await _ledger.SettleAsync(_user, Settlement(current), default);
        await _ledger.SettleAsync(_user, Settlement(old), default);
        var today = await _ledger.GetAggregateAsync(_user, default);
        var previous = await _ledger.GetAggregateForPeriodAsync(_user, old.AuthorizedAtUtc, default);
        Assert.Equal(1, today.MonthlyRequests); Assert.Equal(1, today.DailyCalls); Assert.Equal(7, today.DailyTokens);
        Assert.Equal(1, previous.MonthlyRequests); Assert.Equal(7, previous.DailyTokens);
    }

    [OurWorldNativeFact]
    public async Task SettlementFingerprintRejectsChangedEvidenceEvenWhenPriceMatches()
    {
        var op = await AuthorizeAndStart(); var settlement = Settlement(op);
        await _ledger.SettleAsync(_user, settlement, default);
        settlement.EstimatedCostUsd += .01m;
        await Assert.ThrowsAsync<SubscriptionUsageConflictException>(() => _ledger.SettleAsync(_user, settlement, default));
    }

    [OurWorldNativeTheory]
    [InlineData(10,3,7)] [InlineData(3,10,0)]
    public async Task NativeFeesNetOnceAndRetainImmutableEvidence(int fee,int rebate,int expected)
    {
        var op=await AuthorizeAndStart();var id=Guid.Parse(op.OperationId);
        UsageProviderReceipt Native(string request,decimal cost)=>new(){Provider="SuiOASIS",ProviderRequestId=request,Units=1,
            ActualCostUsd=Math.Max(0,cost),CostSource="verified-native-fixture",PricingCatalogueVersion="fixture-v1",
            NativeFeeValuations=new(){new(id,"SuiOASIS",request,"MIST",Math.Sign(cost).ToString(),cost,"test-only-price","v1",_clock.Now)}};
        var settlement=Settlement(op,expected,tokens:0);settlement.Provider="SuiOASIS";settlement.Units=2;
        settlement.ProviderReceipts=new(){Native("native-fee",fee),Native("native-rebate",-rebate)};
        await Task.WhenAll(Enumerable.Range(0,8).Select(_=>Contended(()=>_ledger.SettleAsync(_user,settlement,default))));
        Assert.Equal((decimal)expected,(await _ledger.GetAggregateAsync(_user,default)).SettledCostUsd);
        var stored=(await _ledger.GetEventsAsync(_user,10,default)).Single();
        Assert.Contains("NativeFeeValuations",stored.ProviderReceiptsJson);
        await Assert.ThrowsAsync<SubscriptionUsageConflictException>(()=>_ledger.CorrectAsync("admin",new UsageCorrectionRequest{
            CorrectionId=Guid.NewGuid().ToString("D"),OperationId=op.OperationId,CorrectionKind="provider-measurement",
            Provider="SuiOASIS",ProviderRequestId="native-fee",Reason="Cannot replace signed evidence with a delta",EvidenceReference="test-only"},default));
        var original=settlement.ProviderReceipts[1].NativeFeeValuations[0];
        settlement.ProviderReceipts[1].NativeFeeValuations[0]=original with {ValuationVersion="changed-but-same-cost"};
        await Assert.ThrowsAsync<SubscriptionUsageConflictException>(()=>_ledger.SettleAsync(_user,settlement,default));
        var other=await AuthorizeAndStart();settlement.OperationId=other.OperationId;
        foreach(var receipt in settlement.ProviderReceipts)
            receipt.NativeFeeValuations[0]=receipt.NativeFeeValuations[0] with {OperationId=Guid.Parse(other.OperationId)};
        await Assert.ThrowsAsync<SubscriptionUsageConflictException>(()=>_ledger.SettleAsync(_user,settlement,default));
        Assert.Equal((decimal)expected,(await _ledger.GetAggregateAsync(_user,default)).SettledCostUsd);
    }

    [OurWorldNativeFact]
    public async Task ReceiptCannotBeChargedToTwoOperations()
    {
        var first = await AuthorizeAndStart(); var second = await AuthorizeAndStart();
        var firstSettlement = Settlement(first); await _ledger.SettleAsync(_user, firstSettlement, default);
        var duplicate = Settlement(second); duplicate.ProviderRequestId = first.OperationId; duplicate.ProviderReceipts[0].ProviderRequestId = first.OperationId;
        await Assert.ThrowsAsync<SubscriptionUsageConflictException>(() => _ledger.SettleAsync(_user, duplicate, default));
        Assert.Equal(.03m, (await _ledger.GetAggregateAsync(_user, default)).SettledCostUsd);
    }

    [OurWorldNativeFact]
    public async Task CorrectionsAreIdempotentAppendOnlyAndProhibitOverRefunds()
    {
        var op = await AuthorizeAndStart(); await _ledger.SettleAsync(_user, Settlement(op), default);
        var correction = new UsageCorrectionRequest { CorrectionId = Guid.NewGuid().ToString(), OperationId = op.OperationId,
            CorrectionKind = "billing-adjustment", CostDeltaUsd = -.01m, UnitsDelta = -2, Reason = "Provider refund", EvidenceReference = "provider:refund:123" };
        var first = await _ledger.CorrectAsync("admin", correction, default);
        var retry = await _ledger.CorrectAsync("admin", correction, default); Assert.Equal(first.Id, retry.Id);
        var projection = (await _ledger.GetEventsAsync(_user, 10, default)).Single();
        Assert.Equal(.03m, projection.SettledCostUsd);
        Assert.Equal(.02m, (await _ledger.GetAggregateAsync(_user, default)).SettledCostUsd);
        Assert.Equal(3, (await _ledger.GetAuditAsync(_user, null, 100, default)).Count);
        correction.CorrectionId = Guid.NewGuid().ToString(); correction.CostDeltaUsd = -.03m;
        await Assert.ThrowsAsync<SubscriptionUsageConflictException>(() => _ledger.CorrectAsync("admin", correction, default));
    }

    [OurWorldNativeFact]
    public async Task ConcurrentCorrectionsCannotOverRefundOperation()
    {
        var op = await AuthorizeAndStart(); await _ledger.SettleAsync(_user, Settlement(op), default);
        var results = await Task.WhenAll(Enumerable.Range(0, 10).Select(async _ => {
            try { await Contended(() => _ledger.CorrectAsync("admin", new UsageCorrectionRequest { CorrectionId = Guid.NewGuid().ToString(),
                OperationId = op.OperationId, CorrectionKind = "billing-adjustment", CostDeltaUsd = -.01m, Reason = "Verified refund", EvidenceReference = "refund:123" }, default)); return true; }
            catch (SubscriptionUsageConflictException) { return false; }
        }));
        Assert.Equal(3, results.Count(x => x));
        Assert.Equal(0m, (await _ledger.GetAggregateAsync(_user, default)).SettledCostUsd);
    }

    [OurWorldNativeFact]
    public async Task DecimalCostSurvivesTheHolonDocumentExactly()
    {
        var op = await AuthorizeAndStart(); const decimal cost = 0.000000123456789012345678901m;
        await _ledger.SettleAsync(_user, Settlement(op, cost), default);
        Assert.Equal(cost, (await _ledger.GetAggregateAsync(_user, default)).SettledCostUsd);
        // The stored holons themselves (not only the aggregate view) hold the exact decimal.
        Assert.Equal(cost, (await _store.Get(LedgerKinds.UsageEvents, op.OperationId)).SettledCostUsd);
        var month = await _store.Get(LedgerKinds.UsageBuckets, _user + ":month:2026-09");
        Assert.Equal(cost, month.SettledCostUsd);
        Assert.Equal(cost, month.Days["2026-09-22"].SettledCostUsd);
    }

    [OurWorldNativeFact]
    public async Task AuditCursorUsesTimestampAndIdWithoutDroppingTies()
    {
        var op = await AuthorizeAndStart(); await _ledger.SettleAsync(_user, Settlement(op), default);
        var first = await _ledger.GetAuditAsync(_user, null, 1, default);
        var second = await _ledger.GetAuditAsync(_user, first.Last().Id, 1, default);
        Assert.Equal(2, first.Concat(second).Select(x => x.Id).Distinct().Count());
    }

    [OurWorldNativeFact]
    public async Task EquivalentDecimalScalesAreIdempotent()
    {
        var op = await AuthorizeAndStart(); var settlement = Settlement(op, .10m);
        await _ledger.SettleAsync(_user, settlement, default);
        settlement.ActualCostUsd = .1m; settlement.ProviderReceipts[0].ActualCostUsd = .1m;
        Assert.True((await _ledger.SettleAsync(_user, settlement, default)).AlreadySettled);
    }

    [OurWorldNativeTheory]
    [InlineData("actual")][InlineData("negative")][InlineData("provider")][InlineData("source")]
    [InlineData("version")][InlineData("receipt")][InlineData("totals")][InlineData("outcome")]
    public async Task InvalidMeasuredSettlementNeverMutatesLedger(string invalid)
    {
        var op = await AuthorizeAndStart(); var settlement = Settlement(op);
        switch (invalid)
        {
            case "actual": settlement.ActualCostUsd = null; break;
            case "negative": settlement.PromptTokens = -1; break;
            case "provider": settlement.Provider = ""; break;
            case "source": settlement.CostSource = ""; break;
            case "version": settlement.PricingCatalogueVersion = ""; break;
            case "receipt": settlement.ProviderReceipts.Clear(); break;
            case "totals": settlement.ActualCostUsd = .04m; break;
            case "outcome": settlement.Outcome = "unknown"; break;
        }
        await Assert.ThrowsAsync<ArgumentException>(() => _ledger.SettleAsync(_user, settlement, default));
        var aggregate = await _ledger.GetAggregateAsync(_user, default);
        Assert.Equal(0, aggregate.SettledCostUsd); Assert.Equal(.05m, aggregate.ReservedCostUsd);
    }

    [OurWorldNativeFact]
    public async Task MigrationBatchesDoNotOpenGateEarlyAndCarryOpeningExposure()
    {
        var (store, ledger) = await GatedLedger("ledger_migration");
        await using var _ = store;
        await store.Insert(LedgerKinds.Subscriptions, ActiveSubscription(_user));
        var inventory = await ledger.GetMigrationInventoryAsync(default);
        var batch = new UsageOpeningBalanceManifest {
            MigrationId = Guid.NewGuid().ToString(), ApprovedBy = "admin", SourceDigest = inventory.SourceDigest,
            EvidenceSha256 = new string('a', 64), Signature = new string('b', 64), BatchCount = 2, BatchIndex = 0,
            Balances = new() { new() { UserId = _user, Day = "2026-09-22", Requests = 5, ReservedTokens = 10, ReservedCostUsd = .05m } }
        };
        await ledger.ImportOpeningBalanceAsync("admin", batch, default);
        Assert.False((await ledger.GetMigrationInventoryAsync(default)).AlreadyImported);
        await Assert.ThrowsAsync<SubscriptionUsageConflictException>(() => ledger.AuthorizeAsync(Reservation(), 0, default));
        Assert.Equal(batch.MigrationId, await ledger.ImportOpeningBalanceAsync("admin", batch, default));
        batch.BatchIndex = 1; batch.Balances = new() { new() { UserId = _user, Day = "2026-09-23", Requests = 2 } };
        await ledger.ImportOpeningBalanceAsync("admin", batch, default);
        Assert.True((await ledger.GetMigrationInventoryAsync(default)).AlreadyImported);
        Assert.Equal(inventory.SourceDigest, (await ledger.GetMigrationInventoryAsync(default)).SourceDigest);
        var aggregate = await ledger.GetAggregateAsync(_user, default);
        Assert.Equal(7, aggregate.MonthlyRequests);
        Assert.Equal(10, aggregate.ReservedUnits); Assert.Equal(.05m, aggregate.ReservedCostUsd);
        await ledger.AuthorizeAsync(Reservation(), 0, default);
    }

    [OurWorldNativeFact]
    public async Task ConcurrentOpeningBalanceBatchesFinalizeExactlyOnce()
    {
        var (store, ledger) = await GatedLedger("ledger_migration_concurrent");
        await using var _ = store;
        var inventory = await ledger.GetMigrationInventoryAsync(default); string id = Guid.NewGuid().ToString();
        await Task.WhenAll(Enumerable.Range(0, 8).Select(index => Contended(() => ledger.ImportOpeningBalanceAsync("admin", new UsageOpeningBalanceManifest {
            MigrationId = id, ApprovedBy = "admin", SourceDigest = inventory.SourceDigest, EvidenceSha256 = new string('a', 64), Signature = new string('b', 64),
            BatchCount = 8, BatchIndex = index, Balances = new() { new() { UserId = _user, Day = $"2026-09-{index + 1:D2}", Requests = 1 } }
        }, default))));
        Assert.True((await ledger.GetMigrationInventoryAsync(default)).AlreadyImported);
        Assert.Equal(8, (await ledger.GetAggregateAsync(_user, default)).MonthlyRequests);
        Assert.Equal(8, (await ledger.GetAuditAsync(_user, null, 100, default)).Count);
    }

    [OurWorldNativeFact]
    public async Task OpeningBalanceSourceDriftAndInvalidBatchPlansAreRejected()
    {
        var (store, ledger) = await GatedLedger("ledger_migration_drift");
        await using var _ = store;
        var inventory = await ledger.GetMigrationInventoryAsync(default);
        var manifest = new UsageOpeningBalanceManifest { MigrationId = Guid.NewGuid().ToString(), ApprovedBy = "admin", SourceDigest = new string('0', 64),
            EvidenceSha256 = new string('a', 64), Signature = new string('b', 64) };
        // A digest that is not the reviewed source: the source changed (or was never reviewed).
        await Assert.ThrowsAsync<SubscriptionUsageConflictException>(() => ledger.ImportOpeningBalanceAsync("admin", manifest, default));
        manifest.SourceDigest = inventory.SourceDigest; manifest.BatchCount = 0;
        await Assert.ThrowsAsync<ArgumentException>(() => ledger.ImportOpeningBalanceAsync("admin", manifest, default));
        Assert.False((await ledger.GetMigrationInventoryAsync(default)).AlreadyImported);
    }

    [OurWorldNativeFact]
    public async Task ReviewedLegacySubscriptionsAndInvoicesImportWithoutRuntimeFallback()
    {
        var (store, ledger) = await GatedLedger("ledger_migration_billing");
        await using var _ = store;
        var inventory = await ledger.GetMigrationInventoryAsync(default);
        var manifest = new UsageOpeningBalanceManifest { MigrationId = Guid.NewGuid().ToString(), ApprovedBy = "admin", SourceDigest = inventory.SourceDigest,
            EvidenceSha256 = new string('a', 64), Signature = new string('b', 64), Subscriptions = new() { CanonicalSubscription() }, Orders = new() { Invoice() } };
        await ledger.ImportOpeningBalanceAsync("admin", manifest, default);
        Assert.Equal(manifest.MigrationId, await ledger.ImportOpeningBalanceAsync("admin", manifest, default));
        Assert.Equal("bronze", (await ledger.GetSubscriptionAsync(_user)).PlanId); Assert.Single(await ledger.GetOrdersAsync(_user));
        Assert.Null(await ledger.GetSubscriptionAsync(Guid.NewGuid().ToString()));
        Assert.Equal(2, await store.Count(LedgerKinds.BillingAudit));
    }

    [OurWorldNativeFact]
    public async Task BillingCannotBypassIncompleteOpeningBalanceFence()
    {
        var (store, ledger) = await GatedLedger("ledger_migration_fence");
        await using var _ = store;
        await Assert.ThrowsAsync<SubscriptionUsageConflictException>(() => ledger.SaveSubscriptionAsync(new SubscriptionRecord { UserId = _user, PlanId = "free", Status = "active" }));
        await Assert.ThrowsAsync<SubscriptionUsageConflictException>(() => ledger.AddOrderAsync(Invoice()));
        await Assert.ThrowsAsync<SubscriptionUsageConflictException>(() => ledger.ApplyStripeEventAsync("evt_one", new string('a', 64), _user, _clock.Now,
            _ => Task.FromResult(CanonicalSubscription()), null, default));
    }

    [OurWorldNativeFact]
    public async Task StripeInvoiceOwnerMismatchRollsBackSubscriptionMutation()
    {
        var invoice = Invoice(); invoice.UserId = Guid.NewGuid().ToString();
        await Assert.ThrowsAsync<SubscriptionUsageConflictException>(() => _ledger.ApplyStripeEventAsync("evt_one", new string('a', 64), _user, _clock.Now,
            _ => Task.FromResult(CanonicalSubscription()), invoice, default));
        Assert.Null(await _ledger.GetSubscriptionAsync(_user)); Assert.Empty(await _ledger.GetOrdersAsync(_user));
    }
    private sealed class BlockingPolicyProvider : ISubscriptionUsagePolicyProvider
    {
        public readonly TaskCompletionSource Entered = new(TaskCreationOptions.RunContinuationsAsynchronously);
        public readonly TaskCompletionSource Release = new(TaskCreationOptions.RunContinuationsAsynchronously);
        private int _calls;
        public SubscriptionUsagePolicy GetPolicy(string planId, int karma)
        {
            if (Interlocked.Increment(ref _calls) == 1) { Entered.SetResult(); Release.Task.GetAwaiter().GetResult(); }
            return new SubscriptionUsagePolicyProvider().GetPolicy(planId, karma);
        }
    }

    [OurWorldNativeTheory]
    [InlineData("cancelled")][InlineData("downgrade")]
    public async Task SubscriptionChangesBeforeReservationCommitAreRechecked(string change)
    {
        await _ledger.ApplyStripeEventAsync("evt_active", new string('a', 64), _user, _clock.Now,
            _ => Task.FromResult(CanonicalSubscription()), null, default);
        var policies = new BlockingPolicyProvider();
        var concurrent = new MongoSubscriptionUsageRepository(_store.Store, Scope, _clock, policies);
        var op = Reservation(units: change == "downgrade" ? 60000 : 10);
        var reservation = concurrent.AuthorizeAsync(op, 0, default);
        await policies.Entered.Task;
        await _ledger.ApplyStripeEventAsync("evt_changed", new string('b', 64), _user, _clock.Now, _ => {
            var record = CanonicalSubscription(plan: change == "downgrade" ? "free" : "bronze");
            if (change == "cancelled") record.Status = "canceled";
            return Task.FromResult(record);
        }, null, default);
        policies.Release.SetResult();
        var error = await Assert.ThrowsAsync<SubscriptionUsageLimitException>(() => reservation);
        Assert.Equal(change == "cancelled" ? "INACTIVE_SUBSCRIPTION" : "DAILY_TOKEN_LIMIT_EXCEEDED", error.Code);
        Assert.Empty(await _ledger.GetEventsAsync(_user, 100, default));
        Assert.Equal(0, (await _ledger.GetAggregateAsync(_user, default)).MonthlyRequests);
    }
    [OurWorldNativeTheory]
    [InlineData("valid")][InlineData("other-receipt")][InlineData("half-binding")][InlineData("billing-bound")][InlineData("missing-kind")]
    public async Task ProviderCorrectionsRequireExplicitOwnedReceiptBinding(string mode)
    {
        var operation = await AuthorizeAndStart(); await _ledger.SettleAsync(_user, Settlement(operation), default);
        var correction = new UsageCorrectionRequest { CorrectionId = Guid.NewGuid().ToString(), OperationId = operation.OperationId,
            CorrectionKind = mode == "missing-kind" ? null : mode == "billing-bound" ? "billing-adjustment" : "provider-measurement", Provider = "test-provider",
            ProviderRequestId = mode == "half-binding" ? null : mode == "other-receipt" ? Guid.NewGuid().ToString() : operation.OperationId,
            CostDeltaUsd = .01m, Reason = "Provider invoice reconciliation", EvidenceReference = "invoice:123" };
        if (mode == "other-receipt")
            await Assert.ThrowsAsync<SubscriptionUsageConflictException>(() => _ledger.CorrectAsync("admin", correction, default));
        else if (mode != "valid")
            await Assert.ThrowsAsync<ArgumentException>(() => _ledger.CorrectAsync("admin", correction, default));
        else
        {
            var applied = await _ledger.CorrectAsync("admin", correction, default);
            Assert.Equal("provider-measurement", applied.CorrectionKind); Assert.Equal(operation.OperationId, applied.ProviderRequestId);
            Assert.Equal(applied.Id, (await _ledger.CorrectAsync("admin", correction, default)).Id);
            Assert.Equal(.04m, (await _ledger.GetAggregateAsync(_user, default)).SettledCostUsd);
            Assert.Equal(.03m, (await _ledger.GetEventsAsync(_user, 1, default)).Single().SettledCostUsd);
        }
    }
    [OurWorldNativeFact]
    public async Task OldCancelledStripeEventCannotUndoSubsequentFreeActivation()
    {
        Task<SubscriptionRecord> Canceled(CancellationToken _) { var record = CanonicalSubscription(); record.Status = "canceled"; return Task.FromResult(record); }
        await _ledger.ApplyStripeEventAsync("evt_canceled", new string('a', 64), _user, _clock.Now, Canceled, null, default);
        await _ledger.SaveSubscriptionAsync(new SubscriptionRecord { UserId = _user, PlanId = "free", Status = "active" });
        await _ledger.ApplyStripeEventAsync("evt_old_canceled", new string('b', 64), _user, _clock.Now, Canceled, null, default);
        var current = await _ledger.GetSubscriptionAsync(_user);
        Assert.Equal("free", current.PlanId); Assert.Equal("active", current.Status);
    }
    [OurWorldNativeFact]
    public async Task FreeActivationRetryPreservesRequestAndRetiredStripeIdentity()
    {
        await _ledger.ApplyStripeEventAsync("evt_canceled", new string('a', 64), _user, _clock.Now, _ => {
            var record = CanonicalSubscription(); record.Status = "canceled"; return Task.FromResult(record);
        }, null, default);
        // Model a stored legacy preference; new public activation requires explicit consent.
        await _store.Update(LedgerKinds.Subscriptions, _user, record => record.PayAsYouGoEnabled = true);
        var request = new SubscriptionRecord { UserId = _user, PlanId = "free", Status = "active" };
        // Concurrent activations race on the same record: the losers re-run their whole unit of work (a real retry),
        // which must start again from the untouched request and from the stored retired Stripe identity.
        await Task.WhenAll(Enumerable.Range(0, 6).Select(_ => Contended(() => _ledger.SaveSubscriptionAsync(request))));
        Assert.Null(request.StripeSubscriptionId); Assert.Null(request.FreePlanActivatedAtUtc);
        await _ledger.SaveSubscriptionAsync(request);
        var saved = await _ledger.GetSubscriptionAsync(_user);
        Assert.Equal("free", saved.PlanId); Assert.Equal("sub_current", saved.StripeSubscriptionId);
        Assert.False(saved.PayAsYouGoEnabled);
        Assert.Equal(1, await _store.Count(LedgerKinds.BillingAudit, row => NextGenSoftware.OASIS.API.Core.Queries.CosmicQueryMetadata.Value<string>(row, LedgerKeys.Kind) == "free-plan-activation"));
    }
    private SubscriptionRecord CanonicalSubscription(string id = "sub_current", string plan = "bronze", int ageDays = 1) => new() {
        UserId = _user, StripeSubscriptionId = id, StripeCustomerId = "cus_" + _user, PlanId = plan, Status = "active",
        StripeSubscriptionCreatedAtUtc = _clock.Now.AddDays(-ageDays), CurrentPeriodStart = _clock.Now.AddDays(-1), CurrentPeriodEnd = _clock.Now.AddDays(30)
    };
    private OrderRecord Invoice(string id = "in_one", decimal amount = 9m) => new() {
        UserId = _user, StripeInvoiceId = id, PlanId = "bronze", Amount = amount, Currency = "USD", Status = "paid", CreatedAt = _clock.Now
    };

    [OurWorldNativeFact]
    public async Task StripeEventAndInvoiceAreAtomicIdempotentAndAudited()
    {
        Assert.True(await _ledger.ApplyStripeEventAsync("evt_one", new string('a', 64), _user, _clock.Now,
            _ => Task.FromResult(CanonicalSubscription()), Invoice(), default));
        Assert.False(await _ledger.ApplyStripeEventAsync("evt_one", new string('a', 64), _user, _clock.Now,
            _ => throw new InvalidOperationException("Duplicate must not refetch canonical state"), Invoice(), default));
        Assert.Single(await _ledger.GetOrdersAsync(_user));
        Assert.Equal("bronze", (await _ledger.GetSubscriptionAsync(_user)).PlanId);
        Assert.Equal(2, await _store.Count(LedgerKinds.BillingAudit));
        await Assert.ThrowsAsync<SubscriptionUsageConflictException>(() => _ledger.ApplyStripeEventAsync("evt_one", new string('b', 64), _user, _clock.Now,
            _ => Task.FromResult(CanonicalSubscription()), Invoice(), default));
    }

    [OurWorldNativeFact]
    public async Task ConcurrentInvoiceDeliveryCannotDuplicateOrLoseOrders()
    {
        await Task.WhenAll(Enumerable.Range(0, 20).Select(_ => Contended(() => _ledger.AddOrderAsync(Invoice()))));
        await Task.WhenAll(Enumerable.Range(0, 10).Select(index => Contended(() => _ledger.AddOrderAsync(Invoice("in_" + index)))));
        Assert.Equal(11, (await _ledger.GetOrdersAsync(_user)).Count);
        await Assert.ThrowsAsync<SubscriptionUsageConflictException>(() => _ledger.AddOrderAsync(Invoice(amount: 8m)));
        var foreign = Invoice(); foreign.UserId = Guid.NewGuid().ToString();
        await Assert.ThrowsAsync<SubscriptionUsageConflictException>(() => _ledger.AddOrderAsync(foreign));
    }

    [OurWorldNativeFact]
    public async Task OldCheckoutCannotReplaceNewerStripeSubscription()
    {
        await _ledger.ApplyStripeEventAsync("evt_new", new string('a', 64), _user, _clock.Now,
            _ => Task.FromResult(CanonicalSubscription("sub_new", "silver", 1)), null, default);
        await _ledger.ApplyStripeEventAsync("evt_old", new string('b', 64), _user, _clock.Now.AddDays(-10),
            _ => Task.FromResult(CanonicalSubscription("sub_old", "bronze", 10)), Invoice(), default);
        Assert.Equal("silver", (await _ledger.GetSubscriptionAsync(_user)).PlanId);
        Assert.Single(await _ledger.GetOrdersAsync(_user));
    }

    [OurWorldNativeFact]
    public async Task ConcurrentStripeCallbacksRefetchCanonicalStateAfterWriteConflict()
    {
        await _ledger.ApplyStripeEventAsync("evt_initial", new string('a', 64), _user, _clock.Now,
            _ => Task.FromResult(CanonicalSubscription()), null, default);
        var entered = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var release = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously); int fetches = 0;
        var oldDelivery = _ledger.ApplyStripeEventAsync("evt_old_read", new string('b', 64), _user, _clock.Now, async _ => {
            if (Interlocked.Increment(ref fetches) == 1) { entered.SetResult(); await release.Task; return CanonicalSubscription(plan: "bronze"); }
            return CanonicalSubscription(plan: "silver");
        }, null, default);
        await entered.Task;
        await _ledger.ApplyStripeEventAsync("evt_current", new string('c', 64), _user, _clock.Now,
            _ => Task.FromResult(CanonicalSubscription(plan: "silver")), null, default);
        release.SetResult(); await oldDelivery;
        Assert.True(fetches >= 2); Assert.Equal("silver", (await _ledger.GetSubscriptionAsync(_user)).PlanId);
    }

    [OurWorldNativeFact]
    public async Task StripeLookupFailureCannotCommitPartialSubscriptionOrInvoice()
    {
        await Assert.ThrowsAsync<InvalidOperationException>(() => _ledger.ApplyStripeEventAsync("evt_unavailable", new string('a', 64), _user, _clock.Now,
            _ => throw new InvalidOperationException("Stripe unavailable"), Invoice(), default));
        Assert.Null(await _ledger.GetSubscriptionAsync(_user)); Assert.Empty(await _ledger.GetOrdersAsync(_user));
        Assert.Equal(0, await _store.Count(LedgerKinds.BillingAudit));
    }

    [OurWorldNativeFact]
    public async Task FreeActivationCannotOverrideActivePaidSubscription()
    {
        await _ledger.ApplyStripeEventAsync("evt_one", new string('a', 64), _user, _clock.Now,
            _ => Task.FromResult(CanonicalSubscription()), null, default);
        await Assert.ThrowsAsync<SubscriptionUsageConflictException>(() => _ledger.SaveSubscriptionAsync(new SubscriptionRecord { UserId = _user, PlanId = "free", Status = "active" }));
        // Model a stored legacy preference; new public activation requires explicit consent.
        await _store.Update(LedgerKinds.Subscriptions, _user, record => record.PayAsYouGoEnabled = true);
        await _ledger.ApplyStripeEventAsync("evt_two", new string('b', 64), _user, _clock.Now,
            _ => Task.FromResult(CanonicalSubscription(plan: "silver")), null, default);
        Assert.True((await _ledger.GetSubscriptionAsync(_user)).PayAsYouGoEnabled);
    }

    [OurWorldNativeFact]
    public async Task DomainFailureRollsBackEventBucketsAndAuditTogether()
    {
        // A unit of work that already wrote an event, its month bucket and its audit row, then fails, commits none of them.
        var op = Reservation();
        await Assert.ThrowsAsync<SubscriptionUsageConflictException>(() => _store.Store.RunAsync<bool>(async (session, ct) =>
        {
            session.Insert(LedgerKinds.UsageEvents, op);
            session.Insert(LedgerKinds.UsageBuckets, new SubscriptionUsageBucket { Id = _user + ":month:2026-09", UserId = _user, PeriodType = "month", Period = "2026-09", Requests = 1 });
            session.Insert(LedgerKinds.UsageAudit, new SubscriptionUsageAuditEntry { Id = op.OperationId + ":authorized", OperationId = op.OperationId, UserId = _user, Kind = "authorized", Month = "2026-09", RequestsDelta = 1 });
            await Task.Yield();
            throw new SubscriptionUsageConflictException("fails after the writes");
        }, default));
        Assert.Equal(0, await _store.Count(LedgerKinds.UsageEvents));
        Assert.Equal(0, await _store.Count(LedgerKinds.UsageBuckets));
        Assert.Equal(0, await _store.Count(LedgerKinds.UsageAudit));
        Assert.Empty(await _ledger.GetEventsAsync(_user, 100, default));
        Assert.Empty(await _ledger.GetAuditAsync(_user, null, 100, default));
        Assert.Equal(0, (await _ledger.GetAggregateAsync(_user, default)).MonthlyRequests);
        // The same operation then authorizes normally: nothing of the failed unit lingers.
        await Authorize(op, Unlimited, default);
        Assert.Equal(1, (await _ledger.GetAggregateAsync(_user, default)).MonthlyRequests);
    }
}

public sealed class EmptyLedgerInitializationTests
{
    [OurWorldNativeFact]
    public async Task ExplicitEmptyInstallationCreatesFenceAndPermitsFirstSubscription()
    {
        await using var store = await TestLedger.Create("ledger_empty_init");
        var ledger = new MongoSubscriptionUsageRepository(store.Store, "empty-init", TimeProvider.System,
            initializeEmptyLedger: true);
        string user = Guid.NewGuid().ToString("D");

        await ledger.SaveSubscriptionAsync(new SubscriptionRecord
        {
            UserId = user, PlanId = "free", Status = "free", CreatedAt = DateTime.UtcNow
        });

        var marker = await store.Get(LedgerKinds.UsageMigrations, UsageMigrationRecord.MarkerId);
        Assert.NotNull(marker);
        Assert.Equal(SubscriptionMongoConfiguration.EmptyInstallation, marker.InitializationMode);
    }

    [OurWorldNativeFact]
    public async Task EmptyInstallationRefusesAnyExistingLedgerOrBillingData()
    {
        await using var store = await TestLedger.Create("ledger_empty_refuse");
        await store.Insert(LedgerKinds.Subscriptions, new SubscriptionRecord { UserId = Guid.NewGuid().ToString("D"), PlanId = "free" });
        var ledger = new MongoSubscriptionUsageRepository(store.Store, "empty-refuse", TimeProvider.System,
            initializeEmptyLedger: true);

        var error = await Assert.ThrowsAsync<SubscriptionUsageConflictException>(() =>
            ledger.SaveSubscriptionAsync(new SubscriptionRecord
            {
                UserId = Guid.NewGuid().ToString("D"), PlanId = "free", Status = "free", CreatedAt = DateTime.UtcNow
            }));
        Assert.Contains("EMPTY_LEDGER_INITIALIZATION_REFUSED", error.Message);
    }
}

public sealed class IdentityAndValidationTests
{
    [Theory]
    [InlineData("WEB5")][InlineData("WEB6")][InlineData("WEB7")][InlineData("WEB8")][InlineData("WEB9")][InlineData("WEB10")]
    public void ServiceCredentialBindsDeclaredService(string service)
    {
        var context = new DefaultHttpContext(); context.Request.Headers["X-OASIS-Service"] = service;
        context.Request.Headers["X-OASIS-Service-Key"] = new string('k', 32);
        var config = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string,string> { ["SUBSCRIPTION_SERVICE_KEY_" + service] = new string('k', 32) }).Build();
        Assert.Equal(service, SubscriptionServiceIdentity.RequireService(context, config, service));
        Assert.Throws<UnauthorizedAccessException>(() => SubscriptionServiceIdentity.RequireService(context, config, "OTHER"));
        context.Request.Headers["X-OASIS-Service-Key"] = new string('x', 32);
        Assert.Throws<UnauthorizedAccessException>(() => SubscriptionServiceIdentity.RequireService(context, config, service));
    }
    [Fact]
    public void AdminRequiresAuthenticatedClaimAndServerAllowlist()
    {
        var id = Guid.NewGuid().ToString(); var context = new DefaultHttpContext();
        var config = new ConfigurationBuilder().AddInMemoryCollection(new Dictionary<string,string> { ["SUBSCRIPTION_ADMIN_AVATAR_IDS"] = id }).Build();
        context.User = new ClaimsPrincipal(new ClaimsIdentity(new[] { new Claim("sub", id), new Claim("oasis.subscription.admin", "true") }));
        Assert.Throws<UnauthorizedAccessException>(() => SubscriptionServiceIdentity.RequireAdministrator(context, config));
        context.User = new ClaimsPrincipal(new ClaimsIdentity(context.User.Claims, "Bearer"));
        Assert.Equal(id, SubscriptionServiceIdentity.RequireAdministrator(context, config));
        Assert.Throws<UnauthorizedAccessException>(() => SubscriptionServiceIdentity.RequireAdministrator(context, new ConfigurationBuilder().Build()));
    }
    [Fact]
    public void ExistingWizardAvatarIsAnInteractiveAdministrator()
    {
        var id = Guid.NewGuid();
        var context = new DefaultHttpContext();
        context.Items["Avatar"] = new WizardAvatar { Id = id, AvatarType = new WizardAvatarType { Value = "Wizard" } };

        Assert.Equal(id.ToString("D"), SubscriptionServiceIdentity.RequireAdministrator(context, new ConfigurationBuilder().Build()));
    }

    public sealed class WizardAvatar { public Guid Id { get; set; } public WizardAvatarType AvatarType { get; set; } }
    public sealed class WizardAvatarType { public string Value { get; set; } }
    [Fact]
    public void TokenPolicyIncludesReservedTokensBeforeProviderCompletes()
    {
        Assert.Throws<SubscriptionUsageLimitException>(() => SubscriptionUsagePolicyEvaluator.EnsureAuthorized(
            new SubscriptionUsagePolicy { MonthlyRequestLimit = -1, DailyTokenLimit = 10 },
            new SubscriptionUsageAggregate { DailyTokens = 1, ReservedUnits = 9 }, 1, 0));
    }
}
