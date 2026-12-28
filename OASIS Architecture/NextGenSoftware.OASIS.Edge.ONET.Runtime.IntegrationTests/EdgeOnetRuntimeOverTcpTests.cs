using NextGenSoftware.OASIS.Edge.ONET.Runtime;
using NextGenSoftware.OASIS.ONET;
using OASIS.TestSupport;

namespace NextGenSoftware.OASIS.Edge.ONET.Runtime.IntegrationTests;

/// <summary>Bind over HTTP, then publish, discover and sync over TCP ONET. Signed: Tess (Claude).</summary>
public sealed class EdgeOnetRuntimeOverTcpTests
{
    [Fact]
    public async Task AnEdgeNodeBindsPublishesAndSyncs()
    {
        using var server = new LoopbackHostedSyncServer();
        var network = new TcpOnetNetwork();
        using var host = await HostedOnetNode.StartAsync(network, server.Feed);
        using var node = new TcpOnetNode(network);
        using var folder = new DeviceFolder();
        await using var runtime = new OASISEdgeOnetRuntime(folder.Options(server.AvatarId), node,
            host.Node.LocalNodeId, server.CreateTransport());
        await runtime.EdgeRuntime.Entities.SaveAsync(EdgeTestData.Note(Guid.NewGuid(), "{}"));

        var started = await runtime.StartAsync(new NodeIdentity(node), new SwitchableConnectivity(true));

        Assert.False(started.IsError, started.Message);
        Assert.Equal(node.LocalNodeId, server.BoundNodeId);
        Assert.True(host.Registry.TryGetCurrent(node.LocalNodeId, out var lease));
        Assert.Equal(ONETNodeProfile.Edge, lease.NodeProfile);
        Assert.Equal(1, server.Feed.ChangeCount);
        var again = await runtime.StartAsync(new NodeIdentity(node), new SwitchableConnectivity(true));
        Assert.Equal("EDGE_ONET_ALREADY_STARTED", again.ErrorCode);
    }
}
