using NextGenSoftware.OASIS.API.Providers.EdgeSQLiteOASIS;
using Xunit;

public class DeferredActionTests
{
    [Fact]
    public async Task PendingDecisionSurvivesRestartAndLateRepliesCannotDeleteANewerRequest()
    {
        var db = Path.Combine(Path.GetTempPath(), "edge-test-" + Guid.NewGuid().ToString("N") + ".sqlite3");
        var owner = Guid.NewGuid();
        var other = Guid.NewGuid();
        var item = new EdgeDeferredAction(Guid.NewGuid(), Guid.NewGuid(), "Feed", 7, DateTime.UtcNow.Date.AddDays(1));
        var next = new EdgeDeferredAction(item.TargetId, Guid.NewGuid(), "Train", 8, item.ExpiresUtc);
        try
        {
            using (var store = new EdgeSQLiteSyncStateStore(db))
            {
                await store.CacheDisplayAsync(owner, "pets", "old");
                await store.CacheDisplayAsync(owner, "pets", "updated");
                Assert.True(await store.TryDeferAsync(owner, "care", item));
                Assert.False(await store.TryDeferAsync(owner, "care", item));
                Assert.False(await store.TryDeferAsync(owner, "care", next));
            }
            using (var store = new EdgeSQLiteSyncStateStore(db))
            {
                Assert.Null(await store.ReadDisplayAsync(other, "pets"));
                Assert.Null(await store.ReadDisplayAsync(owner, "another"));
                Assert.Equal("updated", await store.ReadDisplayAsync(owner, "pets"));
                Assert.Empty(await store.DeferredAsync(other, "care"));
                Assert.Empty(await store.DeferredAsync(owner, "another"));
                Assert.False(await store.ResolveDeferredAsync(other, "care", item.OperationId));
                var saved = Assert.Single(await store.DeferredAsync(owner, "care"));
                Assert.Equal(item.OperationId, saved.OperationId);
                Assert.Equal(item.TargetId, saved.TargetId);
                Assert.Equal(item.Revision, saved.Revision);
                Assert.Equal(item.ExpiresUtc, saved.ExpiresUtc);
                Assert.Equal(DateTimeKind.Utc, saved.ExpiresUtc.Kind);
                Assert.Equal(item.Action, saved.Action);
                Assert.True(await store.ResolveDeferredAsync(owner, "care", item.OperationId));
                Assert.True(await store.TryDeferAsync(owner, "care", next));
                Assert.False(await store.ResolveDeferredAsync(owner, "care", item.OperationId));
                Assert.Equal(next.OperationId, Assert.Single(await store.DeferredAsync(owner, "care")).OperationId);
            }
        }
        finally
        {
            foreach (var suffix in new[] { "", "-wal", "-shm" }) File.Delete(db + suffix);
        }
    }
}
