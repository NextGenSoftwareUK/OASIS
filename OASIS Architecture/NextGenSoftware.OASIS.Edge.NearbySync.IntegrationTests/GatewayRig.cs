using System;
using System.Net.Http;
using System.Threading;
using System.Threading.Tasks;
using NextGenSoftware.OASIS.API.Core.Managers.OASISHyperDrive.Synchronization;
using NextGenSoftware.OASIS.Common;
using NextGenSoftware.OASIS.Edge.NearbySync;

namespace OASIS.TestSupport
{
    /// <summary>A device and a gateway joined by real TCP, the gateway forwarding to the host over HTTP. Signed: Tess (Claude).</summary>
    public sealed class GatewayRig : IDisposable
    {
        private readonly NearbyIdentity _deviceIdentity = new NearbyIdentity();
        private readonly NearbyIdentity _gatewayIdentity = new NearbyIdentity();
        private readonly TcpNearbyLink _deviceLink = new TcpNearbyLink();
        private readonly TcpNearbyLink _gatewayLink = new TcpNearbyLink();
        private NearbyNode _deviceNode;
        private NearbyNode _gatewayNode;

        public NearbyPeerSyncTransport Transport { get; private set; }

        public static async Task<GatewayRig> StartAsync(Uri hostAddress, Guid avatarId)
        {
            var rig = new GatewayRig();
            rig._deviceIdentity.TrustPeer(rig._gatewayIdentity.PublicKey, Guid.NewGuid());
            rig._gatewayIdentity.TrustPeer(rig._deviceIdentity.PublicKey, avatarId);
            rig._deviceNode = new NearbyNode(rig._deviceIdentity, new INearbyLink[] { rig._deviceLink });
            rig._gatewayNode = new NearbyNode(rig._gatewayIdentity, new INearbyLink[] { rig._gatewayLink });
            _ = new NearbyPeerResponder(rig._gatewayNode,
                new GrantForwardingExchangeHandler(new HttpClient { BaseAddress = hostAddress }));
            rig._gatewayLink.Start();
            await rig._deviceLink.ConnectAsync("127.0.0.1", rig._gatewayLink.Port, CancellationToken.None);
            await EdgeTestData.WaitForAsync(() => rig._gatewayLink.ConnectedPeerIds.Count > 0);
            rig.Transport = new NearbyPeerSyncTransport(rig._deviceNode, rig._gatewayNode.NodeId, TimeSpan.FromSeconds(10));
            return rig;
        }

        public void Dispose()
        {
            _deviceNode?.Dispose();
            _gatewayNode?.Dispose();
            _deviceLink.Dispose();
            _gatewayLink.Dispose();
            _deviceIdentity.Dispose();
            _gatewayIdentity.Dispose();
        }
    }

    /// <summary>Puts a grant on each request before the real nearby transport sends it.</summary>
    public sealed class GrantAttachingTransport : IHyperDriveSyncTransport
    {
        private readonly IHyperDriveSyncTransport _inner;
        private readonly HyperDriveOfflineSessionGrant _grant;

        public GrantAttachingTransport(IHyperDriveSyncTransport inner, HyperDriveOfflineSessionGrant grant)
        {
            _inner = inner;
            _grant = grant;
        }

        public Task<OASISResult<SyncExchangeResponse>> ExchangeAsync(SyncExchangeRequest request,
            CancellationToken cancellationToken)
        {
            request.OfflineSessionGrant = _grant;
            return _inner.ExchangeAsync(request, cancellationToken);
        }
    }
}
