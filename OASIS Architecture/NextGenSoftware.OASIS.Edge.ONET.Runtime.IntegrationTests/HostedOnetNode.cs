using System;
using System.Threading.Tasks;
using NextGenSoftware.OASIS.Edge.Runtime;
using NextGenSoftware.OASIS.ONET;
using NextGenSoftware.OASIS.Common;
using System.Threading;

namespace OASIS.TestSupport
{
    /// <summary>The platform identity of a TCP node. Signed: Tess (Claude).</summary>
    public sealed class NodeIdentity : IEdgeNodeIdentity
    {
        private readonly TcpOnetNode _node;
        public NodeIdentity(TcpOnetNode node) => _node = node;
        public string NodeId => _node.LocalNodeId;
        public string PublicKey => _node.PublicKey;
        public Task<OASISResult<string>> SignAsync(string message, CancellationToken cancellationToken) =>
            _node.SignAsync(message, cancellationToken);
    }

    /// <summary>A hosted node: capability registry, sync operation and its own Full-profile lease.</summary>
    public sealed class HostedOnetNode : IDisposable
    {
        private HostedOnetNode(TcpOnetNetwork network) => Node = new TcpOnetNode(network);
        public TcpOnetNode Node { get; }
        public ONETCapabilityRegistry Registry { get; private set; }

        public static async Task<HostedOnetNode> StartAsync(TcpOnetNetwork network, HostedSyncFeed feed)
        {
            var host = new HostedOnetNode(network);
            host.Registry = new ONETCapabilityRegistry(host.Node.Endpoint);
            host.Node.ServeSync(feed);
            var lease = await host.Node.AdvertiseAsync(ONETNodeProfile.Full, DateTime.UtcNow, "hyperdrive-sync-v3");
            var registered = host.Registry.RegisterLocal(lease, host.Node.LocalNodeId);
            if (registered.IsError) throw new InvalidOperationException(registered.Message);
            return host;
        }

        public void Dispose() => Node.Dispose();
    }
}
