using NextGenSoftware.OASIS.API.Core.Managers.OASISHyperDrive.Synchronization;
using Xunit;

namespace NextGenSoftware.OASIS.API.Providers.EdgeSQLiteOASIS.IntegrationTests;

/// <summary>A real SQLite file on disk, closed and reopened, as an app restart would. Signed: Tess (Claude).</summary>
public sealed class EdgeSQLiteRestartTests : IDisposable
{
    private readonly string _directory = Path.Combine(Path.GetTempPath(), "edgesqlite-it-" + Guid.NewGuid().ToString("N"));

    public EdgeSQLiteRestartTests() => Directory.CreateDirectory(_directory);
    public void Dispose() { if (Directory.Exists(_directory)) Directory.Delete(_directory, true); }

    [Fact]
    public async Task LocalWritesSurviveAReopen_AsEntitiesAndPendingOperations()
    {
        var path = Path.Combine(_directory, "edge.db");
        var mutation = new EdgeLocalMutation
        {
            OperationId = Guid.NewGuid(), DeviceId = Guid.NewGuid(), AvatarId = Guid.NewGuid(), EntityId = Guid.NewGuid(),
            EntityType = "Holon", Kind = SyncOperationKind.Upsert, BaseVersionId = Guid.Empty, LocalVersionId = Guid.NewGuid(),
            PayloadJson = "{\"name\":\"restart\"}", CreatedUtc = DateTime.UtcNow
        };

        var first = new EdgeSQLiteSyncStateStore(path);
        var applied = await first.ApplyLocalMutationAsync(mutation, default);
        Assert.False(applied.IsError, applied.Message);
        Assert.True(await first.CloseAsync(TimeSpan.FromSeconds(10)));

        var second = new EdgeSQLiteSyncStateStore(path);
        var loaded = await second.LoadEntityAsync("Holon", mutation.EntityId, default);
        Assert.False(loaded.IsError, loaded.Message);
        Assert.Equal(mutation.PayloadJson, loaded.Result.PayloadJson);
        Assert.Equal(mutation.LocalVersionId, loaded.Result.VersionId);
        Assert.False(loaded.Result.IsDeleted);

        var pending = await second.GetPendingOperationCountAsync(default);
        Assert.False(pending.IsError, pending.Message);
        Assert.Equal(1, pending.Result);
        var operations = await second.ReadPendingOperationsAsync(10, default);
        Assert.False(operations.IsError, operations.Message);
        Assert.Equal(mutation.OperationId, Assert.Single(operations.Result).OperationId);
        Assert.True(await second.CloseAsync(TimeSpan.FromSeconds(10)));
    }
}
