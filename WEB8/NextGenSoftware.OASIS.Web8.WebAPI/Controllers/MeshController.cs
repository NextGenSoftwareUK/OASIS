using System;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using NextGenSoftware.OASIS.Common;
using NextGenSoftware.OASIS.Web8.Core.Managers;
using NextGenSoftware.OASIS.Web8.Core.Models;

namespace NextGenSoftware.OASIS.Web8.WebAPI.Controllers
{
    /// <summary>
    /// The WEB8 fractal holonic mesh - register nodes, declare links, compute routes and relay messages with self-healing
    /// failover. Changes and sends act only on the signed-in avatar's own nodes.
    /// </summary>
    [ApiController]
    [Route("v1/mesh")]
    public class MeshController : Web8ControllerBase
    {
        /// <summary>Registers a node owned by the signed-in avatar. The endpoint URL must be https on a public host.</summary>
        [HttpPost("nodes")]
        [ProducesResponseType(typeof(GalacticNode), StatusCodes.Status200OK)]
        public async Task<IActionResult> RegisterNode([FromBody] GalacticNode node)
        {
            GalacticMeshManager manager = new GalacticMeshManager(AvatarId);
            return Reply(await manager.RegisterNodeAsync(node));
        }

        /// <summary>Lists the mesh nodes. Other owners' nodes come without endpoint URL and owner id.</summary>
        [HttpGet("nodes")]
        [ProducesResponseType(typeof(System.Collections.Generic.List<GalacticNode>), StatusCodes.Status200OK)]
        public async Task<IActionResult> GetNodes()
        {
            GalacticMeshManager manager = new GalacticMeshManager(AvatarId);
            return Reply(await manager.GetNodesAsync());
        }

        /// <summary>
        /// Declares a link from the signed-in avatar's node A to node B (latency greater than 0 and at most 60000 ms). The
        /// reverse link is added too when the caller also owns node B.
        /// </summary>
        [HttpPost("links")]
        [ProducesResponseType(typeof(bool), StatusCodes.Status200OK)]
        public async Task<IActionResult> AddLink([FromQuery] Guid nodeAId, [FromQuery] Guid nodeBId, [FromQuery] double latencyMs = 50)
        {
            GalacticMeshManager manager = new GalacticMeshManager(AvatarId);
            return Reply(await manager.AddLinkAsync(nodeAId, nodeBId, latencyMs));
        }

        /// <summary>Records a heartbeat for one of the signed-in avatar's nodes.</summary>
        [HttpPost("nodes/{nodeId}/heartbeat")]
        [ProducesResponseType(typeof(bool), StatusCodes.Status200OK)]
        public async Task<IActionResult> Heartbeat(Guid nodeId)
        {
            GalacticMeshManager manager = new GalacticMeshManager(AvatarId);
            return Reply(await manager.HeartbeatAsync(nodeId));
        }

        /// <summary>Computes the shortest route between two nodes.</summary>
        [HttpGet("route")]
        [ProducesResponseType(typeof(System.Collections.Generic.List<Guid>), StatusCodes.Status200OK)]
        public async Task<IActionResult> ComputeRoute([FromQuery] Guid sourceNodeId, [FromQuery] Guid destinationNodeId)
        {
            GalacticMeshManager manager = new GalacticMeshManager(AvatarId);
            return Reply(await manager.ComputeRouteAsync(sourceNodeId, destinationNodeId));
        }

        /// <summary>Routes and relays a message from one of the signed-in avatar's nodes hop-by-hop to its destination, self-healing around any failed/stale node.</summary>
        [HttpPost("send")]
        [ProducesResponseType(typeof(MeshRouteResult), StatusCodes.Status200OK)]
        public async Task<IActionResult> SendMessage([FromBody] MeshMessage message)
        {
            GalacticMeshManager manager = new GalacticMeshManager(AvatarId);
            return Reply(await manager.SendMessageAsync(message));
        }

        private IActionResult Reply<T>(OASISResult<T> result) =>
            !result.IsError ? Ok(result)
            : result.ErrorCode == GalacticMeshManager.NodeNotFoundCode ? NotFound(result)
            : result.ErrorCode == GalacticMeshManager.NodeForbiddenCode ? StatusCode(StatusCodes.Status403Forbidden, result)
            : BadRequest(result);
    }
}
