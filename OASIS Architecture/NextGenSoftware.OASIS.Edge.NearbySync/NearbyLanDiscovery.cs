using System;
using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Threading;
using System.Threading.Tasks;

namespace NextGenSoftware.OASIS.Edge.NearbySync
{
    /// <summary>Short, opt-in discovery windows for an already paired Edge peer.
    /// Announcements carry no persistent identifiers. Discovery never grants trust or
    /// replaces the signed NearbyNode exchange. Supply the active LAN interface address.</summary>
    public sealed class NearbyLanDiscovery
    {
        private static readonly IPAddress Group = IPAddress.Parse("239.255.77.42");
        private readonly IPAddress _local;
        private readonly int _port;

        public NearbyLanDiscovery(IPAddress localAddress, int discoveryPort = 43742)
        {
            if (localAddress == null || localAddress.AddressFamily != AddressFamily.InterNetwork ||
                localAddress.Equals(IPAddress.Any))
                throw new ArgumentException("Select the local IPv4 interface.", nameof(localAddress));
            if (discoveryPort < 1024 || discoveryPort > 65535)
                throw new ArgumentOutOfRangeException(nameof(discoveryPort));
            _local = localAddress;
            _port = discoveryPort;
        }

        // Bind the address and port to the signature. A packet cannot redirect a
        // receiver to another machine. The random nonce changes every announcement.
        internal byte[] Announcement(NearbyIdentity identity, int port)
        {
            if (port < 1024 || port > 65535) throw new ArgumentOutOfRangeException(nameof(port));
            var payload = Encoding.ASCII.GetBytes("OASIS-LAN-1|" + _local + "|" +
                port.ToString(System.Globalization.CultureInfo.InvariantCulture) + "|" +
                DateTimeOffset.UtcNow.ToUnixTimeSeconds().ToString(System.Globalization.CultureInfo.InvariantCulture) +
                "|" + Guid.NewGuid().ToString("N"));
            var signature = identity.Sign(payload);
            return Encoding.ASCII.GetBytes(Encoding.ASCII.GetString(payload) + "|" + Convert.ToBase64String(signature));
        }

        internal static bool TryRead(byte[] packet, IPAddress source, NearbyIdentity identity,
            string pairedNodeId, out IPEndPoint endpoint)
        {
            endpoint = null;
            if (packet == null || packet.Length > 256 || packet.Length < 80) return false;
            var text = Encoding.ASCII.GetString(packet);
            var fields = text.Split('|');
            if (fields.Length != 6 || fields[0] != "OASIS-LAN-1" || fields[1] != source.ToString() ||
                !int.TryParse(fields[2], out var port) || port < 1024 || port > 65535 ||
                !long.TryParse(fields[3], out var timestamp) || !Guid.TryParseExact(fields[4], "N", out _)) return false;
            var now = DateTimeOffset.UtcNow.ToUnixTimeSeconds();
            if (timestamp < now - 30 || timestamp > now + 30) return false;
            byte[] signature;
            try { signature = Convert.FromBase64String(fields[5]); }
            catch (FormatException) { return false; }
            var payload = Encoding.ASCII.GetBytes(text.Substring(0, text.LastIndexOf('|')));
            if (!identity.TryVerify(pairedNodeId, payload, signature, out _)) return false;
            endpoint = new IPEndPoint(source, port);
            return true;
        }

        public async Task AdvertiseAsync(NearbyIdentity identity, TcpNearbyLink listener, CancellationToken stop)
        {
            using var socket = new UdpClient(new IPEndPoint(_local, 0));
            socket.Client.SetSocketOption(SocketOptionLevel.IP, SocketOptionName.MulticastInterface, _local.GetAddressBytes());
            socket.Client.SetSocketOption(SocketOptionLevel.IP, SocketOptionName.MulticastTimeToLive, 1);
            var destination = new IPEndPoint(Group, _port);
            while (!stop.IsCancellationRequested)
            {
                var bytes = Announcement(identity, listener.Port);
                await socket.SendAsync(bytes, bytes.Length, destination).ConfigureAwait(false);
                await Task.Delay(1500, stop).ConfigureAwait(false);
            }
        }

        public async Task<IPEndPoint> FindAsync(NearbyIdentity identity, string pairedNodeId, CancellationToken stop)
        {
            stop.ThrowIfCancellationRequested();
            if (!identity.IsTrusted(pairedNodeId)) throw new InvalidOperationException("Pair the other device first.");
            using var socket = new UdpClient(AddressFamily.InterNetwork);
            socket.Client.SetSocketOption(SocketOptionLevel.Socket, SocketOptionName.ReuseAddress, true);
            socket.Client.Bind(new IPEndPoint(IPAddress.Any, _port));
            socket.JoinMulticastGroup(Group, _local);
            using var registration = stop.Register(socket.Close);
            int receivedCount = 0;
            try
            {
                while (true)
                {
                    stop.ThrowIfCancellationRequested();
                    var received = await socket.ReceiveAsync().ConfigureAwait(false);
                    // Bound verification work on crowded local networks.
                    if (++receivedCount % 16 == 0)
                        await Task.Delay(250, stop).ConfigureAwait(false);
                    if (TryRead(received.Buffer, received.RemoteEndPoint.Address, identity, pairedNodeId, out var address))
                    {
                        stop.ThrowIfCancellationRequested();
                        return address;
                    }
                }
            }
            catch (Exception ex) when (stop.IsCancellationRequested && (ex is SocketException || ex is ObjectDisposedException))
            {
                throw new OperationCanceledException(stop);
            }
        }
    }
}
