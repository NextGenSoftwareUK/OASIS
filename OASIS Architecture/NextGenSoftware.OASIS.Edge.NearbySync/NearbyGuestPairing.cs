using System;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;

namespace NextGenSoftware.OASIS.Edge.NearbySync
{
    /// <summary>In-person pairing for temporary local play. No account data or credentials
    /// are exchanged. A local guest ID is never evidence of a hosted avatar identity.</summary>
    public sealed class NearbyGuestPairing : IDisposable
    {
        private const long OfferFrame = 0x31454c424741574f;
        private readonly NearbyReassembler _offers = new NearbyReassembler(4, 256, TimeSpan.FromSeconds(8));
        private readonly NearbyIdentity _local;
        private readonly BleNearbyLink _link;
        private readonly object _gate = new object();
        private readonly CancellationTokenSource _stop = new CancellationTokenSource(TimeSpan.FromMinutes(2));
        private byte[] _candidate;
        private string _device;
        private bool _closed;
        private bool _sent;

        public NearbyGuestPairing(NearbyIdentity temporaryIdentity, IBleGattPort radio)
        {
            _local = temporaryIdentity ?? throw new ArgumentNullException(nameof(temporaryIdentity));
            _link = new BleNearbyLink(radio);
            _link.FrameReceived += Receive;
        }

        // Freeze the first offer so the key cannot change under the confirmation button.
        private void Receive(string device, byte[] frame)
        {
            if (frame == null || frame.Length < NearbyFrameChunker.HeaderSize ||
                frame.Length > 512 || BitConverter.ToInt64(frame, 0) != OfferFrame ||
                BitConverter.ToUInt16(frame, 10) > 64) return;
            lock (_gate)
            {
                if (_closed || _stop.IsCancellationRequested || _candidate != null) return;
                var key = _offers.Add(device, frame);
                if (key == null || key.Length != _local.PublicKey.Length ||
                    NearbyIdentity.ComputeNodeId(key) == _local.NodeId) return;
                _candidate = key;
                _device = device;
            }
        }

        /// <summary>Run once. Only send the temporary public key to connected radios.</summary>
        public async Task ExchangeAsync(CancellationToken cancellationToken)
        {
            using var lifetime = CancellationTokenSource.CreateLinkedTokenSource(_stop.Token, cancellationToken);
            var token = lifetime.Token;
            while (true)
            {
                token.ThrowIfCancellationRequested();
                foreach (var peer in _link.ConnectedPeerIds.Take(4))
                {
                    lock (_gate)
                    {
                        if (_candidate != null && _device != peer) continue;
                    }
                    var frames = NearbyFrameChunker.Split(_local.PublicKey, _link.MaximumFrameSize, OfferFrame);
                    foreach (var frame in frames)
                        await _link.SendAsync(peer, frame, token).ConfigureAwait(false);
                    lock (_gate)
                    {
                        if (_candidate != null && _device == peer)
                        {
                            _sent = true;
                            return;
                        }
                    }
                }
                await Task.Delay(800, token).ConfigureAwait(false);
            }
        }

        public string Comparison
        {
            get
            {
                lock (_gate)
                {
                    if (_closed || !_sent || _stop.IsCancellationRequested) return null;
                    var a = _local.NodeId;
                    var b = NearbyIdentity.ComputeNodeId(_candidate);
                    return string.CompareOrdinal(a, b) < 0
                        ? a.Substring(0, 8) + " " + b.Substring(0, 8)
                        : b.Substring(0, 8) + " " + a.Substring(0, 8);
                }
            }
        }

        /// <summary>Call only after both players compare the full display in person.</summary>
        public string Confirm(string displayed) => Confirm(displayed, out _);

        public string Confirm(string displayed, out string device)
        {
            lock (_gate)
            {
                if (string.IsNullOrEmpty(displayed) || displayed != Comparison ||
                    !_link.ConnectedPeerIds.Contains(_device))
                    throw new InvalidOperationException("Compare the current pairing screens first.");
                var id = _local.TrustPeer(_candidate, Guid.NewGuid());
                device = _device;
                _sent = false;
                return id;
            }
        }

        public void Dispose()
        {
            lock (_gate)
            {
                if (_closed) return;
                _closed = true;
                _link.FrameReceived -= Receive;
            }
            _stop.Cancel();
            _link.Dispose();
            _stop.Dispose();
        }
    }
}
