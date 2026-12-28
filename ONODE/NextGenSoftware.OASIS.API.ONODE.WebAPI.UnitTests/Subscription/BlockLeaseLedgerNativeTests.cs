using System;
using System.Linq;
using System.Threading.Tasks;
using FluentAssertions;
using NextGenSoftware.OASIS.API.ONODE.WebAPI.Services.SubscriptionReconciliation;
using NextGenSoftware.OASIS.API.Core.Interfaces;
using NextGenSoftware.OASIS.API.ONODE.WebAPI.Services.Subscription;
using NextGenSoftware.OASIS.API.ONODE.WebAPI.Services.Subscription.Leases;
using NextGenSoftware.OASIS.API.ONODE.WebAPI.Services.Subscription.Ledger;
using Xunit;

namespace NextGenSoftware.OASIS.API.ONODE.WebAPI.UnitTests.Subscription;

public sealed class BlockLeaseLedgerNativeTests
{
    private const string User = "22222222-2222-2222-2222-222222222222";

    private static BlockLeaseOperation[] Operations(params string[] ids)
        => ids.Select(id => new BlockLeaseOperation(id, DateTime.UtcNow, "/api/holons", "web4", "succeeded")).ToArray();

    private static Task<SubscriptionUsageBucket> Bucket(TestLedger ledger)
        => ledger.Get(LedgerKinds.UsageBuckets, BlockLeaseLedger.BucketId(User, DateTime.UtcNow));

    [OurWorldNativeFact]
    public async Task ASettledBlockCountsOnceAndARetryChangesNothing()
    {
        await using var ledger = await TestLedger.Create("lease_settle");
        var leases = new BlockLeaseLedger(ledger.Store, (IStorageServerClockProvider)ledger.Provider);
        var at = DateTime.UtcNow;
        var lease = await leases.AcquireAsync(User, "a", 10_000, 10_000, BlockLeaseRules.FullBlock, default);
        lease.Size.Should().Be(100);

        (await leases.SettleAsync(User, "a", lease.Sequence, at, Operations("1", "2", "2"), default)).Should().Be(2);
        (await leases.SettleAsync(User, "a", lease.Sequence, at, Operations("1", "2"), default)).Should().Be(2);

        var bucket = await Bucket(ledger);
        bucket.Requests.Should().Be(2);
        bucket.Leases.Should().BeNull();
        (await ledger.Count(LedgerKinds.UsageBlockSettlements)).Should().Be(1);
    }

    [OurWorldNativeFact]
    public async Task TheSameOperationOnTwoNodesCountsOnce()
    {
        await using var ledger = await TestLedger.Create("lease_twice");
        var leases = new BlockLeaseLedger(ledger.Store, (IStorageServerClockProvider)ledger.Provider);
        var at = DateTime.UtcNow;
        var first = await leases.AcquireAsync(User, "a", 10_000, 10_000, BlockLeaseRules.FullBlock, default);
        var second = await leases.AcquireAsync(User, "b", 10_000, 10_000, BlockLeaseRules.FullBlock, default);

        var counted = await Task.WhenAll(
            leases.SettleAsync(User, "a", first.Sequence, at, Operations("shared", "a1"), default),
            leases.SettleAsync(User, "b", second.Sequence, at, Operations("shared", "b1"), default));

        counted.Sum().Should().Be(3);
        (await Bucket(ledger)).Requests.Should().Be(3);
    }

    [OurWorldNativeFact]
    public async Task NodesRacingForTheLastAllowanceCannotTakeMoreThanIsLeft()
    {
        await using var ledger = await TestLedger.Create("lease_race");
        var leases = new BlockLeaseLedger(ledger.Store, (IStorageServerClockProvider)ledger.Provider);

        var granted = await Task.WhenAll(Enumerable.Range(0, 6).Select(node => leases.AcquireAsync(User, "n" + node, 2, 2, BlockLeaseRules.FullBlock, default)));

        granted.Sum(x => x.Size).Should().Be(2);
        granted.Where(x => x.Size == 0).Should().OnlyContain(x => x.Decision == BlockLeaseDecision.Recall);
    }

    private static Task Subscribe(TestLedger ledger)
        => ledger.Insert(LedgerKinds.Subscriptions, new SubscriptionRecord { UserId = User, PlanId = "free", Status = "free" });

    private static BlockLeaseNode Node(TestLedger ledger, string name)
        => new(new BlockLeaseLedger(ledger.Store, (IStorageServerClockProvider)ledger.Provider), new SubscriptionUsagePolicyProvider(),
            TimeProvider.System, name);

    private static SubscriptionUsageEvent Request(string id)
        => new() { OperationId = id, UserId = User, MeterCategory = "api.request", ConsumingService = "WEB4", Endpoint = "/api/holons" };

    [OurWorldNativeFact]
    public async Task ANodeCountsInMemoryAndSettlesEverythingOnShutdown()
    {
        await using var ledger = await TestLedger.Create("lease_node");
        await Subscribe(ledger);
        var node = Node(ledger, "a");

        for (var i = 0; i < 3; i++) await node.AdmitAsync(Request("r" + i), 0, default);
        (await node.AdmitAsync(Request("r0"), 0, default)).MonthlyRequests.Should().Be(3);
        (await Bucket(ledger)).Requests.Should().Be(0);

        (await node.SettleAllAsync(default)).Unsettled.Should().Be(0);
        (await Bucket(ledger)).Requests.Should().Be(3);
    }

    [OurWorldNativeFact]
    public async Task AFenceChangeSettlesTheBlockBeforeTheNextRequest()
    {
        await using var ledger = await TestLedger.Create("lease_fence");
        await Subscribe(ledger);
        var node = Node(ledger, "a");
        await node.AdmitAsync(Request("before"), 0, default);

        await ledger.Update(LedgerKinds.Subscriptions, User, account => account.LeaseVersion++);
        await node.AdmitAsync(Request("after"), 0, default);

        (await Bucket(ledger)).Requests.Should().Be(1);
        node.Unsettled.Should().Be(1);
    }

    [OurWorldNativeFact]
    public async Task SettledBlocksReconcileAndAnOpenBlockIsNotDrift()
    {
        await using var ledger = await TestLedger.Create("lease_reconcile");
        await Subscribe(ledger);
        var node = Node(ledger, "a");
        var reconciler = new MongoUsageReconciler(ledger.Store);
        var month = DateTime.UtcNow.ToString("yyyy-MM");

        await node.AdmitAsync(Request("one"), 0, default);
        (await reconciler.ReconcileAsync(User, month, default)).Findings.Should().BeEmpty();

        await node.SettleAllAsync(default);
        (await reconciler.ReconcileAsync(User, month, default)).Findings.Should().BeEmpty();
    }

    [OurWorldNativeFact]
    public async Task AnOrdinaryAuthorizationElsewhereDoesNotRecallABlock()
    {
        await using var ledger = await TestLedger.Create("lease_version");
        await Subscribe(ledger);
        var node = Node(ledger, "a");
        await node.AdmitAsync(Request("before"), 0, default);

        await ledger.Update(LedgerKinds.Subscriptions, User, account => account.AuthorizationVersion++);
        await node.AdmitAsync(Request("after"), 0, default);

        (await Bucket(ledger)).Requests.Should().Be(0);
        node.Unsettled.Should().Be(2);
    }

    [OurWorldNativeFact]
    public async Task TheSameOperationIdWithADifferentRequestIsAConflict()
    {
        await using var ledger = await TestLedger.Create("lease_conflict");
        await Subscribe(ledger);
        var node = Node(ledger, "a");
        var first = Request("same");
        first.RequestFingerprint = "one";
        await node.AdmitAsync(first, 0, default);
        var other = Request("same");
        other.RequestFingerprint = "two";

        await node.Invoking(x => x.AdmitAsync(other, 0, default)).Should().ThrowAsync<SubscriptionUsageConflictException>();
        node.Unsettled.Should().Be(1);
    }

    [OurWorldNativeFact]
    public async Task MoneyAndAppRequestsAreNeverCountedInABlock()
    {
        await using var ledger = await TestLedger.Create("lease_money");
        await Subscribe(ledger);
        var node = Node(ledger, "a");
        var paid = Request("paid"); paid.ReservedCostUsd = 0.01m;
        var tokens = Request("tokens"); tokens.MeterCategory = "ai.tokens";
        var granted = Request("grant"); granted.GrantId = "g";
        var app = Request("app"); app.AppId = "a";

        foreach (var usage in new[] { paid, tokens, granted, app })
            (await node.AdmitAsync(usage, 0, default)).Should().BeNull();
        node.Unsettled.Should().Be(0);
    }

    [OurWorldNativeFact]
    public async Task AnIdleBlockIsSettledBySweeping()
    {
        await using var ledger = await TestLedger.Create("lease_idle");
        await Subscribe(ledger);
        var node = new BlockLeaseNode(new BlockLeaseLedger(ledger.Store, (IStorageServerClockProvider)ledger.Provider),
            new SubscriptionUsagePolicyProvider(), TimeProvider.System, "a", idleSettle: TimeSpan.Zero);
        await node.AdmitAsync(Request("one"), 0, default);

        await node.SweepAsync(default);

        node.Unsettled.Should().Be(0);
        (await Bucket(ledger)).Requests.Should().Be(1);
    }
}
