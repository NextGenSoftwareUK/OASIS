using System.Text.Json;
using NextGenSoftware.OASIS.Edge.Runtime;
using OASIS.TestSupport;

namespace NextGenSoftware.OASIS.Edge.Runtime.IntegrationTests;

/// <summary>The runtime over real SQLite and loopback HTTP. Signed: Tess (Claude).</summary>
public sealed class EdgeRuntimeOverHttpTests
{
    [Fact]
    public async Task AnOfflineWriteReachesASecondDeviceAfterReconnecting()
    {
        using var server = new LoopbackHostedSyncServer();
        using var phoneFolder = new DeviceFolder();
        using var laptopFolder = new DeviceFolder();
        await using var phone = new OASISEdgeRuntime(phoneFolder.Options(server.AvatarId), server.CreateTransport());
        await using var laptop = new OASISEdgeRuntime(laptopFolder.Options(server.AvatarId), server.CreateTransport());
        var id = Guid.NewGuid();

        var saved = await phone.Entities.SaveAsync(EdgeTestData.Note(id, "{\"text\":\"offline\"}"));
        Assert.False(saved.IsError, saved.Message);
        Assert.Equal("EDGE_OFFLINE", (await phone.SynchronizeAsync()).ErrorCode);

        var pushed = await phone.SetConnectivityAsync(true);
        var pulled = await laptop.SetConnectivityAsync(true);

        Assert.False(pushed.IsError, pushed.Message);
        Assert.False(pulled.IsError, pulled.Message);
        var read = await laptop.Entities.LoadAsync<JsonElement>("note", id);
        Assert.Equal("offline", read.Result.Entity.GetProperty("text").GetString());
    }

    [Fact]
    public async Task MonitoringRecoversWhenTheHostComesBack()
    {
        using var server = new LoopbackHostedSyncServer { Unavailable = true };
        using var folder = new DeviceFolder();
        await using var runtime = new OASISEdgeRuntime(folder.Options(server.AvatarId), server.CreateTransport());
        await runtime.Entities.SaveAsync(EdgeTestData.Note(Guid.NewGuid(), "{}"));

        await runtime.StartConnectivityMonitoringAsync(new SwitchableConnectivity(true));
        Assert.Equal(0, server.Feed.ChangeCount);
        server.Unavailable = false;

        await EdgeTestData.WaitForAsync(() => server.Feed.ChangeCount == 1);
        runtime.StopConnectivityMonitoring();
    }

    [Fact]
    public async Task AnOfflineSessionIsIssuedByTheHostAndResumedOffline()
    {
        using var server = new LoopbackHostedSyncServer();
        using var folder = new DeviceFolder();
        var validator = new EcdsaEdgeOfflineGrantValidator(Convert.ToBase64String(server.HostPublicKey));
        await using var runtime = new OASISEdgeRuntime(folder.Options(server.AvatarId), server.CreateTransport(),
            new ProcessSessionStore(), validator);

        var issued = await runtime.AcquireOfflineSessionAsync(new[] { "world.read" }, 30);
        Assert.False(issued.IsError, issued.Message);

        var resumed = await runtime.ResumeOfflineSessionAsync(new[] { "world.read" });
        Assert.False(resumed.IsError, resumed.Message);
        var refused = await runtime.ResumeOfflineSessionAsync(new[] { "world.write" });
        Assert.Equal("EDGE_OFFLINE_SESSION_REJECTED", refused.ErrorCode);
    }
}
