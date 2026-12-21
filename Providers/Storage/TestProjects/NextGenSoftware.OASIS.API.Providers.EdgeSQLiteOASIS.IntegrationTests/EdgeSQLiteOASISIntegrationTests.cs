using Microsoft.VisualStudio.TestTools.UnitTesting;
using NextGenSoftware.OASIS.API.Core.Managers.OASISHyperDrive.Synchronization;

namespace NextGenSoftware.OASIS.API.Providers.EdgeSQLiteOASIS.IntegrationTests;

/// <summary>Real SQLite files in a temporary directory the test owns: an offline edit must survive closing and reopening the store.</summary>
[TestClass]
public class EdgeSQLiteOASISIntegrationTests
{
    private static EdgeLocalMutation Mutation(Guid entityId, Guid versionId, string json) => new()
    {
        OperationId = Guid.NewGuid(), DeviceId = Guid.NewGuid(), AvatarId = Guid.NewGuid(), EntityId = entityId,
        EntityType = "holon", Kind = SyncOperationKind.Upsert, BaseVersionId = Guid.Empty,
        LocalVersionId = versionId, PayloadJson = json, CreatedUtc = DateTime.UtcNow
    };

    [TestMethod, TestCategory("Integration")]
    public async Task Offline_edit_survives_close_and_reopen_on_a_real_file()
    {
        var directory = Directory.CreateTempSubdirectory("oasis-edgesqlite-it-");
        try
        {
            var path = Path.Combine(directory.FullName, "edge.sqlite");
            var entityId = Guid.NewGuid();
            var versionId = Guid.NewGuid();
            using (var store = new EdgeSQLiteSyncStateStore(path))
            {
                var saved = await store.ApplyLocalMutationAsync(Mutation(entityId, versionId, "{\"name\":\"offline\"}"), default);
                Assert.IsFalse(saved.IsError, saved.Message);
                Assert.AreEqual(1L, saved.Result.DeviceSequence);
            }
            using (var reopened = new EdgeSQLiteSyncStateStore(path))
            {
                var entity = await reopened.LoadEntityAsync("holon", entityId, default);
                Assert.IsFalse(entity.IsError, entity.Message);
                Assert.AreEqual("{\"name\":\"offline\"}", entity.Result.PayloadJson);
                Assert.AreEqual(versionId, entity.Result.VersionId);
                var pending = await reopened.GetPendingOperationCountAsync(default);
                Assert.AreEqual(1L, pending.Result);
            }
        }
        finally { directory.Delete(recursive: true); }
    }
}
