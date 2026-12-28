using System.Text.Json;
using NextGenSoftware.OASIS.API.Native.EndPoint.Edge;
using OASIS.TestSupport;

namespace NextGenSoftware.OASIS.API.Native.Integrated.EndPoint.Edge.IntegrationTests;

/// <summary>Both facades end to end over loopback. Signed: Tess (Claude).</summary>
public sealed class OASISEdgeApiOverLoopbackTests
{
    [Fact]
    public async Task TheHttpFacadeSyncsBetweenDevices()
    {
        using var server = new LoopbackHostedSyncServer();
        using var firstFolder = new DeviceFolder();
        using var secondFolder = new DeviceFolder();
        await using var first = new OASISEdgeAPI(firstFolder.Options(server.AvatarId),
            new HttpClient { BaseAddress = server.BaseAddress });
        await using var second = new OASISEdgeAPI(secondFolder.Options(server.AvatarId),
            new HttpClient { BaseAddress = server.BaseAddress });
        var id = Guid.NewGuid();
        await first.SaveEntityAsync(EdgeTestData.Note(id, "{\"n\":2}"));

        Assert.False((await first.SetConnectivityAsync(true)).IsError);
        Assert.False((await second.SetConnectivityAsync(true)).IsError);

        Assert.Equal(2, (await second.LoadEntityAsync<JsonElement>("note", id)).Result.Entity.GetProperty("n").GetInt32());
    }

    [Fact]
    public async Task TheOnetFacadeStartsAndSyncs()
    {
        using var server = new LoopbackHostedSyncServer();
        var network = new TcpOnetNetwork();
        using var host = await HostedOnetNode.StartAsync(network, server.Feed);
        using var node = new TcpOnetNode(network);
        using var folder = new DeviceFolder();
        using var api = new OASISEdgeOnetAPI(folder.Options(server.AvatarId), node, host.Node.LocalNodeId,
            server.CreateTransport());
        await api.SaveEntityAsync(EdgeTestData.Note(Guid.NewGuid(), "{}"));

        var started = await api.StartAsync(new NodeIdentity(node), new SwitchableConnectivity(true));

        Assert.False(started.IsError, started.Message);
        Assert.Equal(1, server.Feed.ChangeCount);
        Assert.Null(api.LastCapabilityAdvertisementError);
    }
}
