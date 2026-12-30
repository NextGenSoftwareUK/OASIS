using System;
using System.Collections.Generic;
using System.Net;
using System.Threading;
using System.Threading.Tasks;

namespace NextGenSoftware.OASIS.Edge.NearbySync
{
    /// <summary>One avatar's optional Edge links. The host owns the identity and radio port.</summary>
    public sealed class NearbySession : IDisposable
    {
        private readonly CancellationTokenSource _lifetime = new CancellationTokenSource();
        private readonly TcpNearbyLink _tcp;
        private readonly BleNearbyLink _ble;
        private readonly NearbyLanDiscovery _lan;
        private int _closed;

        public Guid AvatarId { get; }
        public NearbyIdentity Identity { get; }
        public NearbyNode Node { get; }

        public NearbySession(Guid avatarId, NearbyIdentity identity, IPAddress lanInterface = null,
            IBleGattPort bluetooth = null, bool relayForOthers = false, int discoveryPort = 43742, string bluetoothPeer = null)
        {
            if (avatarId == Guid.Empty) throw new ArgumentException("Avatar required.", nameof(avatarId));
            if (bluetooth == null && lanInterface == null) throw new ArgumentException("Enable a nearby link.");
            Identity = identity ?? throw new ArgumentNullException(nameof(identity));
            AvatarId = avatarId;
            try
            {
                var links = new List<INearbyLink>();
                if (lanInterface != null)
                {
                    _lan = new NearbyLanDiscovery(lanInterface, discoveryPort);
                    _tcp = new TcpNearbyLink();
                    _tcp.Start();
                    links.Add(_tcp);
                }
                if (bluetooth != null)
                {
                    _ble = new BleNearbyLink(bluetooth, bluetoothPeer);
                    links.Add(_ble);
                }
                Node = new NearbyNode(identity, links, new NearbyNodeOptions { RelayForOthers = relayForOthers });
            }
            catch { Dispose(); throw; }
        }

        private CancellationTokenSource OpenWindow(CancellationToken stop)
        {
            if (_closed != 0) throw new ObjectDisposedException(nameof(NearbySession));
            if (_lan == null) throw new InvalidOperationException("LAN discovery is disabled.");
            var window = CancellationTokenSource.CreateLinkedTokenSource(stop, _lifetime.Token);
            window.CancelAfter(TimeSpan.FromSeconds(30));
            return window;
        }

        public async Task AdvertiseAsync(CancellationToken stop)
        {
            using var window = OpenWindow(stop);
            try { await _lan.AdvertiseAsync(Identity, _tcp, window.Token).ConfigureAwait(false); }
            catch (OperationCanceledException) when (window.IsCancellationRequested) { }
        }

        public async Task ConnectAsync(string pairedNodeId, CancellationToken stop)
        {
            using var window = OpenWindow(stop);
            var address = await _lan.FindAsync(Identity, pairedNodeId, window.Token).ConfigureAwait(false);
            if (!Identity.IsTrusted(pairedNodeId)) throw new InvalidOperationException("Pairing removed.");
            await _tcp.ConnectAsync(address.Address.ToString(), address.Port, window.Token).ConfigureAwait(false);
        }

        public void Dispose()
        {
            if (Interlocked.Exchange(ref _closed, 1) != 0) return;
            _lifetime.Cancel();
            Node?.Dispose();
            _ble?.Dispose();
            _tcp?.Dispose();
            _lifetime.Dispose();
        }
    }
}
