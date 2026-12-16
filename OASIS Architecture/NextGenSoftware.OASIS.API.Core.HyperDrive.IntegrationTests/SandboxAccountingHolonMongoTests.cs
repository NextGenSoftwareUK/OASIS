using System.Text.Json;
using NextGenSoftware.OASIS.API.Core.Enums;
using NextGenSoftware.OASIS.API.Core.Holons;
using NextGenSoftware.OASIS.API.Core.Interfaces;
using NextGenSoftware.OASIS.API.Core.Managers;
using NextGenSoftware.OASIS.API.Core.Services.Subscriptions;
using NextGenSoftware.OASIS.API.DNA;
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
            var activated = await native.ActivateProviderAsync();
            Assert.False(activated.IsError, activated.Message);
            var providers = new ProviderManager(native, dna)
                { IsAutoFailOverEnabled = false, IsAutoLoadBalanceEnabled = false, IsAutoReplicationEnabled = false };
            providers.RegisterProvider(native);
            var manager = new HolonManager(native, dna, providers);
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
        }
        finally
        {
            await native.DeActivateProviderAsync();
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
