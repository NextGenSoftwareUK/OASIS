using NextGenSoftware.OASIS.API.Core.Managers.OASISHyperDrive.Synchronization;
using NextGenSoftware.OASIS.API.Providers.EdgeSQLiteOASIS;
using NextGenSoftware.OASIS.Common;
using NextGenSoftware.OASIS.HyperDrive.Synchronization;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace NextGenSoftware.OASIS.HyperDrive.Synchronization.IntegrationTests;

[TestClass]
public class LocalReplicationRestartIntegrationTests
{
    [TestMethod, TestCategory("Integration")]
    public async Task An_operation_that_failed_is_delivered_after_a_restart()
    {
        var root = Path.Combine(Path.GetTempPath(), "oasis-sync-it-" + Guid.NewGuid().ToString("N"));
        var projected = Path.Combine(root, "projected");
        Directory.CreateDirectory(root);
        var database = Path.Combine(root, "outbox.db");
        try
        {
            using (var store = new EdgeSQLiteSyncStateStore(database, localReplicationTargetIds: new[] { "directory" }))
            {
                var saved = await store.ApplyLocalMutationAsync(new EdgeLocalMutation {     OperationId = Guid.NewGuid(), DeviceId = Guid.NewGuid(), AvatarId = Guid.NewGuid(), EntityId = Guid.NewGuid(),     EntityType = "holon", Kind = SyncOperationKind.Upsert, LocalVersionId = Guid.NewGuid(),     PayloadJson = "{\"ordinal\":1}", CreatedUtc = DateTime.UtcNow } , default);
                Assert.IsFalse(saved.IsError, saved.Message);
                var offline = new DirectoryReplicationTarget(projected) { Offline = true };
                var failed = await new HyperDriveLocalReplicationCoordinator(store, offline).RunOnceAsync(10, default);
                Assert.AreEqual("TARGET_OFFLINE", failed.ErrorCode);
                Assert.AreEqual(0, Directory.GetFiles(projected).Length);
            }

            using (var reopened = new EdgeSQLiteSyncStateStore(database, localReplicationTargetIds: new[] { "directory" }))
            {
                var run = await new HyperDriveLocalReplicationCoordinator(reopened, new DirectoryReplicationTarget(projected)).RunOnceAsync(10, default);
                Assert.IsFalse(run.IsError, run.Message);
                Assert.AreEqual(1, run.Result.Completed);
                Assert.AreEqual(0, run.Result.Remaining);
                Assert.AreEqual("{\"ordinal\":1}", File.ReadAllText(Directory.GetFiles(projected).Single()));
            }
        }
        finally
        {
            Microsoft.Data.Sqlite.SqliteConnection.ClearAllPools();
            Directory.Delete(root, true);
        }
    }
}

/// <summary>A durable projection target: one file per applied operation, so what it received survives a restart.</summary>
public sealed class DirectoryReplicationTarget : IHyperDriveLocalReplicationTarget
{
    private readonly string _directory;
    public DirectoryReplicationTarget(string directory) => _directory = Directory.CreateDirectory(directory).FullName;
    public string LocalReplicationTargetId => "directory";
    public bool Offline { get; set; }

    public async Task<OASISResult<bool>> ApplyLocalMutationAsync(SyncOperation operation, CancellationToken cancellationToken)
    {
        if (Offline) return new OASISResult<bool> { IsError = true, ErrorCode = "TARGET_OFFLINE", Message = "offline" };
        await File.WriteAllTextAsync(Path.Combine(_directory, operation.OperationId.ToString("N") + ".json"), operation.PayloadJson, cancellationToken);
        return new OASISResult<bool>(true);
    }
}
