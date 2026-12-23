using NextGenSoftware.OASIS.API.Core.Enums;
using NextGenSoftware.OASIS.API.Core.Holons;
using NextGenSoftware.OASIS.API.Core.Interfaces;
using NextGenSoftware.OASIS.API.Core.Managers;
using NextGenSoftware.OASIS.API.Core.Queries;
using NextGenSoftware.OASIS.API.DNA;
using NextGenSoftware.OASIS.Common;

namespace NextGenSoftware.OASIS.API.Core.UnitTests;

/// <summary>A held native owner reads the private authority snapshots of a whole unit of work in ONE command when it
/// declares the batch capability, and one at a time (same observation, same bounds) when it does not.</summary>
public sealed class CosmicNativeAuthorityBatchTests
{
    private static readonly Guid Actor = Guid.NewGuid();

    private static readonly CosmicQueryCapabilities Capabilities = new(
        CosmicQueryFeatures.Membership | CosmicQueryFeatures.Paging,
        new[] { new CosmicQueryFieldCapability("Id", typeof(Guid), CosmicQueryComparisonOperator.Equal) });

    private class Owner : ICosmicNativeTransactionCommands
    {
        public readonly Dictionary<Guid, IHolon> Stored = new();
        public int PointReads, BatchReads;
        public List<Guid>? LastBatch;
        public ProviderType Authority => ProviderType.MongoDBOASIS;
        public CosmicQueryReadAccess Access { get; } = CosmicQueryReadAccess.OwnerOrPublic(Actor).Result;
        public ICosmicQueryStorageProvider Reads { get; } = new Provider();
        public Task<OASISResult<IHolon>> ReadAuthorityRecordAsync(Guid id, CancellationToken token)
        {
            PointReads++;
            Stored.TryGetValue(id, out var row);
            return Task.FromResult(new OASISResult<IHolon>(row!) { IsLoaded = true });
        }
        public Task<OASISResult<CosmicStagedUnitOfWork>> StageUnitOfWorkAsync(ConditionalHolonUnitOfWorkRequest request, CancellationToken token)
            => throw new InvalidOperationException("Not staged here.");
        public Task CommitAsync(CancellationToken token) => Task.CompletedTask;
        public Task RollbackAsync(CancellationToken token) => Task.CompletedTask;
        public ValueTask DisposeAsync() => ValueTask.CompletedTask;
    }

    private sealed class BatchOwner : Owner, ICosmicNativeTransactionBatchAuthorityCommands
    {
        public Func<IReadOnlyList<Guid>, OASISResult<IReadOnlyList<IHolon>>>? Override;
        public Task<OASISResult<IReadOnlyList<IHolon>>> ReadAuthorityRecordsAsync(IReadOnlyList<Guid> ids, CancellationToken token)
        {
            BatchReads++;
            LastBatch = ids.ToList();
            if (Override != null) return Task.FromResult(Override(ids));
            IReadOnlyList<IHolon> rows = ids.Where(Stored.ContainsKey).Select(id => Stored[id]).ToArray();
            return Task.FromResult(new OASISResult<IReadOnlyList<IHolon>>(rows) { IsLoaded = true });
        }
    }

    private sealed class Provider : ICosmicQueryStorageProvider, ICosmicNativeTransactionStorageProvider
    {
        public Owner? Next;
        public ProviderType QueryProviderType => ProviderType.MongoDBOASIS;
        public CosmicQueryCapabilities QueryCapabilities => Capabilities;
        public Task<OASISResult<IReadOnlyList<IHolon>>> ExecuteCosmicQueryAsync<T>(CosmicQueryPlan<T> plan, int maximumResults = 100, CancellationToken cancellationToken = default) where T : IHolon
            => throw new InvalidOperationException("Authority reads do not go through this provider here.");
        public Task<OASISResult<ICosmicNativeTransactionCommands>> OpenCosmicNativeTransactionAsync(CosmicQueryReadAccess access, CosmicNativeTransactionOptions options, CancellationToken token = default)
            => Task.FromResult(new OASISResult<ICosmicNativeTransactionCommands>(Next!));
    }

    private static HolonManager Manager()
    {
        var dna = new OASISDNA { OASIS = new NextGenSoftware.OASIS.API.DNA.OASIS { HyperDriveMode = HyperDriveModes.V2 } };
        return new HolonManager(null, dna, new ProviderManager(null, dna));
    }

    private static async Task<CosmicNativeTransaction> Open(Owner owner, CosmicNativeTransactionOptions? options = null)
    {
        var opened = await CosmicNativeTransaction.BeginAsync(Manager(), new Provider { Next = owner }, owner.Access, options);
        Assert.False(opened.IsError, opened.Message + opened.Exception);
        return opened.Result;
    }

    private static Holon Row() => new() { Id = Guid.NewGuid(), Name = "row" };

    [Fact]
    public void ThePlanIsOneIdentityMembershipWithOneSpareRowToDetectDuplicates()
    {
        var ids = Enumerable.Range(0, 5).Select(_ => Guid.NewGuid()).ToArray();
        var plan = CosmicNativeTransactionAuthorityRead.PlanMany(ids, ProviderType.MongoDBOASIS, Capabilities);
        Assert.False(plan.IsError, plan.Message);
        Assert.Equal(ids.Length + 1, plan.Result.Query.Limit);
    }

    [Fact]
    public void ThePlanRefusesEmptyDuplicateEmptyIdentityAndOversizedSets()
    {
        var one = Guid.NewGuid();
        foreach (var bad in new[]
        {
            Array.Empty<Guid>(),
            new[] { one, one },
            new[] { one, Guid.Empty },
            Enumerable.Range(0, CosmicNativeTransaction.MaximumAuthorityBatch + 1).Select(_ => Guid.NewGuid()).ToArray()
        })
            Assert.True(CosmicNativeTransactionAuthorityRead.PlanMany(bad, ProviderType.MongoDBOASIS, Capabilities).IsError);
        Assert.True(CosmicNativeTransactionAuthorityRead.PlanMany(null!, ProviderType.MongoDBOASIS, Capabilities).IsError);
        Assert.True(CosmicNativeTransactionAuthorityRead.PlanMany(new[] { one }, ProviderType.MongoDBOASIS, null!).IsError);
    }

    [Fact]
    public void ACapturedBatchIsCompleteAndUniqueOrAnError()
    {
        var a = Row(); var b = Row(); var ids = new[] { a.Id, b.Id };
        var ok = CosmicNativeTransactionAuthorityRead.CaptureMany(ids, new OASISResult<IReadOnlyList<IHolon>>(new IHolon[] { a }) { IsLoaded = true });
        Assert.False(ok.IsError); Assert.Single(ok.Result);
        Assert.True(CosmicNativeTransactionAuthorityRead.CaptureMany(ids, new OASISResult<IReadOnlyList<IHolon>>(new IHolon[] { a, a }) { IsLoaded = true }).IsError);
        Assert.True(CosmicNativeTransactionAuthorityRead.CaptureMany(ids, new OASISResult<IReadOnlyList<IHolon>>(new IHolon[] { Row() }) { IsLoaded = true }).IsError);
        Assert.True(CosmicNativeTransactionAuthorityRead.CaptureMany(ids, new OASISResult<IReadOnlyList<IHolon>>(new IHolon[] { a }) { IsLoaded = false }).IsError);
        Assert.True(CosmicNativeTransactionAuthorityRead.CaptureMany(ids, new OASISResult<IReadOnlyList<IHolon>>(new IHolon[] { a }) { IsLoaded = true, IsWarning = true }).IsError);
        Assert.True(CosmicNativeTransactionAuthorityRead.CaptureMany(ids, null!).IsError);
    }

    [Fact]
    public async Task ABatchCapableOwnerReadsEveryRecordInOneNativeCommand()
    {
        var owner = new BatchOwner(); var a = Row(); var b = Row(); var missing = Guid.NewGuid();
        owner.Stored[a.Id] = a; owner.Stored[b.Id] = b;
        await using var transaction = await Open(owner);
        var read = await transaction.ReadAuthorityRecordsAsync(new[] { a.Id, missing, b.Id });
        Assert.False(read.IsError, read.Message);
        Assert.Equal(1, owner.BatchReads); Assert.Equal(0, owner.PointReads);
        Assert.Same(a, read.Result[a.Id]); Assert.Same(b, read.Result[b.Id]); Assert.Null(read.Result[missing]);
        Assert.Equal(3, read.Result.Count);
    }

    [Fact]
    public async Task AnOwnerWithoutTheCapabilityIsReadOneRecordAtATimeWithTheSameObservation()
    {
        var owner = new Owner(); var a = Row(); var b = Row(); var missing = Guid.NewGuid();
        owner.Stored[a.Id] = a; owner.Stored[b.Id] = b;
        await using var transaction = await Open(owner);
        var read = await transaction.ReadAuthorityRecordsAsync(new[] { a.Id, missing, b.Id });
        Assert.False(read.IsError, read.Message);
        Assert.Equal(3, owner.PointReads);
        Assert.Same(a, read.Result[a.Id]); Assert.Same(b, read.Result[b.Id]); Assert.Null(read.Result[missing]);
    }

    [Fact]
    public async Task TheBatchCountsAsOneOperationAndItsRowsAgainstTheTransactionBounds()
    {
        var owner = new BatchOwner();
        var rows = Enumerable.Range(0, 4).Select(_ => Row()).ToArray();
        foreach (var row in rows) owner.Stored[row.Id] = row;
        // One operation allowed in total: four point reads would exceed it, one batch does not.
        await using var transaction = await Open(owner, new CosmicNativeTransactionOptions(maximumOperations: 1, maximumRows: 4));
        var read = await transaction.ReadAuthorityRecordsAsync(rows.Select(row => row.Id).ToArray());
        Assert.False(read.IsError, read.Message);
        var second = await transaction.ReadAuthorityRecordAsync(rows[0].Id);
        Assert.True(second.IsError); Assert.Equal("COSMIC_TRANSACTION_LIMIT", second.ErrorCode);
    }

    [Fact]
    public async Task ABatchThatWouldExceedTheRowBoundIsRefusedBeforeAnyRead()
    {
        var owner = new BatchOwner();
        await using var transaction = await Open(owner, new CosmicNativeTransactionOptions(maximumOperations: 8, maximumRows: 2));
        var read = await transaction.ReadAuthorityRecordsAsync(new[] { Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid() });
        Assert.True(read.IsError); Assert.Equal("COSMIC_TRANSACTION_LIMIT", read.ErrorCode);
        Assert.Equal(0, owner.BatchReads);
    }

    [Fact]
    public async Task AnIncompleteOrForeignBatchFaultsTheTransaction()
    {
        var a = Row();
        foreach (var answer in new Func<IReadOnlyList<Guid>, OASISResult<IReadOnlyList<IHolon>>>[]
        {
            _ => new OASISResult<IReadOnlyList<IHolon>>(new IHolon[] { a }) { IsLoaded = true },
            ids => new OASISResult<IReadOnlyList<IHolon>>(new IHolon[] { Row() }) { IsLoaded = true },
            ids => new OASISResult<IReadOnlyList<IHolon>>(new IHolon[] { new Holon { Id = ids[0] }, new Holon { Id = ids[0] } }) { IsLoaded = true },
            ids => new OASISResult<IReadOnlyList<IHolon>>(Array.Empty<IHolon>()) { IsLoaded = false },
        })
        {
            var owner = new BatchOwner { Override = answer };
            await using var transaction = await Open(owner);
            var read = await transaction.ReadAuthorityRecordsAsync(new[] { Guid.NewGuid(), Guid.NewGuid() });
            Assert.True(read.IsError);
            Assert.Equal(CosmicNativeTransactionState.Faulted, transaction.State);
        }
    }

    [Fact]
    public async Task ARepeatedOrEmptyIdentityIsRefusedWithoutReading()
    {
        var owner = new BatchOwner(); var id = Guid.NewGuid();
        await using var transaction = await Open(owner);
        Assert.True((await transaction.ReadAuthorityRecordsAsync(new[] { id, id })).IsError);
        Assert.True((await transaction.ReadAuthorityRecordsAsync(new[] { Guid.Empty })).IsError);
        Assert.True((await transaction.ReadAuthorityRecordsAsync(Array.Empty<Guid>())).IsError);
        Assert.Equal(0, owner.BatchReads);
        Assert.Equal(CosmicNativeTransactionState.Active, transaction.State);
    }

    // --- the owned-write authorization uses the batch, one observation per record, same checks ---

    private static Holon Stored(Guid actor) => new() { Id = Guid.NewGuid(), Name = "stored", CreatedByAvatarId = actor };

    private static async Task<(OASISResult<HolonManager.PreparedOwnedUnitOfWork> Result, int Point, int Many, List<IReadOnlyList<Guid>> Batches)> Prepare(
        IReadOnlyList<Holon> saves, bool withBatch)
    {
        var point = 0; var many = 0; var batches = new List<IReadOnlyList<Guid>>();
        var byId = saves.ToDictionary(row => row.Id);
        Func<Guid, Task<OASISResult<IHolon>>> pointRead = id =>
        {
            point++;
            return Task.FromResult(new OASISResult<IHolon>(byId.TryGetValue(id, out var row) ? row : null!) { IsLoaded = true });
        };
        Func<IReadOnlyList<Guid>, Task<OASISResult<IReadOnlyDictionary<Guid, IHolon>>>>? manyRead = !withBatch ? null : ids =>
        {
            many++; batches.Add(ids);
            return Task.FromResult(new OASISResult<IReadOnlyDictionary<Guid, IHolon>>(
                ids.ToDictionary(id => id, id => byId.TryGetValue(id, out var row) ? (IHolon)row : null!)) { IsLoaded = true });
        };
        var result = await Manager().PrepareOwnedUnitOfWorkAsync(saves.Cast<IHolon>().ToArray(), Array.Empty<IHolon>(), Actor,
            new CosmicWriteOptions(Guid.NewGuid(), new Dictionary<Guid, Guid?>()), true, ProviderType.MongoDBOASIS,
            Array.Empty<Guid>(), null, default, null, pointRead, null, null, manyRead);
        result.Result?.Dispose();
        return (result, point, many, batches);
    }

    [Fact]
    public async Task AUnitOfWorkObservesAllItsStoredRecordsWithOneBatchedRead()
    {
        var rows = Enumerable.Range(0, 5).Select(_ => Stored(Actor)).ToArray();
        var run = await Prepare(rows, withBatch: true);
        Assert.NotEqual("COSMIC_WRITE_OWNERSHIP_LOOKUP_FAILED", run.Result.ErrorCode);
        Assert.NotEqual("COSMIC_WRITE_FORBIDDEN", run.Result.ErrorCode);
        Assert.Equal(1, run.Many); Assert.Equal(0, run.Point);
        Assert.True(run.Batches.Single().ToHashSet().SetEquals(rows.Select(row => row.Id)));
    }

    [Fact]
    public async Task WithoutTheBatchEveryRecordIsStillObservedByPointReads()
    {
        var rows = Enumerable.Range(0, 5).Select(_ => Stored(Actor)).ToArray();
        var run = await Prepare(rows, withBatch: false);
        Assert.NotEqual("COSMIC_WRITE_OWNERSHIP_LOOKUP_FAILED", run.Result.ErrorCode);
        Assert.Equal(0, run.Many); Assert.Equal(5, run.Point);
    }

    [Fact]
    public async Task OneRecordNeedsNoBatch()
    {
        var run = await Prepare(new[] { Stored(Actor) }, withBatch: true);
        Assert.Equal(0, run.Many); Assert.Equal(1, run.Point);
    }

    [Fact]
    public async Task TheBatchedObservationStillEnforcesOwnership()
    {
        var other = Guid.NewGuid();
        var rows = new[] { Stored(Actor), Stored(other), Stored(Actor) };
        var run = await Prepare(rows, withBatch: true);
        Assert.True(run.Result.IsError);
        Assert.Equal("COSMIC_WRITE_FORBIDDEN", run.Result.ErrorCode);
        Assert.Equal(1, run.Many);
    }

    [Fact]
    public async Task AFailedBatchRefusesTheWriteAsAnUnverifiedOwnership()
    {
        var rows = new IHolon[] { Stored(Actor), Stored(Actor) };
        var result = await Manager().PrepareOwnedUnitOfWorkAsync(rows, Array.Empty<IHolon>(), Actor,
            new CosmicWriteOptions(Guid.NewGuid(), new Dictionary<Guid, Guid?>()), true, ProviderType.MongoDBOASIS,
            Array.Empty<Guid>(), null, default, null, id => Task.FromResult(new OASISResult<IHolon>(null!) { IsLoaded = true }), null, null,
            ids => Task.FromResult(new OASISResult<IReadOnlyDictionary<Guid, IHolon>> { IsError = true, ErrorCode = "X", Message = "batch failed" }));
        Assert.True(result.IsError);
        Assert.Equal("COSMIC_WRITE_OWNERSHIP_LOOKUP_FAILED", result.ErrorCode);
    }
}
