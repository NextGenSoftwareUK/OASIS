using System.Net;
using System.Net.Sockets;
using Xunit;
using static NextGenSoftware.OASIS.Edge.NearbySync.UnitTests.NearbyTestSupport;

namespace NextGenSoftware.OASIS.Edge.NearbySync.UnitTests;

public class NearbyLanDiscoveryTests
{
    private static NearbyLanDiscovery Local()
    {
        using var port = new UdpClient(new IPEndPoint(IPAddress.Loopback, 0));
        return new NearbyLanDiscovery(IPAddress.Loopback, ((IPEndPoint)port.Client.LocalEndPoint!).Port);
    }

    [Fact]
    public async Task PairedDevices_DiscoverThenExchangeWithoutHostedServices()
    {
        using var stop = new CancellationTokenSource(TimeSpan.FromSeconds(8));
        using var sender = new NearbyIdentity();
        using var receiver = new NearbyIdentity();
        Pair(sender, Guid.NewGuid(), receiver, AvatarId);
        using var host = new TcpNearbyLink();
        using var guest = new TcpNearbyLink();
        host.Start();
        guest.Start();
        using var server = new NearbyNode(sender, new[] { host });
        using var client = new NearbyNode(receiver, new[] { guest });
        _ = new NearbyPeerResponder(server, new EchoExchangeHandler());
        var lan = Local();
        var find = lan.FindAsync(receiver, sender.NodeId, stop.Token);
        var advertising = lan.AdvertiseAsync(sender, host, stop.Token);
        try
        {
            var endpoint = await find;
            Assert.Equal(host.Port, endpoint.Port);
            await guest.ConnectAsync(endpoint.Address.ToString(), endpoint.Port, stop.Token);
            var sync = await new NearbyPeerSyncTransport(client, sender.NodeId).ExchangeAsync(Request(), stop.Token);
            Assert.False(sync.IsError, sync.Message);
            Assert.Equal("cp:start", sync.Result.NextPullCheckpoint);
        }
        finally
        {
            stop.Cancel();
            try { await advertising; } catch (OperationCanceledException) { }
        }
    }

    [Fact]
    public async Task OtherPairedDeviceCannotImpersonateRequestedPeer()
    {
        using var receiver = new NearbyIdentity();
        using var expected = new NearbyIdentity();
        using var other = new NearbyIdentity();
        Pair(receiver, AvatarId, expected, Guid.NewGuid());
        Pair(receiver, AvatarId, other, Guid.NewGuid());
        using var host = new TcpNearbyLink();
        host.Start();
        var lan = Local();
        using var stop = new CancellationTokenSource(TimeSpan.FromMilliseconds(800));
        var find = lan.FindAsync(receiver, expected.NodeId, stop.Token);
        var announce = lan.AdvertiseAsync(other, host, stop.Token);
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => find);
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => announce);
    }
    [Fact]
    public async Task UnpairedDeviceCannotStartDiscovery()
    {
        using var identity = new NearbyIdentity();
        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            Local().FindAsync(identity, "unknown", CancellationToken.None));
    }

    [Fact]
    public async Task StoppingDiscoveryClosesWaitingReceiver()
    {
        using var identity = new NearbyIdentity();
        using var other = new NearbyIdentity();
        Pair(identity, AvatarId, other, Guid.NewGuid());
        using var stop = new CancellationTokenSource();
        var waiting = Local().FindAsync(identity, other.NodeId, stop.Token);
        stop.Cancel();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => waiting.WaitAsync(TimeSpan.FromSeconds(2)));
    }
}
