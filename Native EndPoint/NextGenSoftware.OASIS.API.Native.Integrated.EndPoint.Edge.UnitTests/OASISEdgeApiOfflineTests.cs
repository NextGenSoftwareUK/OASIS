using System.Text.Json;
using NextGenSoftware.OASIS.API.Native.EndPoint.Edge;
using NextGenSoftware.OASIS.Edge.Runtime;
using OASIS.TestSupport;

namespace NextGenSoftware.OASIS.API.Native.Integrated.EndPoint.Edge.UnitTests;

/// <summary>The facade with the network never used. Signed: Tess (Claude).</summary>
public sealed class OASISEdgeApiOfflineTests
{
    private static OASISEdgeAPI Create(DeviceFolder folder) => new OASISEdgeAPI(folder.Options(Guid.NewGuid()),
        new HttpClient { BaseAddress = new Uri("http://127.0.0.1:9/") });

    [Fact]
    public async Task EntitiesAreSavedReadListedAndDeletedOffline()
    {
        using var folder = new DeviceFolder();
        await using var api = Create(folder);
        var id = Guid.NewGuid();
        var write = EdgeTestData.Note(id, "{\"n\":1}");

        Assert.False((await api.SaveEntityAsync(write)).IsError);
        Assert.Equal(1, (await api.LoadEntityAsync<JsonElement>("note", id)).Result.Entity.GetProperty("n").GetInt32());
        Assert.Single((await api.LoadAllEntitiesAsync<JsonElement>("note")).Result);

        var deleted = await api.DeleteEntityAsync(new EdgeEntityDeleteRequest
        {
            OperationId = Guid.NewGuid(), EntityId = id, EntityType = "note", BaseVersionId = write.VersionId,
            VersionId = Guid.NewGuid(), CreatedUtc = DateTime.UtcNow
        });
        Assert.False(deleted.IsError, deleted.Message);
        Assert.Empty((await api.LoadAllEntitiesAsync<JsonElement>("note")).Result);
        Assert.Single((await api.LoadAllEntitiesAsync<JsonElement>("note", includeDeleted: true)).Result);
    }

    [Fact]
    public async Task InvalidRequestsAndOfflineSyncAreRefused()
    {
        using var folder = new DeviceFolder();
        await using var api = Create(folder);

        var invalid = await api.SaveEntityAsync(new EdgeEntityWriteRequest<JsonElement>());
        var sync = await api.SynchronizeAsync();
        var session = await api.AcquireOfflineSessionAsync(new[] { "world.read" }, 30);

        Assert.Equal("EDGE_ENTITY_WRITE_INVALID", invalid.ErrorCode);
        Assert.Equal("EDGE_OFFLINE", sync.ErrorCode);
        Assert.Equal("EDGE_OFFLINE_SESSION_NOT_CONFIGURED", session.ErrorCode);
        Assert.Null(api.Sessions);
    }
}
