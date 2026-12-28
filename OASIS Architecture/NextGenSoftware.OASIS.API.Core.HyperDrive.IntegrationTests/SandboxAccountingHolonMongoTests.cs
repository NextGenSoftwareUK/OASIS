using System.Reflection;
using System.Text.Json;
using NextGenSoftware.OASIS.API.Core.Enums;
using NextGenSoftware.OASIS.API.Core.Holons;
using NextGenSoftware.OASIS.API.Core.Interfaces;
using NextGenSoftware.OASIS.API.Core.Managers;
using NextGenSoftware.OASIS.API.Core.Services.Subscriptions;
using NextGenSoftware.OASIS.API.DNA;
using NextGenSoftware.OASIS.API.ONODE.WebAPI.Services.Subscription;
using NextGenSoftware.OASIS.API.Providers.MongoDBOASIS;
using Xunit;

namespace NextGenSoftware.OASIS.API.Core.HyperDrive.IntegrationTests;

public sealed class SandboxAccountingHolonMongoTests
{
    [Fact]
    public async Task SystemAccounting_RejectsStaleRetirementAndDuplicateOutboxLeases()
    {
        const ProviderType provider = ProviderType.MongoDBOASIS;
        var origin = new Uri(Required("OASIS_ACCOUNTING_MONGO_URI"));
        Assert.Equal("mongodb", origin.Scheme);
        Assert.True(origin.IsLoopback);
        Assert.True(string.IsNullOrEmpty(origin.UserInfo));
        Assert.Equal("/", origin.AbsolutePath);
        var developmentDna = JsonDocument.Parse(File.ReadAllText(Required("OASIS_ACCOUNTING_DEVELOPMENT_DNA")));
        using var disposeDna = developmentDna;
        var database = developmentDna.RootElement.GetProperty("OASIS").GetProperty("StorageProviders")
            .GetProperty("MongoDBOASIS").GetProperty("DBName").GetString();
        Assert.False(string.IsNullOrWhiteSpace(database));
        var dna = new OASISDNA { OASIS = new NextGenSoftware.OASIS.API.DNA.OASIS
            { HyperDriveMode = HyperDriveModes.V2, StorageProviders = new StorageProviderSettings() } };
        var native = new MongoDBOASIS(origin.OriginalString, database, dna);
        try
        {
            var providers = new ProviderManager(native, dna)
                { IsAutoFailOverEnabled = false, IsAutoLoadBalanceEnabled = false, IsAutoReplicationEnabled = false };
            providers.RegisterProvider(native);
            var manager = new HolonManager(native, dna, providers);
            Assert.False(native.IsProviderActivated);
            var initializingOutbox = new HolonUsageOutboxStore(manager, Guid.NewGuid(), "WEB4", native);
            await initializingOutbox.InitializeAsync(CancellationToken.None);
            Assert.True(native.IsProviderActivated);
            await VerifySandboxLifecycleAsync(manager, native);
            await VerifyWeb4RepositoryAsync(manager, dna, origin, database);
            var owner = Guid.NewGuid();
            var subscriptionId = Guid.NewGuid();
            var activationId = Guid.NewGuid();
            var retirementId = Guid.NewGuid();
            var subscription = Record(subscriptionId, ("oasisEntityType", "sandboxSubscription"), ("outstanding", 0));
            var activation = Record(activationId, ("oasisEntityType", "sandboxSubscriptionAudit"));
            var initial = await manager.SaveConditionalSystemRecordsAsync(new[] { subscription, activation }, owner,
                new CosmicWriteOptions(Guid.NewGuid(), new Dictionary<Guid, Guid?> { [subscriptionId] = null, [activationId] = null }), provider);
            Assert.False(initial.IsError, initial.Message);

            var read = await manager.LoadHolonForWriteAsync(subscriptionId, owner, provider);
            Assert.False(read.IsError, read.Message);
            var previous = read.Result.Record;
            var oldRevision = CosmicConcurrency.GetProviderRevisionId(previous, provider);
            Assert.NotNull(oldRevision);
            previous.MetaData["outstanding"] = 1;
            var update = await manager.SaveConditionalSystemRecordsAsync(new[] { previous }, owner,
                new CosmicWriteOptions(Guid.NewGuid(), new Dictionary<Guid, Guid?> { [subscriptionId] = oldRevision }), provider);
            Assert.False(update.IsError, update.Message);

            var retirement = Record(retirementId, ("oasisEntityType", "sandboxSubscriptionAudit"));
            var stale = await manager.RetireConditionalSystemRecordAsync(previous, retirement, owner,
                new CosmicWriteOptions(Guid.NewGuid(), new Dictionary<Guid, Guid?> { [subscriptionId] = oldRevision, [retirementId] = null }), provider);
            Assert.True(stale.IsError);
            Assert.True((await manager.LoadHolonForWriteAsync(retirementId, owner, provider)).IsError);

            var latest = await manager.LoadHolonForWriteAsync(subscriptionId, owner, provider);
            Assert.False(latest.IsError, latest.Message);
            var revision = CosmicConcurrency.GetProviderRevisionId(latest.Result.Record, provider);
            Assert.NotNull(revision);
            Assert.NotEqual(oldRevision, revision);
            var retired = await manager.RetireConditionalSystemRecordAsync(latest.Result.Record, retirement, owner,
                new CosmicWriteOptions(Guid.NewGuid(), new Dictionary<Guid, Guid?> { [subscriptionId] = revision, [retirementId] = null }), provider);
            Assert.False(retired.IsError, retired.Message);
            Assert.True((await manager.LoadHolonForWriteAsync(subscriptionId, owner, provider)).IsError);
            Assert.False((await manager.LoadHolonForWriteAsync(activationId, owner, provider)).IsError);
            Assert.False((await manager.LoadHolonForWriteAsync(retirementId, owner, provider)).IsError);

            var outbox = new HolonUsageOutboxRecords(manager, owner, "WEB6", provider);
            var operationId = Guid.NewGuid().ToString("D");
            var now = DateTime.UtcNow;
            var operation = new UsageOutboxOperation
            {
                Id = operationId, UserId = Guid.NewGuid().ToString("D"), Service = "WEB6",
                Endpoint = "ask", Fingerprint = "sandbox-accounting-lease", ExecutionOwner = "first",
                CreatedAtUtc = now, LeaseUntilUtc = now.AddMinutes(2)
            };
            Assert.True(await outbox.TryCreateAsync(operation, CancellationToken.None));
            Assert.False(await outbox.TryCreateAsync(operation, CancellationToken.None));

            var claimed = await outbox.ReadAsync(operationId, CancellationToken.None);
            var staleClaim = await outbox.ReadAsync(operationId, CancellationToken.None);
            Assert.NotNull(claimed);
            Assert.NotNull(staleClaim);
            claimed.Operation.State = "pending";
            claimed.Operation.WorkerOwner = "settler";
            var updateId = Guid.NewGuid();
            Assert.True(await outbox.TryUpdateAsync(claimed, claimed.Operation, updateId, CancellationToken.None));
            Assert.True(await outbox.TryUpdateAsync(claimed, claimed.Operation, updateId, CancellationToken.None));
            staleClaim.Operation.WorkerOwner = "stale-worker";
            Assert.False(await outbox.TryUpdateAsync(staleClaim, staleClaim.Operation, Guid.NewGuid(), CancellationToken.None));
            var persisted = await outbox.ReadAsync(operationId, CancellationToken.None);
            Assert.Equal("pending", persisted.Operation.State);
            Assert.Equal("settler", persisted.Operation.WorkerOwner);

            var dueTime = now.AddMinutes(3);
            var ready = new HolonUsageOutboxStore(manager, owner, "WEB6", native);
            var acquired = await ready.ClaimPendingAsync("WEB6", "replacement-worker", dueTime,
                TimeSpan.FromMinutes(1), CancellationToken.None);
            Assert.NotNull(acquired);
            Assert.Equal(operationId, acquired.Id);
            Assert.Equal("replacement-worker", acquired.WorkerOwner);
            await VerifyLedgerWritesAreNotMeteredAsync(manager, provider, owner);
        }
        finally
        {
            await native.DeActivateProviderAsync();
        }
    }


    // A save inside a metered routing scope must not meter the usage ledger's own writes: that began another provider
    // attempt and wrote another outbox record without bound, killing the API with a stack overflow (exit 139).
    public class CountingOutbox : DispatchProxy
    {
        public int Calls;
        protected override object Invoke(MethodInfo method, object[] arguments)
        {
            Calls++;
            throw new InvalidOperationException("The usage ledger's own writes must not begin provider attempts.");
        }
    }

    private static async Task VerifyLedgerWritesAreNotMeteredAsync(HolonManager manager, ProviderType provider, Guid owner)
    {
        var outboxProxy = DispatchProxy.Create<IUsageOutboxStore, CountingOutbox>();
        var counter = (CountingOutbox)(object)outboxProxy;
        var constructor = typeof(UsageExecutionHandle).GetConstructors(BindingFlags.Instance | BindingFlags.NonPublic)
            .Single(candidate => candidate.GetParameters().Length == 5);
        var handle = (UsageExecutionHandle)constructor.Invoke(new object[]
        {
            new UsageOutboxOperation
            {
                Id = Guid.NewGuid().ToString("D"), UserId = Guid.NewGuid().ToString("D"),
                Policy = new UsageEndpointPolicy
                {
                    MeterCategory = "api.request", RequiresProviderMeasurement = true,
                    PricingCatalogueVersion = "hosted-read-v1", MaximumProviderAttempts = 4, MaximumNativeFeeCostUsd = 0
                }
            },
            outboxProxy, new Web4UsageLedgerOptions(), null, null
        });
        var execution = new PreparedStorageExecution(handle, "ledger-recursion", new Dictionary<ProviderType, string>(),
            new[] { provider });
        var records = new HolonUsageOutboxRecords(manager, owner, "WEB6-RECURSION", provider);
        var operationId = Guid.NewGuid().ToString("D");
        var now = DateTime.UtcNow;
        var created = await execution.RunAsync(() => records.TryCreateAsync(new UsageOutboxOperation
        {
            Id = operationId, UserId = Guid.NewGuid().ToString("D"), Service = "WEB6-RECURSION", Endpoint = "ask",
            Fingerprint = "ledger-not-metered", ExecutionOwner = "first", CreatedAtUtc = now, LeaseUntilUtc = now.AddMinutes(2)
        }, CancellationToken.None));
        Assert.True(created);
        Assert.Equal(0, counter.Calls);
        var stored = await records.ReadAsync(operationId, CancellationToken.None);
        Assert.NotNull(stored);
        Assert.Equal(operationId, stored.Operation.Id);
        Assert.Null(PreparedStorageExecution.Current);
    }

    private static async Task VerifySandboxLifecycleAsync(HolonManager manager, ICosmicQueryStorageProvider adapter)
    {
        var now = new DateTime(2026, 12, 16, 8, 0, 0, DateTimeKind.Utc);
        var clock = new FixtureClock(now);
        var store = new HolonSandboxSubscriptionIssuance(manager, clock);
        var owner = Guid.NewGuid();
        var userId = owner.ToString("D");
        var policy = new SubscriptionUsagePolicyProvider();
        var token = CancellationToken.None;
        await store.IssueAsync(userId, now, now.AddHours(1), token);
        await store.IssueAsync(userId, now, now.AddHours(1), token);

        var request = Operation(userId, now);
        var reservation = await store.AuthorizeAsync(request, 0, policy, token);
        Assert.Equal("authorized", reservation.Event.Status);
        Assert.Equal(1, reservation.Aggregate.DailyCalls);

        var start = new UsageStartRequest { UserId = userId, OperationId = request.OperationId, ConsumingService = "WEB6" };
        var leases = await Task.WhenAll(store.StartAsync(start, token), store.StartAsync(start, token));
        Assert.All(leases, lease => Assert.True(lease.Started));
        Assert.Single(leases, lease => lease.AlreadyStarted);

        var receiptId = Guid.NewGuid().ToString("D");
        var settlement = Settlement(userId, request.OperationId, receiptId);
        var first = await store.SettleAsync(userId, settlement, token);
        Assert.False(first.AlreadySettled);
        Assert.Equal("settled", first.Event.Status);
        Assert.Equal(1, first.Aggregate.DailyCalls);
        Assert.True((await store.SettleAsync(userId, settlement, token)).AlreadySettled);

        var second = Operation(userId, now);
        await store.AuthorizeAsync(second, 0, policy, token);
        await store.StartAsync(new UsageStartRequest
            { UserId = userId, OperationId = second.OperationId, ConsumingService = "WEB6" }, token);
        await Assert.ThrowsAsync<SubscriptionUsageConflictException>(() =>
            store.SettleAsync(userId, Settlement(userId, second.OperationId, receiptId), token));

        var unstarted = Operation(userId, now);
        await store.AuthorizeAsync(unstarted, 0, policy, token);
        clock.Utc = now.AddMinutes(16);
        Assert.Equal(2, await store.ExpireDueAsync(adapter, clock.Utc, 20, token));
        Assert.Equal(0, await store.ExpireDueAsync(adapter, clock.Utc, 20, token));
        var recovery = await store.ReadUsageAsync(owner, second.OperationId, now, token);
        Assert.Equal("recovery-required", recovery.Event.Value.Status);
        Assert.Equal(2, recovery.Day.Value.Requests);
        await store.SettleAsync(userId, Settlement(userId, second.OperationId, Guid.NewGuid().ToString("D")), token);

        var events = await store.GetEventsAsync(adapter, owner, 20, token);
        Assert.Equal(3, events.Count);
        Assert.Equal(2, events.Count(item => item.Status == "settled"));
        Assert.Empty(await store.GetEventsAsync(adapter, Guid.NewGuid(), 20, token));
        Assert.Equal(2, (await store.GetAggregateAsync(owner, now, token)).DailyCalls);
        var firstPage = await store.GetAuditAsync(adapter, owner, null, 3, token);
        var secondPage = await store.GetAuditAsync(adapter, owner, firstPage.Last().Id, 20, token);
        Assert.Equal(3, firstPage.Count);
        Assert.NotEmpty(secondPage);
        Assert.Empty(firstPage.Select(item => item.Id).Intersect(secondPage.Select(item => item.Id)));

        clock.Utc = now.AddHours(2);
        Assert.Equal(new SandboxSubscriptionSweep(1, 0), await store.RetireDueAsync(adapter, 20, token));
        Assert.Null(await store.GetSubscriptionAsync(owner, token));
        Assert.True(await store.WasIssuedAsync(owner, token));
        Assert.True((await store.SettleAsync(userId, settlement, token)).AlreadySettled);
    }

    private sealed class FixtureClock(DateTime initial) : TimeProvider
    {
        internal DateTime Utc { get; set; } = initial;
        public override DateTimeOffset GetUtcNow() => new(Utc);
    }

    private static SubscriptionUsageEvent Operation(string userId, DateTime now) => new()
    {
        UserId = userId, OperationId = Guid.NewGuid().ToString("D"), Endpoint = "ask",
        ConsumingService = "WEB6", MeterCategory = "api.request", RequestFingerprint = new string('a', 64),
        Status = "authorized", AuthorizedAtUtc = now, ExpiresAtUtc = now.AddMinutes(15)
    };

    private static UsageSettlementRequest Settlement(string userId, string operationId, string receiptId) => new()
    {
        UserId = userId, OperationId = operationId, ConsumingService = "WEB6", Outcome = "succeeded",
        Provider = "WEB6", ProviderRequestId = receiptId, Units = 1, ActualCostUsd = 0,
        CostSource = "service-measured", PricingCatalogueVersion = "fixture-v1",
        ProviderReceipts =
        [
            new UsageProviderReceipt
            {
                Provider = "WEB6", ProviderRequestId = receiptId, Units = 1,
                CostSource = "service-measured", PricingCatalogueVersion = "fixture-v1"
            }
        ]
    };


    private static async Task VerifyWeb4RepositoryAsync(HolonManager manager, OASISDNA dna, Uri mongo, string database)
    {
        var existingDna = OASISDNAManager.OASISDNA;
        try
        {
            dna.OASIS.Sandbox = new SandboxSettings { Enabled = true };
            OASISDNAManager.OASISDNA = dna;
            var now = new DateTime(2026, 12, 16, 9, 0, 0, DateTimeKind.Utc);
            var clock = new FixtureClock(now);
            using var client = new MongoDB.Driver.MongoClient(mongo.OriginalString);
            var repository = new MongoSubscriptionUsageRepository(client, database, clock, sandboxHolonManager: () => manager);
            ISandboxSubscriptionStore provisioning = repository;
            ISubscriptionUsageRepository usage = repository;
            ISubscriptionBillingRepository billing = repository;
            var owner = Guid.NewGuid();
            var userId = owner.ToString("D");
            var token = CancellationToken.None;

            await provisioning.CreateSandboxSubscriptionAsync(userId, now, now.AddHours(1), token);
            Assert.True(SandboxSubscriptionRules.IsIssuedFreeSubscription(await billing.GetSubscriptionAsync(userId, token)));
            var operation = Operation(userId, now);
            Assert.Equal("authorized", (await usage.AuthorizeAsync(operation, 0, token)).Event.Status);
            Assert.True((await usage.StartAsync(new UsageStartRequest
                { UserId = userId, OperationId = operation.OperationId, ConsumingService = "WEB6" }, token)).Started);
            var settlement = Settlement(userId, operation.OperationId, Guid.NewGuid().ToString("D"));
            Assert.Equal("settled", (await usage.SettleAsync(userId, settlement, token)).Event.Status);
            Assert.Equal(1, (await usage.GetAggregateAsync(userId, token)).DailyCalls);

            var ledger = new HolonSandboxSubscriptionIssuance(manager, clock);
            Assert.Equal("settled", (await ledger.ReadUsageAsync(owner, operation.OperationId, now, token)).Event.Value.Status);
        }
        finally
        {
            OASISDNAManager.OASISDNA = existingDna;
        }
    }

    private static string Required(string name) =>
        Environment.GetEnvironmentVariable(name) ?? throw new InvalidOperationException(name + " is required.");

    private static Holon Record(Guid id, params (string Key, object Value)[] metadata) => new()
    {
        Id = id,
        Name = "Sandbox accounting integration test",
        IsPublic = false,
        MetaData = metadata.ToDictionary(entry => entry.Key, entry => entry.Value)
    };
}
