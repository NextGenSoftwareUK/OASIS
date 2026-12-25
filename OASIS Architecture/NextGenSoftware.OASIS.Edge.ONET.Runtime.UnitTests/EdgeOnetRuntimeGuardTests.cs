using NextGenSoftware.OASIS.Edge.ONET.Runtime;
using OASIS.TestSupport;

namespace NextGenSoftware.OASIS.Edge.ONET.Runtime.UnitTests;

/// <summary>Composition and start-up guards; nothing is sent. Signed: Tess (Claude).</summary>
public sealed class EdgeOnetRuntimeGuardTests
{
    [Fact]
    public void AHostedNodeAndABindingTransportAreRequired()
    {
        using var server = new LoopbackHostedSyncServer();
        using var folder = new DeviceFolder();
        using var node = new TcpOnetNode(new TcpOnetNetwork());
        var options = folder.Options(Guid.NewGuid());

        Assert.Throws<ArgumentNullException>(() => new OASISEdgeOnetRuntime(options, null, "host", server.CreateTransport()));
        Assert.Throws<ArgumentException>(() => new OASISEdgeOnetRuntime(options, node, " ", server.CreateTransport()));
        Assert.Throws<ArgumentNullException>(() => new OASISEdgeOnetRuntime(options, node, "host", null));
    }

    [Fact]
    public void RenewalMustHappenBeforeTheLeaseExpires()
    {
        using var server = new LoopbackHostedSyncServer();
        using var folder = new DeviceFolder();
        using var node = new TcpOnetNode(new TcpOnetNetwork());

        Assert.Throws<ArgumentException>(() => new OASISEdgeOnetRuntime(folder.Options(Guid.NewGuid()), node, "host",
            server.CreateTransport(), capabilityLifetime: TimeSpan.FromMinutes(1),
            capabilityRenewalInterval: TimeSpan.FromMinutes(1)));
    }

    [Fact]
    public async Task StartRefusesAForeignIdentityOrNoMonitor()
    {
        using var server = new LoopbackHostedSyncServer();
        using var folder = new DeviceFolder();
        var network = new TcpOnetNetwork();
        using var node = new TcpOnetNode(network);
        using var other = new TcpOnetNode(network);
        await using var runtime = new OASISEdgeOnetRuntime(folder.Options(Guid.NewGuid()), node, "host",
            server.CreateTransport());

        var foreign = await runtime.StartAsync(new ForeignIdentity(other.LocalNodeId), new SwitchableConnectivity(false));
        var unmonitored = await runtime.StartAsync(new ForeignIdentity(node.LocalNodeId), null);

        Assert.Equal("EDGE_ONET_IDENTITY_MISMATCH", foreign.ErrorCode);
        Assert.Equal("EDGE_CONNECTIVITY_MONITOR_REQUIRED", unmonitored.ErrorCode);
    }

    private sealed class ForeignIdentity : NextGenSoftware.OASIS.Edge.Runtime.IEdgeNodeIdentity
    {
        public ForeignIdentity(string nodeId) => NodeId = nodeId;
        public string NodeId { get; }
        public string PublicKey => "";
        public Task<NextGenSoftware.OASIS.Common.OASISResult<string>> SignAsync(string message,
            CancellationToken cancellationToken) => throw new InvalidOperationException("Start must refuse before signing.");
    }
}
