using NextGenSoftware.OASIS.ONET;
using OASIS.TestSupport;

namespace NextGenSoftware.OASIS.ONET.IntegrationTests;

/// <summary>Discovery and HyperDrive sync between nodes over loopback TCP. Signed: Tess (Claude).</summary>
public sealed class OnetOverTcpTests
{
    private const string Service = "hyperdrive-sync-v3";
    private static CancellationToken Timeout() => new CancellationTokenSource(TimeSpan.FromSeconds(20)).Token;

    [Fact]
    public async Task APublishedLeaseIsFoundByQuery()
    {
        var network = new TcpOnetNetwork();
        using var registryNode = new TcpOnetNode(network);
        using var host = new TcpOnetNode(network);
        using var client = new TcpOnetNode(network);
        _ = new ONETCapabilityRegistry(registryNode.Endpoint);

        var published = await new ONETCapabilityPublisher(host.Endpoint, registryNode.LocalNodeId)
            .PublishAsync(await host.AdvertiseAsync(ONETNodeProfile.Full, DateTime.UtcNow, Service), Timeout());
        Assert.False(published.IsError, published.Message);

        var directory = new ONETCapabilityDirectoryClient(client.Endpoint, registryNode.LocalNodeId);
        var found = await directory.SelectNodeAsync(new ONETCapabilityQuery { Service = Service }, Timeout());
        Assert.Equal(host.LocalNodeId, found.Result.NodeId);

        var missing = await directory.SelectNodeAsync(new ONETCapabilityQuery { Service = "other" }, Timeout());
        Assert.Equal("ONET_CAPABILITY_ROUTE_NOT_FOUND", missing.ErrorCode);
    }

    [Fact]
    public async Task ALeaseSignedByAnotherNodeIsRefused()
    {
        var network = new TcpOnetNetwork();
        using var registryNode = new TcpOnetNode(network);
        using var host = new TcpOnetNode(network);
        using var impostor = new TcpOnetNode(network);
        var registry = new ONETCapabilityRegistry(registryNode.Endpoint);

        var published = await new ONETCapabilityPublisher(impostor.Endpoint, registryNode.LocalNodeId)
            .PublishAsync(await host.AdvertiseAsync(ONETNodeProfile.Full, DateTime.UtcNow, Service), Timeout());

        Assert.Equal("ONET_CAPABILITY_IDENTITY_MISMATCH", published.ErrorCode);
        Assert.False(registry.TryGetCurrent(host.LocalNodeId, out _));
    }

    [Fact]
    public async Task ARegistryLearnsLeasesFromItsPeer()
    {
        var network = new TcpOnetNetwork();
        using var first = new TcpOnetNode(network);
        using var second = new TcpOnetNode(network);
        using var host = new TcpOnetNode(network);
        var source = new ONETCapabilityRegistry(first.Endpoint);
        var target = new ONETCapabilityRegistry(second.Endpoint);
        source.RegisterLocal(await host.AdvertiseAsync(ONETNodeProfile.Full, DateTime.UtcNow, Service), host.LocalNodeId);

        var reconciled = await new ONETCapabilityRegistryReconciler(target,
            new[] { new ONETCapabilityDirectoryClient(second.Endpoint, first.LocalNodeId) }, 1).ReconcileAsync(Timeout());

        Assert.Equal(1, reconciled.Result.LeasesImported);
        Assert.True(target.TryGetCurrent(host.LocalNodeId, out _));
    }

    [Fact]
    public async Task TwoDevicesSyncThroughADiscoveredHost()
    {
        var network = new TcpOnetNetwork();
        using var registryNode = new TcpOnetNode(network);
        using var host = new TcpOnetNode(network);
        using var phoneNode = new TcpOnetNode(network);
        using var laptopNode = new TcpOnetNode(network);
        var registry = new ONETCapabilityRegistry(registryNode.Endpoint);
        registry.RegisterLocal(await host.AdvertiseAsync(ONETNodeProfile.Full, DateTime.UtcNow, Service), host.LocalNodeId);
        var feed = new HostedSyncFeed();
        host.ServeSync(feed);
        ONETHyperDriveSyncTransport Transport(TcpOnetNode node) => new(node.Endpoint,
            new ONETCapabilityDirectoryClient(node.Endpoint, registryNode.LocalNodeId),
            new ONETCapabilityQuery { Service = Service, NodeProfile = ONETNodeProfile.Full });
        var avatar = Guid.NewGuid();
        using var phone = new EdgeDevice(avatar, Transport(phoneNode));
        using var laptop = new EdgeDevice(avatar, Transport(laptopNode));
        var id = Guid.NewGuid();
        await phone.WriteAsync(id, Guid.Empty, "{\"text\":\"over onet\"}");

        var pushed = await phone.Coordinator.SynchronizeOnceAsync(cancellationToken: Timeout());
        var pulled = await laptop.Coordinator.SynchronizeOnceAsync(cancellationToken: Timeout());

        Assert.False(pushed.IsError, pushed.Message);
        Assert.False(pulled.IsError, pulled.Message);
        Assert.Equal("{\"text\":\"over onet\"}", (await laptop.ReadAsync(id)).PayloadJson);
    }

    [Fact]
    public async Task AHostWithoutTheOperationKeepsTheOutbox()
    {
        var network = new TcpOnetNetwork();
        using var host = new TcpOnetNode(network);
        using var node = new TcpOnetNode(network);
        using var device = new EdgeDevice(Guid.NewGuid(), new ONETHyperDriveSyncTransport(node.Endpoint, host.LocalNodeId));
        await device.WriteAsync(Guid.NewGuid(), Guid.Empty, "{}");

        var cycle = await device.Coordinator.SynchronizeOnceAsync(cancellationToken: Timeout());

        Assert.Equal("ONET_OPERATION_NOT_FOUND", cycle.ErrorCode);
        Assert.Equal(1, await device.PendingAsync());
    }
}
