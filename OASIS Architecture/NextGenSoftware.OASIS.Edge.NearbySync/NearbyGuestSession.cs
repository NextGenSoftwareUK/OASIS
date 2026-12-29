using System;
using System.Threading;
using System.Threading.Tasks;


namespace NextGenSoftware.OASIS.Edge.NearbySync
{
    /// <summary>Foreground-only, in-person guest link. The app owns consent and closes on pause.</summary>
    public sealed class NearbyGuestSession : IDisposable
    {
        private readonly NearbyIdentity _identity;
        private readonly IBleGattPort _radio;

        private readonly CancellationTokenSource _stop = new CancellationTokenSource();
        private NearbyGuestPairing _pairing;
        private NearbySession _session;
        public string PeerId { get; private set; }
        private int _closed;
        public bool Closed => Volatile.Read(ref _closed) != 0;
        public string Comparison => _pairing?.Comparison;
        public NearbyNode Node => _session?.Node;


        // The caller owns the radio. Guest identifiers only live for this session.
        public NearbyGuestSession(IBleGattPort radio)
        {
            _radio = radio ?? throw new ArgumentNullException(nameof(radio));
            _identity = new NearbyIdentity();
            try { _pairing = new NearbyGuestPairing(_identity, radio); }
            catch { Dispose(); throw; }
        }

        public async Task ExchangeAsync(CancellationToken cancellationToken = default)
        {
            using var linked = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken, _stop.Token);
            try { await _pairing.ExchangeAsync(linked.Token).ConfigureAwait(false); }
            catch { Dispose(); throw; }
        }

        public void Confirm(string comparison)
        {
            if (Closed || _pairing == null) throw new InvalidOperationException("No active guest pairing.");
            try
            {
                PeerId = _pairing.Confirm(comparison, out var device);
                _pairing.Dispose();
                _pairing = null;
                _session = new NearbySession(Guid.NewGuid(), _identity, bluetooth: _radio, bluetoothPeer: device);
            }
            catch { Dispose(); throw; }
        }

        public void Dispose()
        {
            if (Interlocked.Exchange(ref _closed, 1) != 0) return;
            _stop.Cancel();
            _pairing?.Dispose();
            _pairing = null;
            _session?.Dispose();
            _session = null;
            _identity.Dispose();
            _stop.Dispose();
        }
    }
}
