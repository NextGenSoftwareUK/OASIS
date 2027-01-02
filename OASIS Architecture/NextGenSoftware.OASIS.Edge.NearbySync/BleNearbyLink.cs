using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;

namespace NextGenSoftware.OASIS.Edge.NearbySync
{
    /// <summary>Adapts a platform <see cref="IBleGattPort"/> to a nearby link with MTU-aware frame sizing.</summary>
    public sealed class BleNearbyLink : INearbyLink
    {
        private readonly IBleGattPort _port;
        private readonly SemaphoreSlim _writes = new SemaphoreSlim(1, 1);
        private readonly CancellationTokenSource _closed = new CancellationTokenSource();
        private int _disposed;

        private readonly string _onlyPeer;

        public BleNearbyLink(IBleGattPort port) : this(port, null) { }

        internal BleNearbyLink(IBleGattPort port, string onlyPeer)
        {
            _onlyPeer = onlyPeer;
            _port = port ?? throw new ArgumentNullException(nameof(port));
            _port.ValueReceived += OnValue;
        }

        public NearbyLinkKind Kind => NearbyLinkKind.BluetoothLE;

        /// <summary>
        /// Negotiated MTU minus ATT overhead (must be at least the chunker minimum; if a platform cannot negotiate
        /// above 23 the minimum is met but sync is very slow, so request a larger MTU).
        /// </summary>
        public int MaximumFrameSize => _port.NegotiatedMtu - BleGattProfile.AttOverheadBytes;

        public IReadOnlyCollection<string> ConnectedPeerIds => _onlyPeer == null
            ? _port.ConnectedDeviceIds : _port.ConnectedDeviceIds.Where(id => id == _onlyPeer).ToArray();
        public event Action<string, byte[]> FrameReceived;

        private void OnValue(string deviceId, byte[] value) {
            if (_onlyPeer == null || _onlyPeer == deviceId) FrameReceived?.Invoke(deviceId, value);
        }

        public async Task SendAsync(string peerId, byte[] frame, CancellationToken cancellationToken)
        {
            if (_onlyPeer != null && _onlyPeer != peerId) throw new InvalidOperationException("Device is outside this guest session.");
            if (Volatile.Read(ref _disposed) != 0) throw new ObjectDisposedException(nameof(BleNearbyLink));
            using var stop = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken, _closed.Token);
            // A GATT port may have a single outstanding notification callback across all peers.
            await _writes.WaitAsync(stop.Token).ConfigureAwait(false);
            try
            {
                stop.Token.ThrowIfCancellationRequested();
                // A second peer may have negotiated a smaller MTU while this frame was waiting.
                if (frame.Length > MaximumFrameSize)
                    throw new ArgumentException($"Frame exceeds the negotiated BLE limit of {MaximumFrameSize} bytes.", nameof(frame));
                await _port.WriteAsync(peerId, frame, stop.Token).ConfigureAwait(false);
            }
            finally { _writes.Release(); }
        }

        public void Dispose()
        {
            if (Interlocked.Exchange(ref _disposed, 1) != 0) return;
            _port.ValueReceived -= OnValue;
            _closed.Cancel();
            _closed.Dispose();
        }
    }
}
