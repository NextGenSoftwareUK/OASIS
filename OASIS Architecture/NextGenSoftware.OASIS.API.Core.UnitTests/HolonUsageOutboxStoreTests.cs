using NextGenSoftware.OASIS.API.Core.Services.Subscriptions;
using NextGenSoftware.OASIS.API.Providers.SQLLiteDBOASIS;

namespace NextGenSoftware.OASIS.API.Core.UnitTests;

/// <summary>The usage outbox holon store on a real SQLite provider: unique begin, revision-checked transitions, leases, queries.</summary>
public sealed class HolonUsageOutboxStoreTests : IAsyncLifetime
{
    private string _file;
    private SQLLiteDBOASIS _provider;
    private HolonUsageOutboxStore _store;

    public async Task InitializeAsync()
    {
        _file = Path.Combine(Path.GetTempPath(), "oasis-outbox-store-" + Guid.NewGuid().ToString("N") + ".db");
        _provider = new SQLLiteDBOASIS("Data Source=" + _file);
        Assert.False((await _provider.ActivateProviderAsync()).IsError);
        _store = new HolonUsageOutboxStore(_provider, "WEB6");
        await _store.InitializeAsync(default);
    }

    public Task DisposeAsync()
    {
        _provider.Dispose();
        Microsoft.Data.Sqlite.SqliteConnection.ClearAllPools();
        foreach (var path in new[] { _file, _file + "-wal", _file + "-shm", _file + "-journal" }) if (File.Exists(path)) File.Delete(path);
        return Task.CompletedTask;
    }

    private static UsageOutboxOperation New(string owner = "owner") => new()
    {
        Id = Guid.NewGuid().ToString("D"), UserId = Guid.NewGuid().ToString("D"), Service = "WEB6", ExecutionOwner = owner,
        State = "executing", Policy = new UsageEndpointPolicy { MeterCategory = "api.request" }
    };

    private static UsageSettlementRequest Settlement(UsageOutboxOperation operation) => new()
    {
        OperationId = operation.Id, UserId = operation.UserId, ConsumingService = "WEB6", Outcome = "succeeded", Units = 1,
        ActualCostUsd = 0, EstimatedCostUsd = 0, CostSource = "service-catalogue", PricingCatalogueVersion = "test-v1",
        Provider = "WEB6", ProviderRequestId = operation.Id
    };

    [Fact]
    public async Task DuplicateBeginIsRejectedAndTheFirstRecordSurvives()
    {
        var operation = New();
        Assert.True(await _store.TryBeginAsync(operation, default));
        var duplicate = New("intruder"); duplicate.Id = operation.Id;
        Assert.False(await _store.TryBeginAsync(duplicate, default));
        Assert.Equal("owner", (await _store.GetAsync(operation.Id, default)).ExecutionOwner);
    }

    [Fact]
    public async Task ConcurrentBeginGrantsExactlyOneExecution()
    {
        var id = Guid.NewGuid().ToString("D");
        var results = await Task.WhenAll(Enumerable.Range(0, 8).Select(n =>
        {
            var op = New("racer-" + n); op.Id = id;
            return _store.TryBeginAsync(op, default);
        }));
        Assert.Equal(1, results.Count(granted => granted));
    }

    [Fact]
    public async Task MissingOperationIsNull() => Assert.Null(await _store.GetAsync(Guid.NewGuid().ToString("D"), default));

    [Fact]
    public async Task SettlementIsLeasedOnceAcknowledgedAndSettled()
    {
        var operation = New();
        await _store.TryBeginAsync(operation, default);
        await _store.RecordObservedOutcomeAsync(operation.Id, "owner", "succeeded", default);
        await _store.EnqueueAsync(operation.Id, "owner", Settlement(operation), 1, default);
        var now = DateTime.UtcNow;
        var claimed = await _store.ClaimPendingAsync("WEB6", "worker-a", now, TimeSpan.FromMinutes(1), default);
        Assert.Equal(operation.Id, claimed.Id);
        Assert.Null(await _store.ClaimPendingAsync("WEB6", "worker-b", now, TimeSpan.FromMinutes(1), default));
        await Assert.ThrowsAsync<UsageProtocolException>(() => _store.AcknowledgeAsync(operation.Id, "worker-b", now, default));
        await _store.AcknowledgeAsync(operation.Id, "worker-a", now, default);
        Assert.Equal("settled", (await _store.GetAsync(operation.Id, default)).State);
    }

    [Fact]
    public async Task DeadletterRequeueIsAuditedAndIdempotent()
    {
        var operation = New();
        await _store.TryBeginAsync(operation, default);
        await _store.RecordObservedOutcomeAsync(operation.Id, "owner", "succeeded", default);
        await _store.EnqueueAsync(operation.Id, "owner", Settlement(operation), 1, default);
        var claimed = await _store.ClaimOperationAsync(operation.Id, "worker", DateTime.UtcNow, TimeSpan.FromMinutes(1), default);
        await _store.RetryAsync(operation.Id, "worker", DateTime.UtcNow, "permanent", true, default);
        Assert.Equal("deadletter", (await _store.GetAsync(operation.Id, default)).State);
        var action = Guid.NewGuid().ToString("D"); var admin = Guid.NewGuid().ToString("D");
        await _store.RequeueDeadletterAsync("WEB6", operation.Id, action, admin, "reviewed", default);
        await _store.RequeueDeadletterAsync("WEB6", operation.Id, action, admin, "reviewed", default);
        var requeued = await _store.GetAsync(operation.Id, default);
        Assert.Equal("pending", requeued.State);
        Assert.Single(requeued.AdministrativeActions);
        Assert.NotNull(claimed);
    }

    [Fact]
    public async Task InterruptedAndSnapshotQueriesReadTheHolonRecords()
    {
        var operation = New();
        await _store.TryBeginAsync(operation, default);
        await _store.MarkIndeterminateAsync(operation.Id, "owner", "lost process", default);
        var interrupted = await _store.FindInterruptedAsync("WEB6", DateTime.UtcNow.AddMinutes(5), 10, default);
        Assert.Contains(interrupted, row => row.Id == operation.Id);
        var snapshot = await _store.GetAdministrativeSnapshotAsync("WEB6", "recovery-required", 10, default);
        Assert.Contains(snapshot, row => row.Id == operation.Id);
        Assert.DoesNotContain(await _store.GetAdministrativeSnapshotAsync("WEB6", "settled", 10, default), row => row.Id == operation.Id);
    }

    [Fact]
    public void LegacyDocumentWithoutPolicyAttemptLimitKeepsTheDefault()
    {
        var document = UsageOutboxHolonRecord.Serialize(New());
        var node = System.Text.Json.Nodes.JsonNode.Parse(document)!;
        node["Policy"]!.AsObject().Remove("MaximumProviderAttempts");
        Assert.Equal(512, UsageOutboxHolonRecord.FromDocument(node.ToJsonString()).Policy.MaximumProviderAttempts);
    }
}
