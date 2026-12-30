using Xunit;

namespace NextGenSoftware.OASIS.Edge.NearbySync.UnitTests;

public class BleNearbyLinkTests
{
    private sealed class BusyPort : IBleGattPort
    {
        public int NegotiatedMtu { get; set; } = 128;
        public IReadOnlyCollection<string> ConnectedDeviceIds => new[] { "a", "b" };
        public event Action<string, byte[]> ValueReceived { add { } remove { } }
        public readonly TaskCompletionSource<bool> Ready = new(TaskCreationOptions.RunContinuationsAsynchronously);
        public int Writes;

        public Task WriteAsync(string deviceId, byte[] value, CancellationToken cancellationToken)
        {
            Interlocked.Increment(ref Writes);
            return Ready.Task.WaitAsync(cancellationToken);
        }
    }

    [Fact]
    public async Task ClosingLinkCancelsActiveAndQueuedFrames()
    {
        var radio = new BusyPort();
        using var link = new BleNearbyLink(radio);
        var first = link.SendAsync("a", new byte[32], CancellationToken.None);
        var queued = link.SendAsync("b", new byte[32], CancellationToken.None);
        Assert.Equal(1, radio.Writes);
        link.Dispose();
        foreach (var send in new[] { first, queued })
            await Assert.ThrowsAnyAsync<OperationCanceledException>(() => send.WaitAsync(TimeSpan.FromSeconds(2)));
        Assert.Equal(1, radio.Writes);
        await Assert.ThrowsAsync<ObjectDisposedException>(() => link.SendAsync("a", new byte[1], CancellationToken.None));
    }

    [Fact]
    public async Task WaitingFramesObserveChangedMtuAndReleaseTheQueue()
    {
        var radio = new BusyPort();
        using var link = new BleNearbyLink(radio);
        var first = link.SendAsync("a", new byte[32], CancellationToken.None);
        var queued = link.SendAsync("b", new byte[32], CancellationToken.None);
        radio.NegotiatedMtu = 23;
        radio.Ready.SetResult(true);
        await first;
        await Assert.ThrowsAsync<ArgumentException>(() => queued);
        await link.SendAsync("b", new byte[20], CancellationToken.None);
        Assert.Equal(2, radio.Writes);
    }
}
