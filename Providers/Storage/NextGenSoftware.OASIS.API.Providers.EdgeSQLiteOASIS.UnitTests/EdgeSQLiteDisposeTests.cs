using NextGenSoftware.OASIS.API.Core.Managers.OASISHyperDrive.Synchronization;
using NextGenSoftware.OASIS.API.Providers.EdgeSQLiteOASIS;
using NextGenSoftware.OASIS.HyperDrive.Synchronization;
using Xunit;

namespace NextGenSoftware.OASIS.API.Providers.EdgeSQLiteOASIS.UnitTests;

public class EdgeSQLiteDisposeTests
{
    private sealed class Pause : IEdgeSQLiteTransactionFaultInjector
    {
        public readonly TaskCompletionSource Reached = new(TaskCreationOptions.RunContinuationsAsynchronously);
        public readonly TaskCompletionSource Release = new(TaskCreationOptions.RunContinuationsAsynchronously);

        public async Task OnBoundaryAsync(EdgeSQLiteTransactionBoundary boundary, CancellationToken cancellationToken)
        {
            Reached.TrySetResult();
            await Release.Task;
        }
    }

    private static EdgeLocalMutation Mutation() => new()
    {
        OperationId = Guid.NewGuid(), DeviceId = Guid.NewGuid(), AvatarId = Guid.NewGuid(), EntityId = Guid.NewGuid(),
        EntityType = "holon", Kind = SyncOperationKind.Upsert, LocalVersionId = Guid.NewGuid(), PayloadJson = "{}",
        CreatedUtc = DateTime.UtcNow
    };

    [Fact]
    public async Task ClosingDuringAMutationWaitsForItAndThenFreesTheDatabaseFile()
    {
        var directory = Directory.CreateTempSubdirectory("edge-dispose-").FullName;
        var pause = new Pause();
        var store = new EdgeSQLiteSyncStateStore(Path.Combine(directory, "edge.db"), pause);
        var mutation = store.ApplyLocalMutationAsync(Mutation(), default);
        await pause.Reached.Task.WaitAsync(TimeSpan.FromSeconds(10));

        Assert.False(await store.CloseAsync(TimeSpan.FromMilliseconds(200)));
        var closing = store.CloseAsync(TimeSpan.FromSeconds(20));
        Assert.False(closing.IsCompleted);
        pause.Release.TrySetResult();

        Assert.True(await closing);
        var saved = await mutation;
        Assert.False(saved.IsError, saved.Message);
        Assert.True((await store.GetPendingOperationCountAsync(default)).IsError);
        Directory.Delete(directory, true);
    }
}
