using System.Net;
using System.Text.Json.Nodes;
using Google.Protobuf;
using Grpc.Core;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using NextGenSoftware.OASIS.Web8.WebAPI.Grpc;

namespace NextGenSoftware.OASIS.Web8.WebAPI.IntegrationTests
{
    /// <summary>
    /// The WEB8 host over REST, GraphQL and gRPC: anonymous callers are refused, nodes belong to the signed-in caller whatever
    /// avatar id a header or request field names, only an owner changes or sends from a node, links and endpoint URLs are
    /// checked, and other owners' endpoint URLs and owner ids are not listed. No test relays a message: the nodes have no
    /// links, so nothing is sent to an endpoint URL.
    /// </summary>
    [TestClass]
    public sealed class Web8CallerTests
    {
        private const string Mesh = "oasis.web8.MeshService";
        private const string PublicEndpoint = "https://1.1.1.1/mesh";

        private static async Task<Guid> RegisterAsync(Guid owner, string endpointUrl = PublicEndpoint)
        {
            var (status, body) = await TestHost.SendAsync(HttpMethod.Post, "/v1/mesh/nodes", owner,
                new { name = "node-" + Guid.NewGuid().ToString("N").Substring(0, 6), type = "Relay", endpointUrl, isSovereign = true }, avatarIdHeader: owner);
            Assert.AreEqual(HttpStatusCode.OK, status, body?.ToJsonString());
            return Guid.Parse(body["result"]["id"].GetValue<string>());
        }

        private static async Task<JsonNode> ListedNodeAsync(Guid caller, Guid nodeId)
        {
            var (status, body) = await TestHost.SendAsync(HttpMethod.Get, "/v1/mesh/nodes", caller);
            Assert.AreEqual(HttpStatusCode.OK, status, body?.ToJsonString());
            return body["result"].AsArray().Single(n => n["id"].GetValue<string>() == nodeId.ToString());
        }

        [TestMethod]
        public async Task Health_IsPublic()
        {
            var (status, _) = await TestHost.SendAsync(HttpMethod.Get, "/health");
            Assert.AreEqual(HttpStatusCode.OK, status);
        }

        [TestMethod]
        public async Task GraphQL_RefusesAnonymousCallers()
        {
            var (status, body) = await TestHost.GraphQLAsync("query { nodes { id name } }");
            Assert.AreEqual(HttpStatusCode.Unauthorized, status, body?.ToJsonString());
            Assert.IsNull(body?["data"]);
        }

        [TestMethod]
        public async Task Grpc_RefusesAnonymousCallers()
        {
            RpcException refused = await Assert.ThrowsExceptionAsync<RpcException>(() =>
                TestHost.CallGrpcAsync(Mesh, "GetNodes", TestHost.WithAvatarIdField(Guid.NewGuid(), new GetNodesRequest()), GetNodesResponse.Parser));
            Assert.AreEqual(StatusCode.Unauthenticated, refused.StatusCode);
        }

        [TestMethod]
        public async Task Rest_RefusesAnonymousCallersThatNameAnAvatar()
        {
            Guid named = Guid.NewGuid();
            var (status, _) = await TestHost.SendAsync(HttpMethod.Post, "/v1/mesh/nodes", json: new { name = "n", type = "Relay", endpointUrl = PublicEndpoint }, avatarIdHeader: named);
            Assert.AreEqual(HttpStatusCode.Unauthorized, status);
        }

        [TestMethod]
        public async Task Rest_NodeBelongsToTheSignedInCallerNotTheNamedAvatar()
        {
            Guid caller = Guid.NewGuid(), named = Guid.NewGuid();
            var (refused, _) = await TestHost.SendAsync(HttpMethod.Post, "/v1/mesh/nodes", caller,
                new { name = "mine", type = "Relay", endpointUrl = PublicEndpoint }, avatarIdHeader: named);
            Assert.AreEqual(HttpStatusCode.Forbidden, refused);

            var (status, body) = await TestHost.SendAsync(HttpMethod.Post, "/v1/mesh/nodes", caller,
                new { name = "mine", type = "Relay", endpointUrl = PublicEndpoint, ownerAvatarId = named }, avatarIdHeader: caller);

            Assert.AreEqual(HttpStatusCode.OK, status, body?.ToJsonString());
            Assert.AreEqual(caller.ToString(), body["result"]["ownerAvatarId"].GetValue<string>());
        }

        [TestMethod]
        public async Task Rest_OtherOwnersNodesAreListedWithoutEndpointAndOwner()
        {
            Guid owner = Guid.NewGuid(), other = Guid.NewGuid();
            Guid nodeId = await RegisterAsync(owner);

            JsonNode seenByOther = await ListedNodeAsync(other, nodeId);
            Assert.IsNull(seenByOther["endpointUrl"]?.GetValue<string>());
            Assert.AreEqual(Guid.Empty.ToString(), seenByOther["ownerAvatarId"].GetValue<string>());

            JsonNode seenByOwner = await ListedNodeAsync(owner, nodeId);
            Assert.AreEqual(PublicEndpoint, seenByOwner["endpointUrl"].GetValue<string>());
            Assert.AreEqual(owner.ToString(), seenByOwner["ownerAvatarId"].GetValue<string>());
        }

        [TestMethod]
        public async Task Rest_LinkFromAnotherOwnersNodeIsRefused()
        {
            Guid owner = Guid.NewGuid(), other = Guid.NewGuid();
            Guid ownerNode = await RegisterAsync(owner);
            Guid otherNode = await RegisterAsync(other);

            var (status, _) = await TestHost.SendAsync(HttpMethod.Post, $"/v1/mesh/links?nodeAId={ownerNode}&nodeBId={otherNode}&latencyMs=1", other, avatarIdHeader: other);
            Assert.AreEqual(HttpStatusCode.Forbidden, status);
        }

        [TestMethod]
        public async Task Rest_LinkLatencyMustBePositiveAndBounded()
        {
            Guid owner = Guid.NewGuid();
            Guid a = await RegisterAsync(owner);
            Guid b = await RegisterAsync(owner);

            foreach (string latency in new[] { "-5", "0", "60001" })
            {
                var (status, _) = await TestHost.SendAsync(HttpMethod.Post, $"/v1/mesh/links?nodeAId={a}&nodeBId={b}&latencyMs={latency}", owner);
                Assert.AreEqual(HttpStatusCode.BadRequest, status, latency);
            }

            var (accepted, _) = await TestHost.SendAsync(HttpMethod.Post, $"/v1/mesh/links?nodeAId={a}&nodeBId={b}&latencyMs=25", owner);
            Assert.AreEqual(HttpStatusCode.OK, accepted);
        }

        [TestMethod]
        public async Task Rest_EndpointsOnPrivateOrPlainHttpAddressesAreRefused()
        {
            Guid owner = Guid.NewGuid();

            foreach (string endpoint in new[] { "http://1.1.1.1/mesh", "https://127.0.0.1/mesh", "https://10.0.0.5/mesh", "https://169.254.169.254/latest", "https://[::1]/mesh", "https://user:pw@1.1.1.1/mesh", "not a url" })
            {
                var (status, body) = await TestHost.SendAsync(HttpMethod.Post, "/v1/mesh/nodes", owner, new { name = "n", type = "Relay", endpointUrl = endpoint });
                Assert.AreEqual(HttpStatusCode.BadRequest, status, endpoint + " " + body?.ToJsonString());
            }
        }

        [TestMethod]
        public async Task Rest_HeartbeatForAnotherOwnersNodeIsRefused()
        {
            Guid owner = Guid.NewGuid(), other = Guid.NewGuid();
            Guid nodeId = await RegisterAsync(owner);

            var (status, _) = await TestHost.SendAsync(HttpMethod.Post, $"/v1/mesh/nodes/{nodeId}/heartbeat", other, avatarIdHeader: other);
            Assert.AreEqual(HttpStatusCode.Forbidden, status);

            var (ownStatus, _) = await TestHost.SendAsync(HttpMethod.Post, $"/v1/mesh/nodes/{nodeId}/heartbeat", owner);
            Assert.AreEqual(HttpStatusCode.OK, ownStatus);
        }

        [TestMethod]
        public async Task Rest_SendingFromAnotherOwnersNodeIsRefused()
        {
            Guid owner = Guid.NewGuid(), other = Guid.NewGuid();
            Guid source = await RegisterAsync(owner);
            Guid destination = await RegisterAsync(owner);

            var (status, _) = await TestHost.SendAsync(HttpMethod.Post, "/v1/mesh/send", other,
                new { id = Guid.NewGuid(), sourceNodeId = source, destinationNodeId = destination, payload = "{}", ttl = 4 }, avatarIdHeader: other);
            Assert.AreEqual(HttpStatusCode.Forbidden, status);
        }

        [TestMethod]
        public async Task Grpc_NodeBelongsToTheSignedInCallerNotTheAvatarIdField()
        {
            Guid caller = Guid.NewGuid(), named = Guid.NewGuid();

            RegisterNodeResponse registered = await TestHost.CallGrpcAsync(Mesh, "RegisterNode",
                TestHost.WithAvatarIdField(named, new RegisterNodeRequest { Node = new GalacticNodeProto { Name = "grpc", Type = "Relay", EndpointUrl = PublicEndpoint, IsSovereign = true } }),
                RegisterNodeResponse.Parser, caller);
            Assert.IsFalse(registered.IsError, registered.Message);
            Guid nodeId = Guid.Parse(registered.Node.Id);

            Assert.AreEqual(caller.ToString(), (await ListedNodeAsync(caller, nodeId))["ownerAvatarId"].GetValue<string>());

            GetNodesResponse seenByNamed = await TestHost.CallGrpcAsync(Mesh, "GetNodes",
                TestHost.WithAvatarIdField(caller, new GetNodesRequest()), GetNodesResponse.Parser, named);
            Assert.AreEqual(string.Empty, seenByNamed.Nodes.Single(n => n.Id == registered.Node.Id).EndpointUrl);
        }

        [TestMethod]
        public async Task Grpc_InvalidIdGetsAFixedMessage()
        {
            HeartbeatResponse reply = await TestHost.CallGrpcAsync(Mesh, "Heartbeat", new HeartbeatRequest { NodeId = "not-an-id" }.ToByteArray(), HeartbeatResponse.Parser, Guid.NewGuid());
            Assert.IsTrue(reply.IsError);
            Assert.AreEqual("The request is not valid.", reply.Message);
        }

        [TestMethod]
        public async Task GraphQL_NodeBelongsToTheSignedInCaller()
        {
            Guid caller = Guid.NewGuid(), named = Guid.NewGuid();
            string node = $"{{ id: \"{Guid.Empty}\", ownerAvatarId: \"{named}\", name: \"gql\", type: RELAY, endpointUrl: \"{PublicEndpoint}\", isSovereign: true, registeredUtc: \"2026-01-01T00:00:00Z\", lastSeenUtc: \"2026-01-01T00:00:00Z\" }}";

            var (status, body) = await TestHost.GraphQLAsync($"mutation {{ registerNode(node: {node}) {{ id name }} }}", caller);
            Assert.AreEqual(HttpStatusCode.OK, status, body?.ToJsonString());
            Assert.IsNull(body["errors"], body.ToJsonString());
            Guid nodeId = Guid.Parse(body["data"]["registerNode"]["id"].GetValue<string>());

            JsonNode listed = await ListedNodeAsync(caller, nodeId);
            Assert.AreEqual(caller.ToString(), listed["ownerAvatarId"].GetValue<string>());
        }
    }
}
