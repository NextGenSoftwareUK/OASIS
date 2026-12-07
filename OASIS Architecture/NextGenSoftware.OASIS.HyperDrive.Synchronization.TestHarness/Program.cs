// Queues one mutation in a real EdgeSQLite outbox and drains it. Usage: <working directory>
using NextGenSoftware.OASIS.API.Core.Managers.OASISHyperDrive.Synchronization;
using NextGenSoftware.OASIS.API.Providers.EdgeSQLiteOASIS;
using NextGenSoftware.OASIS.Common;
using NextGenSoftware.OASIS.HyperDrive.Synchronization;

if (args.Length != 1) { Console.Error.WriteLine("Pass a working directory."); return 2; }
Directory.CreateDirectory(args[0]);
using var store = new EdgeSQLiteSyncStateStore(Path.Combine(args[0], "outbox.db"), localReplicationTargetIds: new[] { "directory" });
var saved = await store.ApplyLocalMutationAsync(new EdgeLocalMutation {     OperationId = Guid.NewGuid(), DeviceId = Guid.NewGuid(), AvatarId = Guid.NewGuid(), EntityId = Guid.NewGuid(),     EntityType = "holon", Kind = SyncOperationKind.Upsert, LocalVersionId = Guid.NewGuid(),     PayloadJson = "{\"ordinal\":1}", CreatedUtc = DateTime.UtcNow } , default);
if (saved.IsError) { Console.Error.WriteLine(saved.Message); return 1; }
var target = new DirectoryReplicationTarget(Path.Combine(args[0], "projected"));
var run = await new HyperDriveLocalReplicationCoordinator(store, target).RunOnceAsync(100, default);
Console.WriteLine(run.IsError ? run.Message : $"completed={run.Result.Completed} remaining={run.Result.Remaining}");
return run.IsError ? 1 : 0;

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
