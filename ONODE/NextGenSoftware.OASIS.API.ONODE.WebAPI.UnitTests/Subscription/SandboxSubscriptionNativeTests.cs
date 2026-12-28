using NextGenSoftware.OASIS.API.Core.Queries;
using NextGenSoftware.OASIS.API.Core.Services.Subscriptions;
using NextGenSoftware.OASIS.API.ONODE.WebAPI.Services.Subscription;
using NextGenSoftware.OASIS.API.ONODE.WebAPI.Services.Subscription.Ledger;
using NextGenSoftware.OASIS.API.ONODE.WebAPI.UnitTests;

namespace NextGenSoftware.OASIS.API.ONODE.WebAPI.UnitTests.Subscription;

/// <summary>Sandbox subscription accounting on the holon ledger over a real MongoDB replica set (one throwaway database per test).</summary>
public class SandboxSubscriptionNativeTests : IAsyncLifetime
{
    private const string Scope = "sandbox-subscription-tests";
    private sealed class Clock : TimeProvider {
        public DateTime Now = new(2026, 10, 30, 12, 0, 0, DateTimeKind.Utc);
        public override DateTimeOffset GetUtcNow() => new(Now);
    }
    private readonly Clock clock = new();
    private TestLedger store = null!;
    private MongoSubscriptionUsageRepository ledger = null!;

    public async Task InitializeAsync()
    {
        store = await TestLedger.Create("sandbox_subscriptions");
        ledger = new MongoSubscriptionUsageRepository(store.Store, Scope, clock, initializeEmptyLedger: true);
    }

    public async Task DisposeAsync() => await store.DisposeAsync();

    [OurWorldNativeFact]
    public async Task IssuanceIsIdempotentAndCannotExtendOrReplaceAnExistingAccount()
    {
        var user = Guid.NewGuid().ToString("D"); var created = clock.Now; var expires = created.AddHours(24);
        await Task.WhenAll(ledger.CreateSandboxSubscriptionAsync(user, created, expires, default),
            ledger.CreateSandboxSubscriptionAsync(user, created, expires, default));
        await ledger.CreateSandboxSubscriptionAsync(user, created, expires, default);
        var record = await ledger.GetSubscriptionAsync(user);
        Assert.Equal("free", record.PlanId); Assert.False(record.PayAsYouGoEnabled);
        Assert.Null(record.StripeCustomerId); Assert.Equal(expires, record.CurrentPeriodEnd);
        Assert.Equal(expires, record.SandboxExpiresAtUtc);
        await Assert.ThrowsAsync<SubscriptionUsageConflictException>(() => ledger.CreateSandboxSubscriptionAsync(user, created, expires.AddHours(1), default));
        Assert.Equal(1, await store.Count(LedgerKinds.BillingAudit));
        Assert.Equal(expires, (await ledger.GetSubscriptionAsync(user)).SandboxExpiresAtUtc);
    }

    [OurWorldNativeFact]
    public async Task ExpiredUnencumberedFreeRecordIsRetiredButItsAuditAndOtherAccountsRemain()
    {
        var expired = Guid.NewGuid().ToString("D"); var active = Guid.NewGuid().ToString("D"); var ordinary = Guid.NewGuid().ToString("D");
        await ledger.CreateSandboxSubscriptionAsync(expired, clock.Now, clock.Now.AddHours(1), default);
        await ledger.CreateSandboxSubscriptionAsync(active, clock.Now, clock.Now.AddHours(24), default);
        await ledger.SaveSubscriptionAsync(new SubscriptionRecord { UserId = ordinary, PlanId = "free", Status = "active" });
        clock.Now = clock.Now.AddHours(2);
        var denied = await Assert.ThrowsAsync<SubscriptionUsageLimitException>(() => ledger.AuthorizeAsync(new SubscriptionUsageEvent {
            OperationId = Guid.NewGuid().ToString("D"), UserId = expired, ConsumingService = "WEB4", Endpoint = "POST /api/data/query-cql",
            MeterCategory = "api.request", Status = "authorized", RequestedUnits = 1, ReservedCostUsd = 0,
            RequestFingerprint = new string('b', 64), AuthorizedAtUtc = clock.Now, ExpiresAtUtc = clock.Now.AddMinutes(15)
        }, 0, default));
        Assert.Equal("INACTIVE_SUBSCRIPTION", denied.Code); // Expiry applies even before physical cleanup.
        Assert.Equal(new SandboxSubscriptionSweep(1, 0), await ledger.RetireSandboxSubscriptionsAsync(50, default));
        Assert.Null(await ledger.GetSubscriptionAsync(expired));
        Assert.NotNull(await ledger.GetSubscriptionAsync(active)); Assert.NotNull(await ledger.GetSubscriptionAsync(ordinary));
        var audit = (await store.All(LedgerKinds.BillingAudit)).Where(entry => entry.Text("UserId") == expired).ToList();
        Assert.Equal(new[] { "sandbox-free-plan-activation", "sandbox-free-plan-retirement" }, audit.Select(entry => entry.Text("Kind")).Order().ToArray());
        Assert.Equal(new SandboxSubscriptionSweep(0, 0), await ledger.RetireSandboxSubscriptionsAsync(50, default));
    }

    [OurWorldNativeFact]
    public async Task UnstartedReservationDefersRetirementUntilTheExistingExpiryProtocolResolvesIt()
        => await PendingReservation(false);

    [OurWorldNativeFact]
    public async Task ExecutingAndRecoveryRequiredReservationsKeepTheSubscriptionForReconciliation()
        => await PendingReservation(true);

    private async Task PendingReservation(bool executing)
    {
        var user = Guid.NewGuid().ToString("D"); var operation = Guid.NewGuid().ToString("D");
        await ledger.CreateSandboxSubscriptionAsync(user, clock.Now, clock.Now.AddHours(1), default);
        await ledger.AuthorizeAsync(new SubscriptionUsageEvent {
            OperationId = operation, UserId = user, ConsumingService = "WEB4", Endpoint = "POST /api/data/query-cql",
            MeterCategory = "api.request", Status = "authorized", RequestedUnits = 1, ReservedCostUsd = 0,
            RequestFingerprint = new string('a', 64), AuthorizedAtUtc = clock.Now, ExpiresAtUtc = clock.Now.AddMinutes(15)
        }, 0, default);
        if (executing) await ledger.StartAsync(new UsageStartRequest { UserId = user, OperationId = operation, ConsumingService = "WEB4" }, default);
        clock.Now = clock.Now.AddHours(2);
        Assert.Equal(new SandboxSubscriptionSweep(0, 1), await ledger.RetireSandboxSubscriptionsAsync(50, default));
        Assert.NotNull(await ledger.GetSubscriptionAsync(user));
        await ledger.ExpireAsync(clock.Now, 50, default);
        var report = await ledger.RetireSandboxSubscriptionsAsync(50, default);
        Assert.Equal(executing ? new SandboxSubscriptionSweep(0, 1) : new SandboxSubscriptionSweep(1, 0), report);
        var persisted = await store.Get(LedgerKinds.UsageEvents, operation);
        Assert.Equal(executing ? "recovery-required" : "expired", persisted.Status);
    }

    [OurWorldNativeFact]
    public async Task ChangedPaidStateIsNeverDeletedByTheDemoMarker()
    {
        var user = Guid.NewGuid().ToString("D");
        await ledger.CreateSandboxSubscriptionAsync(user, clock.Now, clock.Now.AddHours(1), default);
        // Adversarial persisted state tests ownership guards, not a Stripe payment flow.
        await store.Update(LedgerKinds.Subscriptions, user, record => { record.PlanId = "gold"; record.StripeCustomerId = "cus_test"; record.StripeSubscriptionId = "sub_test"; });
        clock.Now = clock.Now.AddHours(2);
        Assert.Equal(new SandboxSubscriptionSweep(0, 0), await ledger.RetireSandboxSubscriptionsAsync(50, default));
        Assert.Equal("sub_test", (await ledger.GetSubscriptionAsync(user)).StripeSubscriptionId);
    }

    [OurWorldNativeFact]
    public async Task APageOfOlderUnresolvedRecordsCannotStarveLaterRetirement()
    {
        var pending = Guid.NewGuid().ToString("D"); var eligible = Guid.NewGuid().ToString("D");
        await ledger.CreateSandboxSubscriptionAsync(pending, clock.Now, clock.Now.AddMinutes(30), default);
        await ledger.CreateSandboxSubscriptionAsync(eligible, clock.Now, clock.Now.AddHours(1), default);
        await store.Insert(LedgerKinds.UsageEvents, new SubscriptionUsageEvent {
            OperationId = Guid.NewGuid().ToString("D"), UserId = pending, Status = "recovery-required", RequestFingerprint = new string('a', 64)
        });
        clock.Now = clock.Now.AddHours(2);
        Assert.Equal(new SandboxSubscriptionSweep(1, 1), await ledger.RetireSandboxSubscriptionsAsync(1, default));
        Assert.NotNull(await ledger.GetSubscriptionAsync(pending)); Assert.Null(await ledger.GetSubscriptionAsync(eligible));
    }

    [OurWorldNativeFact]
    public async Task IndependentPreparedOperationsSettleWithDistinctPhysicalReceipts()
    {
        clock.Now = DateTimeOffset.FromUnixTimeMilliseconds(DateTimeOffset.UtcNow.ToUnixTimeMilliseconds()).UtcDateTime;
        var user = Guid.NewGuid().ToString("D");
        await ledger.CreateSandboxSubscriptionAsync(user, clock.Now, clock.Now.AddHours(24), default);
        
        var outbox = new HolonUsageOutboxStore(store.Provider, "WEB4");
        await outbox.InitializeAsync(default);
        var http = new Microsoft.AspNetCore.Http.DefaultHttpContext();
        http.User = new System.Security.Claims.ClaimsPrincipal(new System.Security.Claims.ClaimsIdentity(new[] {
            new System.Security.Claims.Claim(System.Security.Claims.ClaimTypes.NameIdentifier, user)
        }, "controlled-native-test"));
        var subscriptions = new SubscriptionService(Microsoft.Extensions.Logging.Abstractions.NullLogger<SubscriptionService>.Instance, ledger, ledger);
        var authority = new LocalUsageReservationAuthority(subscriptions, ledger,
            new Microsoft.AspNetCore.Http.HttpContextAccessor { HttpContext = http }, (_, _) => Task.FromResult(0));
        var executor = new Web4UsageExecution(authority, outbox, new Web4UsageLedgerOptions {
            Service = "WEB4"
        });
        var policy = new UsageEndpointPolicy {
            MeterCategory = "api.request", ReservedUnits = 1, RequiresProviderMeasurement = true,
            MaximumProviderAttempts = 1, MaximumNativeFeeCostUsd = 0, EstimatedCostUsd = 0,
            PricingCatalogueVersion = "sandbox-test-free-v1"
        };
        var type = NextGenSoftware.OASIS.API.Core.Enums.ProviderType.MongoDBOASIS;
        var provider = new Moq.Mock<NextGenSoftware.OASIS.API.Core.Interfaces.IOASISStorageProvider>();
        provider.SetupGet(value => value.ProviderType).Returns(new NextGenSoftware.Utilities.EnumValue<NextGenSoftware.OASIS.API.Core.Enums.ProviderType>(type));
        var factory = new PricedStorageAdmissionFactory(null, Array.Empty<NativeStorageAdmissionBinding>(), new[] { type },
            new[] { new StorageQueryTariff(type, 0, policy.PricingCatalogueVersion) });
        var method = typeof(PreparedStorageExecution).GetMethod("ExecuteQueryAsync",
            System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)!.MakeGenericMethod(typeof(int));
        var receipts = new List<string>();
        for (var index = 0; index < 2; index++) {
            var handle = await executor.BeginAsync("controlled-bearer", user, "independent-key-" + index,
                new string((char)('a' + index), 64), "POST /api/data/query-cql", policy);
            var prepared = await factory.CreateAsync(http, handle, default);
            Func<Task<NextGenSoftware.OASIS.Common.OASISResult<int>>> read = () => Task.FromResult(new NextGenSoftware.OASIS.Common.OASISResult<int> { Result = 1 });
            var result = await (Task<NextGenSoftware.OASIS.Common.OASISResult<int>>)method.Invoke(prepared, new object[] { provider.Object, read, false })!;
            Assert.False(result.IsError);
            await handle.CompleteAsync("succeeded");
            var queued = await outbox.GetAsync(handle.OperationId, default);
            var receipt = Assert.Single(queued.Receipts);
            Assert.InRange(receipt.ClientRequestId.Length, 1, 128);
            receipts.Add(receipt.ProviderRequestId);
            Assert.True((await authority.SettleUsageAsync(queued.Settlement)).Settled);
        }
        Assert.Equal(2, receipts.Distinct().Count());
        Assert.Equal(2, await store.Count(LedgerKinds.UsageReceipts));
    }

    [OurWorldNativeFact]
    public async Task UnreviewedOpeningStateCannotBeBypassedByDemoIssuance()
    {
        var guarded = new MongoSubscriptionUsageRepository(store.Store, Scope, clock, initializeEmptyLedger: false);
        var user = Guid.NewGuid().ToString("D");
        await Assert.ThrowsAsync<SubscriptionUsageConflictException>(() => guarded.CreateSandboxSubscriptionAsync(user, clock.Now, clock.Now.AddHours(1), default));
        Assert.Null(await guarded.GetSubscriptionAsync(user));
        Assert.Equal(0, await store.Count(LedgerKinds.BillingAudit));
    }
}
