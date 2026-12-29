using System.Net;
using System.Net.Sockets;
using Xunit;
using static NextGenSoftware.OASIS.Edge.NearbySync.UnitTests.NearbyTestSupport;

namespace NextGenSoftware.OASIS.Edge.NearbySync.UnitTests;

public class NearbySessionTests
{
    private sealed class Radio : IBleGattPort
    {
        public Radio Other;
        public int Writes;
        public int NegotiatedMtu => 64;
        public IReadOnlyCollection<string> ConnectedDeviceIds => new[] { "other" };
        public event Action<string, byte[]> ValueReceived;
        public Task WriteAsync(string deviceId, byte[] value, CancellationToken cancellationToken)
        {
            cancellationToken.ThrowIfCancellationRequested();
            Assert.True(value.Length <= NegotiatedMtu - BleGattProfile.AttOverheadBytes);
            Writes++;
            Other.ValueReceived?.Invoke("other", value);
            return Task.CompletedTask;
        }
    }

    [Fact]
    public async Task StandaloneGuestsExchangeWithoutAccountsAndCloseOnCancellation()
    {
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(5));
        var a = new Radio();
        var b = new Radio { Other = a };
        a.Other = b;
        using var first = new NearbyGuestSession(a);
        using var second = new NearbyGuestSession(b);
        await Task.WhenAll(first.ExchangeAsync(timeout.Token), second.ExchangeAsync(timeout.Token));
        Assert.Null(first.Node);
        Assert.Equal(first.Comparison, second.Comparison);
        first.Confirm(first.Comparison);
        second.Confirm(second.Comparison);
        second.Node.RegisterHandler(30, (_, _, bytes, _) => Task.FromResult(bytes));
        Assert.Equal(new byte[] { 5 }, await first.Node.RequestAsync(first.PeerId, 30, new byte[] { 5 }, null, timeout.Token));
        first.Dispose();
        Assert.Null(first.Node);
        using var cancelled = new NearbyGuestSession(a);
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => cancelled.ExchangeAsync(new CancellationToken(true)));
        Assert.True(cancelled.Closed);
    }

    [Fact]
    public async Task GuestPairingRequiresMatchingScreensAndDoesNotBindAHostedAvatar()
    {
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(5));
        using var phone = new NearbyIdentity();
        using var friend = new NearbyIdentity();
        var a = new Radio();
        var b = new Radio { Other = a };
        a.Other = b;
        using var first = new NearbyGuestPairing(phone, a);
        using var second = new NearbyGuestPairing(friend, b);
        Assert.Null(first.Comparison);
        await Task.WhenAll(first.ExchangeAsync(timeout.Token), second.ExchangeAsync(timeout.Token));
        var code = first.Comparison;
        Assert.NotNull(code);
        Assert.Equal(code, second.Comparison);
        Assert.False(phone.IsTrusted(friend.NodeId));
        Assert.Throws<InvalidOperationException>(() => first.Confirm("different"));
        Assert.Equal(friend.NodeId, first.Confirm(code, out var phonePeer));
        Assert.False(friend.IsTrusted(phone.NodeId));
        Assert.Equal(phone.NodeId, second.Confirm(code, out var friendPeer));
        Assert.False(phone.TryFindNodeByAvatar(AvatarId, out _));
        Assert.Throws<InvalidOperationException>(() => first.Confirm(code));
        first.Dispose();
        second.Dispose();
        using var guest = new NearbySession(AvatarId, phone, bluetooth: a, bluetoothPeer: phonePeer);
        using var host = new NearbySession(Guid.NewGuid(), friend, bluetooth: b, bluetoothPeer: friendPeer);
        using var unrelated = new NearbySession(Guid.NewGuid(), friend, bluetooth: b, bluetoothPeer: "another radio");
        Assert.False(unrelated.Node.HasDirectConnection);
        host.Node.RegisterHandler(30, (_, _, bytes, _) => Task.FromResult(bytes));
        var result = await guest.Node.RequestAsync(friend.NodeId, 30, new byte[] { 7 }, null, timeout.Token);
        Assert.Equal(new byte[] { 7 }, result);
    }
    [Fact]
    public async Task PairedEndpointsExchangeAcrossBluetoothAndLanRelay()
    {
        using var stop = new CancellationTokenSource(TimeSpan.FromSeconds(6));
        using var phone = new NearbyIdentity();
        using var bridge = new NearbyIdentity();
        using var laptop = new NearbyIdentity();
        var laptopAvatar = Guid.NewGuid();
        var bridgeAvatar = Guid.NewGuid();
        Pair(phone, AvatarId, laptop, laptopAvatar);
        Pair(bridge, bridgeAvatar, laptop, laptopAvatar);
        var a = new Radio();
        var b = new Radio { Other = a };
        a.Other = b;
        int port;
        using (var ephemeral = new UdpClient(new IPEndPoint(IPAddress.Loopback, 0)))
            port = ((IPEndPoint)ephemeral.Client.LocalEndPoint!).Port;
        using var sender = new NearbySession(AvatarId, phone, bluetooth: a);
        using var relay = new NearbySession(bridgeAvatar, bridge, IPAddress.Loopback, b, true, port);
        using var recipient = new NearbySession(laptopAvatar, laptop, IPAddress.Loopback, discoveryPort: port);
        var handler = new EchoExchangeHandler();
        _ = new NearbyPeerResponder(recipient.Node, handler);
        var joining = relay.ConnectAsync(laptop.NodeId, stop.Token);
        var announcing = recipient.AdvertiseAsync(stop.Token);
        await joining;
        var sync = await new NearbyPeerSyncTransport(sender.Node, laptop.NodeId).ExchangeAsync(Request(), stop.Token);
        Assert.False(sync.IsError, sync.Message);
        Assert.Equal("cp:start", sync.Result.NextPullCheckpoint);
        Assert.Equal(1, handler.Calls);
        Assert.True(a.Writes > 1 && b.Writes > 1);
        stop.Cancel();
        await announcing;
    }

    [Fact]
    public async Task BatterySaverTeardownStopsDiscovery()
    {
        using var identity = new NearbyIdentity();
        using var other = new NearbyIdentity();
        Pair(identity, AvatarId, other, Guid.NewGuid());
        using var session = new NearbySession(AvatarId, identity, IPAddress.Loopback);
        var joining = session.ConnectAsync(other.NodeId, CancellationToken.None);
        session.Dispose();
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => joining.WaitAsync(TimeSpan.FromSeconds(2)));
    }
}
