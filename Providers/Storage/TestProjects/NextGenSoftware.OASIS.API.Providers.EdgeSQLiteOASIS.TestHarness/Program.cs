// EdgeSQLiteOASIS test harness: writes an offline edit to a real SQLite file in a temp directory, closes and reopens the store, and
// checks the edit and its pending operation survived. Exit codes: 0 passed, 1 failed. No network.
using NextGenSoftware.OASIS.API.Core.Managers.OASISHyperDrive.Synchronization;
using NextGenSoftware.OASIS.API.Providers.EdgeSQLiteOASIS;

var directory = Directory.CreateTempSubdirectory("oasis-edgesqlite-harness-");
var ok = false;
try
{
    var path = Path.Combine(directory.FullName, "edge.sqlite");
    var entityId = Guid.NewGuid();
    var mutation = new EdgeLocalMutation
    {
        OperationId = Guid.NewGuid(), DeviceId = Guid.NewGuid(), AvatarId = Guid.NewGuid(), EntityId = entityId, EntityType = "holon",
        Kind = SyncOperationKind.Upsert, BaseVersionId = Guid.Empty, LocalVersionId = Guid.NewGuid(), PayloadJson = "{\"name\":\"offline\"}", CreatedUtc = DateTime.UtcNow
    };
    using (var store = new EdgeSQLiteSyncStateStore(path))
    {
        var saved = await store.ApplyLocalMutationAsync(mutation, default);
        Console.WriteLine($"[{(!saved.IsError ? "PASS" : "FAIL")}] ApplyLocalMutationAsync: {saved.Message}");
        if (saved.IsError) return 1;
    }
    using (var reopened = new EdgeSQLiteSyncStateStore(path))
    {
        var entity = await reopened.LoadEntityAsync("holon", entityId, default);
        var pending = await reopened.GetPendingOperationCountAsync(default);
        ok = !entity.IsError && entity.Result.PayloadJson == mutation.PayloadJson && pending.Result == 1;
        Console.WriteLine($"[{(ok ? "PASS" : "FAIL")}] Edit and pending operation survive reopen: {entity.Message}");
    }
}
finally { directory.Delete(recursive: true); }
return ok ? 0 : 1;
