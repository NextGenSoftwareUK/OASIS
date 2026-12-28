using System;
using System.Collections.Generic;
using System.Linq;
using System.Net.Http;
using System.Text;
using System.Text.Json;
using System.Threading.Tasks;
using NextGenSoftware.OASIS.API.Core.Enums;
using NextGenSoftware.OASIS.API.Core.Holons;
using NextGenSoftware.OASIS.API.Core.Interfaces;
using NextGenSoftware.OASIS.API.Core.Objects.NativeData;
using NextGenSoftware.OASIS.API.DNA;
using NextGenSoftware.OASIS.API.ONODE.Core.Managers;
using NextGenSoftware.OASIS.Common;
using NextGenSoftware.OASIS.Web8.Core.Enums;
using NextGenSoftware.OASIS.Web8.Core.Models;

namespace NextGenSoftware.OASIS.Web8.Core.Managers
{
    /// <summary>
    /// The fractal holonic mesh network at the heart of WEB8. Nodes register themselves (any externally-reachable
    /// system that can accept a relayed message at an HTTP endpoint), declare weighted links to other nodes, and
    /// the manager computes real shortest-path routes via Dijkstra's algorithm. Routing is self-healing: a node
    /// that hasn't been seen within the liveness window, or that fails to accept a relay during a send, is
    /// automatically excluded and the route recomputed around it - "no single point of failure" implemented as
    /// real graph algorithms, not narrative.
    /// </summary>
    public class GalacticMeshManager : OASISManager
    {
        /// <summary>The most nodes one avatar may register.</summary>
        public const int MaxNodesPerAvatar = 50;
        /// <summary>The longest node name accepted.</summary>
        public const int MaxNameLength = 100;
        /// <summary>The longest endpoint URL accepted.</summary>
        public const int MaxEndpointUrlLength = 2048;
        /// <summary>The largest link latency a caller may declare, in milliseconds.</summary>
        public const double MaxLinkLatencyMs = 60000;
        /// <summary>The largest hop limit a message may ask for.</summary>
        public const int MaxTtl = 32;
        /// <summary>The longest message payload accepted, in characters.</summary>
        public const int MaxPayloadLength = 65536;

        public const string NodeNotFoundCode = "MESH_NODE_NOT_FOUND";
        public const string NodeForbiddenCode = "MESH_NODE_FORBIDDEN";
        public const string EndpointRefusedCode = "MESH_ENDPOINT_REFUSED";

        /// <summary>How long one relay may take, connection included.</summary>
        public static readonly TimeSpan RelayTimeout = TimeSpan.FromSeconds(10);
        private static readonly TimeSpan RelayConnectTimeout = TimeSpan.FromSeconds(5);

        // One client per policy. Each connection resolves the host and refuses non-public addresses (unless the DNA allows
        // development endpoints), redirects are not followed, and the response body is never read.
        private static readonly Lazy<HttpClient> PublicRelayClient = new Lazy<HttpClient>(() => CreateRelayClient(allowPrivate: false));
        private static readonly Lazy<HttpClient> DevelopmentRelayClient = new Lazy<HttpClient>(() => CreateRelayClient(allowPrivate: true));

        /// <summary>A node not heard from within this window is treated as down for routing purposes.</summary>
        public TimeSpan LivenessWindow { get; set; } = TimeSpan.FromMinutes(5);

        public GalacticMeshManager(Guid avatarId, OASISDNA OASISDNA = null) : base(avatarId, OASISDNA) { }

        public GalacticMeshManager(IOASISStorageProvider OASISStorageProvider, Guid avatarId, OASISDNA OASISDNA = null)
            : base(OASISStorageProvider, avatarId, OASISDNA) { }

        /// <summary>True when the DNA lets nodes use http and private addresses (development machines only).</summary>
        public bool AllowDevelopmentEndpoints => OASISDNA?.OASIS?.Web8?.AllowDevelopmentMeshEndpoints == true;

        private static HttpClient CreateRelayClient(bool allowPrivate) =>
            new HttpClient(NativeConnectionGuard.CreateGuardedHttpHandler(allowPrivate, RelayConnectTimeout))
            {
                Timeout = RelayTimeout,
                MaxResponseContentBufferSize = 64 * 1024
            };

        /// <summary>Returns a node. Another owner's node comes without its endpoint URL and owner id.</summary>
        public async Task<OASISResult<GalacticNode>> GetNodeAsync(Guid nodeId)
        {
            OASISResult<GalacticNode> result = new OASISResult<GalacticNode>();
            var stored = await LoadNodeHolonAsync(nodeId);

            if (stored.IsError)
            {
                CopyError(stored, result);
                return result;
            }

            result.Result = ProjectForCaller(ReadNodeFromMetaData(stored.Result).node);
            return result;
        }

        /// <summary>
        /// Registers a node owned by this manager's avatar (the signed-in caller). The endpoint URL must be https and its host
        /// must resolve only to public addresses, unless the DNA allows development endpoints.
        /// </summary>
        public async Task<OASISResult<GalacticNode>> RegisterNodeAsync(GalacticNode node)
        {
            OASISResult<GalacticNode> result = new OASISResult<GalacticNode>();

            if (AvatarId == Guid.Empty)
            {
                OASISErrorHandling.HandleError(ref result, "A signed-in avatar is required to register a mesh node.");
                return result;
            }

            if (node == null || string.IsNullOrWhiteSpace(node.Name) || node.Name.Trim().Length > MaxNameLength)
            {
                OASISErrorHandling.HandleError(ref result, $"A node name of 1 to {MaxNameLength} characters is required.");
                return result;
            }

            string endpointRefusal = await ValidateEndpointAsync(node.EndpointUrl);
            if (endpointRefusal != null)
            {
                OASISErrorHandling.HandleError(ref result, endpointRefusal);
                result.ErrorCode = EndpointRefusedCode;
                return result;
            }

            OASISResult<IEnumerable<IHolon>> existing = await Data.LoadAllHolonsAsync(HolonType.GalacticNode, systemRead: true);
            if (existing.IsError)
            {
                OASISErrorHandling.HandleError($"WEB8 node count lookup failed: {existing.Message}");
                OASISErrorHandling.HandleError(ref result, "The mesh node could not be registered.");
                return result;
            }

            if ((existing.Result ?? Enumerable.Empty<IHolon>()).Count(h => ReadNodeFromMetaData(h).node.OwnerAvatarId == AvatarId) >= MaxNodesPerAvatar)
            {
                OASISErrorHandling.HandleError(ref result, $"An avatar may register at most {MaxNodesPerAvatar} mesh nodes.");
                return result;
            }

            GalacticNode stored = new GalacticNode
            {
                Name = node.Name.Trim(),
                Type = node.Type,
                EndpointUrl = node.EndpointUrl.Trim(),
                IsSovereign = node.IsSovereign,
                OwnerAvatarId = AvatarId,
                RegisteredUtc = DateTime.UtcNow,
                LastSeenUtc = DateTime.UtcNow
            };

            Holon holon = new Holon(HolonType.GalacticNode) { Name = stored.Name, Description = $"WEB8 mesh node ({stored.Type})." };
            WriteNodeToMetaData(holon, stored, new Dictionary<Guid, double>());

            OASISResult<IHolon> saveResult = await Data.SaveHolonAsync(holon, AvatarId, false);

            if (saveResult.IsError || saveResult.Result == null)
            {
                OASISErrorHandling.HandleError($"WEB8 node save failed: {saveResult.Message}");
                OASISErrorHandling.HandleError(ref result, "The mesh node could not be registered.");
                return result;
            }

            stored.Id = saveResult.Result.Id;
            result.Result = stored;
            return result;
        }

        /// <summary>Lists every node. The caller's own nodes come in full; other owners' nodes come without endpoint URL and owner id.</summary>
        public async Task<OASISResult<List<GalacticNode>>> GetNodesAsync()
        {
            OASISResult<List<GalacticNode>> result = new OASISResult<List<GalacticNode>>();
            OASISResult<IEnumerable<IHolon>> loadResult = await Data.LoadAllHolonsAsync(HolonType.GalacticNode, systemRead: true);

            if (loadResult.IsError)
            {
                OASISErrorHandling.HandleError($"WEB8 node listing failed: {loadResult.Message}");
                OASISErrorHandling.HandleError(ref result, "The mesh nodes could not be loaded.");
                return result;
            }

            result.Result = (loadResult.Result ?? Enumerable.Empty<IHolon>()).Select(h => ProjectForCaller(ReadNodeFromMetaData(h).node)).ToList();
            return result;
        }

        /// <summary>
        /// Declares a weighted link from the caller's node A to node B - an edge in the mesh graph. Each owner declares the links
        /// of their own nodes: node B's record is changed (the reverse edge B to A) only when the caller owns B as well, so a
        /// link to another owner's node is one-directional until that owner adds the reverse link. Latency must be finite,
        /// greater than 0 and at most <see cref="MaxLinkLatencyMs"/>.
        /// </summary>
        public async Task<OASISResult<bool>> AddLinkAsync(Guid nodeAId, Guid nodeBId, double latencyMs)
        {
            OASISResult<bool> result = new OASISResult<bool>();

            if (double.IsNaN(latencyMs) || double.IsInfinity(latencyMs) || latencyMs <= 0 || latencyMs > MaxLinkLatencyMs)
            {
                OASISErrorHandling.HandleError(ref result, $"latencyMs must be greater than 0 and at most {MaxLinkLatencyMs}.");
                return result;
            }

            if (nodeAId == nodeBId)
            {
                OASISErrorHandling.HandleError(ref result, "A node cannot be linked to itself.");
                return result;
            }

            var nodeA = await LoadOwnedNodeHolonAsync(nodeAId);
            if (nodeA.IsError)
            {
                CopyError(nodeA, result);
                return result;
            }

            var nodeB = await LoadNodeHolonAsync(nodeBId);
            if (nodeB.IsError)
            {
                CopyError(nodeB, result);
                return result;
            }

            if (!await SaveAdjacencyAsync(nodeA.Result, nodeBId, latencyMs))
            {
                OASISErrorHandling.HandleError(ref result, "The mesh link could not be saved.");
                return result;
            }

            (GalacticNode b, _) = ReadNodeFromMetaData(nodeB.Result);
            if (b.OwnerAvatarId == AvatarId && !await SaveAdjacencyAsync(nodeB.Result, nodeAId, latencyMs))
            {
                OASISErrorHandling.HandleError(ref result, "The mesh link could not be saved.");
                return result;
            }

            result.Result = true;
            return result;
        }

        /// <summary>Records a heartbeat for one of the caller's nodes - keeps it inside the liveness window so routing continues to consider it healthy.</summary>
        public async Task<OASISResult<bool>> HeartbeatAsync(Guid nodeId)
        {
            OASISResult<bool> result = new OASISResult<bool>();
            var owned = await LoadOwnedNodeHolonAsync(nodeId);

            if (owned.IsError)
            {
                CopyError(owned, result);
                return result;
            }

            (GalacticNode node, Dictionary<Guid, double> adjacency) = ReadNodeFromMetaData(owned.Result);
            node.LastSeenUtc = DateTime.UtcNow;
            WriteNodeToMetaData(owned.Result, node, adjacency);

            OASISResult<IHolon> saveResult = await Data.SaveHolonAsync(owned.Result, AvatarId, false);

            if (saveResult.IsError)
            {
                OASISErrorHandling.HandleError($"WEB8 heartbeat save failed: {saveResult.Message}");
                OASISErrorHandling.HandleError(ref result, "The heartbeat could not be saved.");
                return result;
            }

            result.Result = true;
            return result;
        }

        /// <summary>
        /// Computes the shortest (lowest cumulative latency) path between two nodes via Dijkstra's algorithm,
        /// excluding any node outside the liveness window or explicitly passed in excludeNodeIds (self-healing).
        /// </summary>
        public async Task<OASISResult<List<Guid>>> ComputeRouteAsync(Guid sourceNodeId, Guid destinationNodeId, IEnumerable<Guid> excludeNodeIds = null)
        {
            var built = await BuildGraphAsync();

            if (built.IsError)
            {
                OASISResult<List<Guid>> failed = new OASISResult<List<Guid>>();
                CopyError(built, failed);
                return failed;
            }

            return ComputeRoute(built.Result.Nodes, built.Result.Graph, sourceNodeId, destinationNodeId, excludeNodeIds);
        }

        private OASISResult<List<Guid>> ComputeRoute(Dictionary<Guid, GalacticNode> nodes, Dictionary<Guid, Dictionary<Guid, double>> graph,
            Guid sourceNodeId, Guid destinationNodeId, IEnumerable<Guid> excludeNodeIds)
        {
            OASISResult<List<Guid>> result = new OASISResult<List<Guid>>();
            HashSet<Guid> excluded = new HashSet<Guid>(excludeNodeIds ?? Enumerable.Empty<Guid>());
            DateTime livenessCutoff = DateTime.UtcNow - LivenessWindow;

            HashSet<Guid> healthyNodeIds = nodes.Values
                .Where(n => n.LastSeenUtc >= livenessCutoff && !excluded.Contains(n.Id))
                .Select(n => n.Id)
                .ToHashSet();

            if (!healthyNodeIds.Contains(sourceNodeId) || !healthyNodeIds.Contains(destinationNodeId))
            {
                OASISErrorHandling.HandleError(ref result, "Source or destination node is unhealthy/excluded/not registered.");
                return result;
            }

            List<Guid> path = Dijkstra(graph, healthyNodeIds, sourceNodeId, destinationNodeId);

            if (path == null)
            {
                OASISErrorHandling.HandleError(ref result, $"No route found from {sourceNodeId} to {destinationNodeId} across the currently healthy mesh.");
                return result;
            }

            result.Result = path;
            return result;
        }

        /// <summary>
        /// Routes and relays a message from one of the caller's nodes hop-by-hop to its destination via real HTTP forwarding.
        /// If a hop fails to accept the relay, that node is excluded and the route is recomputed from the last successful hop -
        /// self-healing failover in action, not merely described. The relay log never carries a target's status code or error text.
        /// </summary>
        public async Task<OASISResult<MeshRouteResult>> SendMessageAsync(MeshMessage message)
        {
            OASISResult<MeshRouteResult> result = new OASISResult<MeshRouteResult>();

            if (message == null)
            {
                OASISErrorHandling.HandleError(ref result, "A message is required.");
                return result;
            }

            if (message.Ttl < 1 || message.Ttl > MaxTtl)
            {
                OASISErrorHandling.HandleError(ref result, $"ttl must be between 1 and {MaxTtl}.");
                return result;
            }

            if (message.Payload != null && message.Payload.Length > MaxPayloadLength)
            {
                OASISErrorHandling.HandleError(ref result, $"The payload may be at most {MaxPayloadLength} characters.");
                return result;
            }

            var source = await LoadOwnedNodeHolonAsync(message.SourceNodeId);
            if (source.IsError)
            {
                CopyError(source, result);
                return result;
            }

            MeshRouteResult routeResult = new MeshRouteResult { MessageId = message.Id };
            HashSet<Guid> excluded = new HashSet<Guid>();
            Guid currentHop = message.SourceNodeId;
            int hopsTaken = 0;

            var built = await BuildGraphAsync();

            if (built.IsError)
            {
                CopyError(built, result);
                return result;
            }

            (Dictionary<Guid, GalacticNode> nodes, Dictionary<Guid, Dictionary<Guid, double>> graph) = built.Result;

            while (currentHop != message.DestinationNodeId && hopsTaken < message.Ttl)
            {
                OASISResult<List<Guid>> routeFromHere = ComputeRoute(nodes, graph, currentHop, message.DestinationNodeId, excluded);

                if (routeFromHere.IsError || routeFromHere.Result == null || routeFromHere.Result.Count < 2)
                {
                    routeResult.RelayLog.Add($"No route available from node {currentHop} to {message.DestinationNodeId} - mesh may be partitioned.");
                    break;
                }

                Guid nextHop = routeFromHere.Result[1];

                if (!nodes.TryGetValue(nextHop, out GalacticNode nextNode) || string.IsNullOrEmpty(nextNode.EndpointUrl))
                {
                    excluded.Add(nextHop);
                    routeResult.RelayLog.Add($"Hop {nextHop} has no reachable endpoint - excluding and recomputing route.");
                    continue;
                }

                (bool relayed, double latencyMs) = await TryRelayAsync(nextNode, message);

                if (!relayed)
                {
                    excluded.Add(nextHop);
                    routeResult.RelayLog.Add($"Relay to node '{nextNode.Name}' ({nextHop}) was not accepted. Excluding and recomputing route (self-healing).");
                    continue;
                }

                routeResult.Path.Add(nextHop);
                routeResult.TotalLatencyMs += latencyMs;
                routeResult.RelayLog.Add($"Relayed to node '{nextNode.Name}' ({nextHop}) in {latencyMs:F1}ms.");
                currentHop = nextHop;
                hopsTaken++;
            }

            routeResult.Delivered = currentHop == message.DestinationNodeId;
            result.Result = routeResult;
            return result;
        }

        /// <summary>
        /// Checks an endpoint URL before it is stored: absolute, https (http only when development endpoints are allowed), no
        /// user information, and a host whose every address is public. Returns null when it is acceptable, otherwise why not.
        /// </summary>
        public async Task<string> ValidateEndpointAsync(string endpointUrl)
        {
            string refusal = CheckEndpointShape(endpointUrl, out Uri uri);
            if (refusal != null)
                return refusal;

            try
            {
                await NativeConnectionGuard.ResolvePublicAsync(uri.IdnHost, AllowDevelopmentEndpoints);
                return null;
            }
            catch (NativeConnectionRefusedException ex)
            {
                OASISErrorHandling.HandleError($"WEB8 endpoint refused at registration: {ex.Message}");
                return "The endpoint URL must use a host that resolves only to public addresses.";
            }
        }

        private string CheckEndpointShape(string endpointUrl, out Uri uri)
        {
            uri = null;

            if (string.IsNullOrWhiteSpace(endpointUrl) || endpointUrl.Trim().Length > MaxEndpointUrlLength
                || !Uri.TryCreate(endpointUrl.Trim(), UriKind.Absolute, out uri))
                return $"An absolute endpoint URL of at most {MaxEndpointUrlLength} characters is required.";

            bool https = uri.Scheme == Uri.UriSchemeHttps;
            bool http = uri.Scheme == Uri.UriSchemeHttp;

            if (!https && !(http && AllowDevelopmentEndpoints))
                return "The endpoint URL must use https.";

            if (!string.IsNullOrEmpty(uri.UserInfo))
                return "The endpoint URL must not contain user information.";

            return null;
        }

        private async Task<(bool relayed, double latencyMs)> TryRelayAsync(GalacticNode node, MeshMessage message)
        {
            System.Diagnostics.Stopwatch sw = System.Diagnostics.Stopwatch.StartNew();

            // Stored URLs are checked again: nodes registered before the check existed may hold anything.
            if (CheckEndpointShape(node.EndpointUrl, out Uri uri) != null)
            {
                OASISErrorHandling.HandleError($"WEB8 relay to node {node.Id} skipped: the stored endpoint URL is not acceptable.");
                return (false, 0);
            }

            try
            {
                HttpClient client = AllowDevelopmentEndpoints ? DevelopmentRelayClient.Value : PublicRelayClient.Value;
                using HttpRequestMessage httpRequest = new HttpRequestMessage(HttpMethod.Post, uri);
                httpRequest.Content = new StringContent(JsonSerializer.Serialize(message), Encoding.UTF8, "application/json");

                using HttpResponseMessage httpResponse = await client.SendAsync(httpRequest, HttpCompletionOption.ResponseHeadersRead);
                sw.Stop();

                if (!httpResponse.IsSuccessStatusCode)
                    OASISErrorHandling.HandleError($"WEB8 relay to node {node.Id} returned HTTP {(int)httpResponse.StatusCode}.");

                return (httpResponse.IsSuccessStatusCode, sw.Elapsed.TotalMilliseconds);
            }
            catch (Exception ex)
            {
                sw.Stop();
                OASISErrorHandling.HandleError($"WEB8 relay to node {node.Id} failed: {NativeConnectionGuard.Explain(ex)}");
                return (false, sw.Elapsed.TotalMilliseconds);
            }
        }

        private async Task<bool> SaveAdjacencyAsync(IHolon holon, Guid neighbourId, double latencyMs)
        {
            (GalacticNode node, Dictionary<Guid, double> adjacency) = ReadNodeFromMetaData(holon);
            adjacency[neighbourId] = latencyMs;
            WriteNodeToMetaData(holon, node, adjacency);

            OASISResult<IHolon> saveResult = await Data.SaveHolonAsync(holon, AvatarId, false);

            if (saveResult.IsError)
                OASISErrorHandling.HandleError($"WEB8 link save failed: {saveResult.Message}");

            return !saveResult.IsError;
        }

        /// <summary>A stored node of this manager's avatar. A node with no owner (stored before owners were checked) is nobody's.</summary>
        private async Task<OASISResult<IHolon>> LoadOwnedNodeHolonAsync(Guid nodeId)
        {
            var stored = await LoadNodeHolonAsync(nodeId);

            if (stored.IsError)
                return stored;

            Guid owner = ReadNodeFromMetaData(stored.Result).node.OwnerAvatarId;

            if (AvatarId == Guid.Empty || owner == Guid.Empty || owner != AvatarId)
            {
                var forbidden = new OASISResult<IHolon>();
                OASISErrorHandling.HandleError(ref forbidden, "Only the node's owner may change it or send from it.");
                forbidden.ErrorCode = NodeForbiddenCode;
                return forbidden;
            }

            return stored;
        }

        private async Task<OASISResult<IHolon>> LoadNodeHolonAsync(Guid nodeId)
        {
            var result = new OASISResult<IHolon>();
            OASISResult<IHolon> loadResult = nodeId == Guid.Empty ? null : await Data.LoadHolonAsync(nodeId, false);

            if (loadResult == null || loadResult.IsError || loadResult.Result == null
                || loadResult.Result.Id != nodeId || loadResult.Result.HolonType != HolonType.GalacticNode)
            {
                OASISErrorHandling.HandleError(ref result, "Node not found.");
                result.ErrorCode = NodeNotFoundCode;
                return result;
            }

            result.Result = loadResult.Result;
            return result;
        }

        private GalacticNode ProjectForCaller(GalacticNode node)
        {
            if (AvatarId == Guid.Empty || node.OwnerAvatarId != AvatarId)
            {
                node.EndpointUrl = null;
                node.OwnerAvatarId = Guid.Empty;
            }

            return node;
        }

        private static void CopyError<TFrom, TTo>(OASISResult<TFrom> from, OASISResult<TTo> to)
        {
            OASISErrorHandling.HandleError(ref to, from.Message);
            to.ErrorCode = from.ErrorCode;
        }

        private async Task<OASISResult<(Dictionary<Guid, GalacticNode> Nodes, Dictionary<Guid, Dictionary<Guid, double>> Graph)>> BuildGraphAsync()
        {
            var result = new OASISResult<(Dictionary<Guid, GalacticNode> Nodes, Dictionary<Guid, Dictionary<Guid, double>> Graph)>();
            OASISResult<IEnumerable<IHolon>> loadResult = await Data.LoadAllHolonsAsync(HolonType.GalacticNode, systemRead: true);

            if (loadResult.IsError)
            {
                OASISErrorHandling.HandleError($"WEB8 mesh graph load failed: {loadResult.Message}");
                OASISErrorHandling.HandleError(ref result, "The mesh nodes could not be loaded.");
                return result;
            }

            Dictionary<Guid, GalacticNode> nodes = new Dictionary<Guid, GalacticNode>();
            Dictionary<Guid, Dictionary<Guid, double>> graph = new Dictionary<Guid, Dictionary<Guid, double>>();

            foreach (IHolon holon in loadResult.Result ?? Enumerable.Empty<IHolon>())
            {
                (GalacticNode node, Dictionary<Guid, double> adjacency) = ReadNodeFromMetaData(holon);
                nodes[node.Id] = node;
                graph[node.Id] = adjacency;
            }

            result.Result = (nodes, graph);
            return result;
        }

        /// <summary>
        /// Standard Dijkstra shortest-path over the supplied weighted adjacency graph, restricted to the given set of healthy
        /// node ids. Edges are directed (each node's own adjacency); an edge whose stored weight is not a positive finite number
        /// is ignored.
        /// </summary>
        private static List<Guid> Dijkstra(Dictionary<Guid, Dictionary<Guid, double>> graph, HashSet<Guid> healthyNodeIds, Guid source, Guid destination)
        {
            Dictionary<Guid, double> distances = new Dictionary<Guid, double> { [source] = 0 };
            Dictionary<Guid, Guid> previous = new Dictionary<Guid, Guid>();
            HashSet<Guid> visited = new HashSet<Guid>();
            PriorityQueue<Guid, double> queue = new PriorityQueue<Guid, double>();
            queue.Enqueue(source, 0);

            while (queue.TryDequeue(out Guid current, out double distance))
            {
                if (!visited.Add(current))
                    continue;

                if (current == destination)
                    break;

                if (!graph.TryGetValue(current, out Dictionary<Guid, double> neighbours))
                    continue;

                foreach (KeyValuePair<Guid, double> edge in neighbours)
                {
                    if (!healthyNodeIds.Contains(edge.Key) || visited.Contains(edge.Key)
                        || double.IsNaN(edge.Value) || double.IsInfinity(edge.Value) || edge.Value <= 0)
                        continue;

                    double candidateDistance = distance + edge.Value;

                    if (candidateDistance < distances.GetValueOrDefault(edge.Key, double.PositiveInfinity))
                    {
                        distances[edge.Key] = candidateDistance;
                        previous[edge.Key] = current;
                        queue.Enqueue(edge.Key, candidateDistance);
                    }
                }
            }

            if (!visited.Contains(destination))
                return null;

            List<Guid> path = new List<Guid> { destination };
            Guid step = destination;

            while (previous.TryGetValue(step, out Guid prev))
            {
                path.Add(prev);
                step = prev;
            }

            path.Reverse();
            return path[0] == source ? path : null;
        }

        private static void WriteNodeToMetaData(IHolon holon, GalacticNode node, Dictionary<Guid, double> adjacency)
        {
            holon.MetaData["Name"] = node.Name;
            holon.MetaData["Type"] = node.Type.ToString();
            holon.MetaData["EndpointUrl"] = node.EndpointUrl;
            holon.MetaData["IsSovereign"] = node.IsSovereign;
            holon.MetaData["OwnerAvatarId"] = node.OwnerAvatarId.ToString();
            holon.MetaData["RegisteredUtc"] = node.RegisteredUtc.ToString("o");
            holon.MetaData["LastSeenUtc"] = node.LastSeenUtc.ToString("o");
            holon.MetaData["Adjacency"] = JsonSerializer.Serialize(adjacency.ToDictionary(kv => kv.Key.ToString(), kv => kv.Value));
        }

        private static (GalacticNode node, Dictionary<Guid, double> adjacency) ReadNodeFromMetaData(IHolon holon)
        {
            GalacticNode node = new GalacticNode
            {
                Id = holon.Id,
                Name = holon.MetaData.TryGetValue("Name", out object n) ? n?.ToString() : holon.Name,
                EndpointUrl = holon.MetaData.TryGetValue("EndpointUrl", out object e) ? e?.ToString() : null,
                IsSovereign = holon.MetaData.TryGetValue("IsSovereign", out object s) && s != null && Convert.ToBoolean(s),
                OwnerAvatarId = holon.MetaData.TryGetValue("OwnerAvatarId", out object o) && Guid.TryParse(o?.ToString(), out Guid oid) ? oid : Guid.Empty,
                RegisteredUtc = holon.MetaData.TryGetValue("RegisteredUtc", out object r) && r != null && DateTime.TryParse(r.ToString(), null, System.Globalization.DateTimeStyles.RoundtripKind, out DateTime rd) ? rd : DateTime.UtcNow,
                LastSeenUtc = holon.MetaData.TryGetValue("LastSeenUtc", out object l) && l != null && DateTime.TryParse(l.ToString(), null, System.Globalization.DateTimeStyles.RoundtripKind, out DateTime ld) ? ld : DateTime.UtcNow
            };

            if (holon.MetaData.TryGetValue("Type", out object t) && Enum.TryParse(t?.ToString(), true, out Enums.NodeType nodeType))
                node.Type = nodeType;

            Dictionary<Guid, double> adjacency = new Dictionary<Guid, double>();

            if (holon.MetaData.TryGetValue("Adjacency", out object adj) && adj != null)
            {
                Dictionary<string, double> raw = JsonSerializer.Deserialize<Dictionary<string, double>>(adj.ToString()) ?? new Dictionary<string, double>();
                foreach (KeyValuePair<string, double> kv in raw)
                    if (Guid.TryParse(kv.Key, out Guid neighbourId))
                        adjacency[neighbourId] = kv.Value;
            }

            return (node, adjacency);
        }
    }
}
