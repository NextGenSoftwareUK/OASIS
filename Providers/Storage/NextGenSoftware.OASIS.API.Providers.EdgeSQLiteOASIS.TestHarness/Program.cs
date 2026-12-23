using System;
using System.IO;
using NextGenSoftware.OASIS.API.Core.Managers.OASISHyperDrive.Synchronization;
using NextGenSoftware.OASIS.API.Providers.EdgeSQLiteOASIS;

// Writes one entity to a real SQLite file, reopens it and checks the entity and its pending operation. Exits 1 on any FAIL.
var directory = Path.Combine(Path.GetTempPath(), "edgesqlite-harness-" + Guid.NewGuid().ToString("N"));
Directory.CreateDirectory(directory);
bool failed = false;
void Report(string step, bool ok, string detail) { Console.WriteLine((ok ? "PASS " : "FAIL ") + step + ": " + detail); failed |= !ok; }
try
{
    var path = Path.Combine(directory, "edge.db");
    var mutation = new EdgeLocalMutation
    {
        OperationId = Guid.NewGuid(), DeviceId = Guid.NewGuid(), AvatarId = Guid.NewGuid(), EntityId = Guid.NewGuid(), EntityType = "Holon",
        Kind = SyncOperationKind.Upsert, LocalVersionId = Guid.NewGuid(), PayloadJson = "{\"name\":\"harness\"}", CreatedUtc = DateTime.UtcNow
    };
    var writer = new EdgeSQLiteSyncStateStore(path);
    var written = await writer.ApplyLocalMutationAsync(mutation, default);
    Report("write", !written.IsError, written.Message);
    Report("close", await writer.CloseAsync(TimeSpan.FromSeconds(10)), path);

    var reader = new EdgeSQLiteSyncStateStore(path);
    var loaded = await reader.LoadEntityAsync("Holon", mutation.EntityId, default);
    Report("reload", !loaded.IsError && loaded.Result.PayloadJson == mutation.PayloadJson, loaded.IsError ? loaded.Message : loaded.Result.PayloadJson);
    var pending = await reader.GetPendingOperationCountAsync(default);
    Report("pending", !pending.IsError && pending.Result == 1, pending.IsError ? pending.Message : pending.Result.ToString());
    await reader.CloseAsync(TimeSpan.FromSeconds(10));
}
finally { Directory.Delete(directory, true); }
return failed ? 1 : 0;
