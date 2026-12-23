using System;
using System.Threading.Tasks;
using HotChocolate;
using Microsoft.AspNetCore.Http;
using NextGenSoftware.OASIS.Web8.Core.Enums;
using NextGenSoftware.OASIS.Web8.Core.Managers;
using NextGenSoftware.OASIS.Web8.Core.Models;

namespace NextGenSoftware.OASIS.Web8.WebAPI.GraphQL
{
    /// <summary>Root Mutation type for WEB8 mesh networking GraphQL mutations. Every field acts as the signed-in avatar.</summary>
    public class Mutation
    {
        /// <summary>Registers a node owned by the signed-in avatar. The endpoint URL must be https on a public host.</summary>
        public async Task<GalacticNode> RegisterNodeAsync(GalacticNode node, [Service] IHttpContextAccessor http)
        {
            var manager = new GalacticMeshManager(Web8GraphQLCaller.AvatarId(http));
            return Web8GraphQLCaller.Unwrap(await manager.RegisterNodeAsync(node));
        }

        /// <summary>
        /// Declares a link from the signed-in avatar's node A to node B (latency greater than 0 and at most 60000 ms); the
        /// reverse link is added too when the caller also owns node B.
        /// </summary>
        public async Task<bool> AddLinkAsync(Guid nodeAId, Guid nodeBId, [Service] IHttpContextAccessor http, double latencyMs = 50)
        {
            var manager = new GalacticMeshManager(Web8GraphQLCaller.AvatarId(http));
            return Web8GraphQLCaller.Unwrap(await manager.AddLinkAsync(nodeAId, nodeBId, latencyMs));
        }

        /// <summary>Records a heartbeat for one of the signed-in avatar's nodes, keeping it active in the mesh routing table.</summary>
        public async Task<bool> HeartbeatAsync(Guid nodeId, [Service] IHttpContextAccessor http)
        {
            var manager = new GalacticMeshManager(Web8GraphQLCaller.AvatarId(http));
            return Web8GraphQLCaller.Unwrap(await manager.HeartbeatAsync(nodeId));
        }

        /// <summary>Routes and relays a message from one of the signed-in avatar's nodes hop-by-hop to its destination, self-healing around failed nodes.</summary>
        public async Task<MeshRouteResult> SendMeshMessageAsync(MeshMessage message, [Service] IHttpContextAccessor http)
        {
            var manager = new GalacticMeshManager(Web8GraphQLCaller.AvatarId(http));
            return Web8GraphQLCaller.Unwrap(await manager.SendMessageAsync(message));
        }

        /// <summary>Translates a raw external payload into the unified WEB8 MeshMessage envelope.</summary>
        public MeshMessage TranslateInboundAsync(string rawPayload, BridgeFormat format, Guid sourceNodeId, Guid destinationNodeId)
        {
            var bridge = new ProtocolBridgeManager();
            return bridge.TranslateInbound(rawPayload, format, sourceNodeId, destinationNodeId);
        }

        /// <summary>Translates a unified WEB8 MeshMessage into a target protocol wire format.</summary>
        public string TranslateOutboundAsync(MeshMessage message, BridgeFormat targetFormat)
        {
            var bridge = new ProtocolBridgeManager();
            return bridge.TranslateOutbound(message, targetFormat);
        }
    }
}
