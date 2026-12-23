using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using HotChocolate;
using Microsoft.AspNetCore.Http;
using NextGenSoftware.OASIS.Web8.Core.Managers;
using NextGenSoftware.OASIS.Web8.Core.Models;

namespace NextGenSoftware.OASIS.Web8.WebAPI.GraphQL
{
    /// <summary>Root Query type for WEB8 mesh networking GraphQL queries. Every field acts as the signed-in avatar.</summary>
    public class Query
    {
        /// <summary>Returns all registered nodes. Other owners' nodes come without endpoint URL and owner id.</summary>
        public async Task<List<GalacticNode>> GetNodesAsync([Service] IHttpContextAccessor http)
        {
            var manager = new GalacticMeshManager(Web8GraphQLCaller.AvatarId(http));
            return Web8GraphQLCaller.Unwrap(await manager.GetNodesAsync()) ?? new List<GalacticNode>();
        }

        /// <summary>Computes the shortest-path route between two mesh nodes using Dijkstra with self-healing failover.</summary>
        public async Task<List<Guid>> GetRouteAsync(Guid sourceNodeId, Guid destinationNodeId, [Service] IHttpContextAccessor http)
        {
            var manager = new GalacticMeshManager(Web8GraphQLCaller.AvatarId(http));
            return Web8GraphQLCaller.Unwrap(await manager.ComputeRouteAsync(sourceNodeId, destinationNodeId)) ?? new List<Guid>();
        }

        /// <summary>Returns the current mesh topology - all nodes (other owners' without endpoint URL and owner id).</summary>
        public async Task<MeshTopology> GetMeshTopologyAsync([Service] IHttpContextAccessor http)
        {
            var manager = new GalacticMeshManager(Web8GraphQLCaller.AvatarId(http));
            List<GalacticNode> nodes = Web8GraphQLCaller.Unwrap(await manager.GetNodesAsync()) ?? new List<GalacticNode>();
            return new MeshTopology { Nodes = nodes, NodeCount = nodes.Count };
        }
    }

    /// <summary>Snapshot of mesh topology returned by the GetMeshTopology query.</summary>
    public class MeshTopology
    {
        public List<GalacticNode> Nodes { get; set; } = new List<GalacticNode>();
        public int NodeCount { get; set; }
    }
}
