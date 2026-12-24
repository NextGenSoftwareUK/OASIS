using System.Net;
using System.Text;
using System.Text.Json.Nodes;
using Google.Protobuf;
using Grpc.Core;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using NextGenSoftware.OASIS.Web9.WebAPI.Grpc;

namespace NextGenSoftware.OASIS.Web9.WebAPI.IntegrationTests
{
    /// <summary>
    /// The WEB9 host over REST, GraphQL and gRPC: anonymous callers are refused on every transport, and the unified status a
    /// signed-in caller gets names no layer URL and no probe error detail. Every layer URL points at a closed local port.
    /// </summary>
    [TestClass]
    public sealed class Web9CallerTests
    {
        private const string Singularity = "oasis.web9.SingularityService";

        [TestMethod]
        public async Task Health_IsPublic()
        {
            var (status, _) = await TestHost.SendAsync(HttpMethod.Get, "/health");
            Assert.AreEqual(HttpStatusCode.OK, status);
        }

        [TestMethod]
        public async Task Rest_RefusesAnonymousCallers()
        {
            var (status, _) = await TestHost.SendAsync(HttpMethod.Get, "/v1/singularity/status");
            Assert.AreEqual(HttpStatusCode.Unauthorized, status);
        }

        [TestMethod]
        public async Task GraphQL_RefusesAnonymousCallers()
        {
            var (status, body) = await TestHost.GraphQLAsync("query { unifiedStatus { totalLayerCount } }");
            Assert.AreEqual(HttpStatusCode.Unauthorized, status, body?.ToJsonString());
            Assert.IsNull(body?["data"]);
        }

        [TestMethod]
        public async Task Grpc_RefusesAnonymousCallers()
        {
            RpcException refused = await Assert.ThrowsExceptionAsync<RpcException>(() =>
                TestHost.CallGrpcAsync(Singularity, "GetUnifiedStatus", new GetUnifiedStatusRequest().ToByteArray(), GetUnifiedStatusResponse.Parser));
            Assert.AreEqual(StatusCode.Unauthenticated, refused.StatusCode);
        }

        [TestMethod]
        public async Task Rest_StatusNamesNoLayerUrlOrProbeError()
        {
            var (status, body) = await TestHost.SendAsync(HttpMethod.Get, "/v1/singularity/status", Guid.NewGuid());

            Assert.AreEqual(HttpStatusCode.OK, status);
            string json = body.ToJsonString();
            StringAssert.DoesNotMatch(json, new System.Text.RegularExpressions.Regex("127\\.0\\.0\\.1|baseUrl", System.Text.RegularExpressions.RegexOptions.IgnoreCase));
            JsonArray layers = body["layers"].AsArray();
            Assert.AreEqual(5, layers.Count);
            Assert.IsTrue(layers.All(l => l["error"].GetValue<string>() == "Not reachable."), json);
        }

        [TestMethod]
        public async Task GraphQL_StatusNamesNoLayerUrlOrProbeError()
        {
            var (status, body) = await TestHost.GraphQLAsync("query { unifiedStatus { layers { layerName baseUrl error } } }", Guid.NewGuid());

            Assert.AreEqual(HttpStatusCode.OK, status, body?.ToJsonString());
            JsonArray layers = body["data"]["unifiedStatus"]["layers"].AsArray();
            Assert.AreEqual(5, layers.Count);
            Assert.IsTrue(layers.All(l => l["baseUrl"] == null && l["error"].GetValue<string>() == "Not reachable."), body.ToJsonString());
        }

        [TestMethod]
        public async Task Grpc_StatusNamesNoLayerUrlOrProbeError()
        {
            GetUnifiedStatusResponse reply = await TestHost.CallGrpcAsync(Singularity, "GetUnifiedStatus", new GetUnifiedStatusRequest().ToByteArray(),
                GetUnifiedStatusResponse.Parser, Guid.NewGuid());

            Assert.IsFalse(reply.IsError, reply.Message);
            Assert.AreEqual(5, reply.Report.Layers.Count);
            Assert.IsTrue(reply.Report.Layers.All(l => l.Error == "Not reachable."));
            // Unknown fields are kept when parsed, so a URL sent in any field would still be in these bytes.
            StringAssert.DoesNotMatch(Encoding.UTF8.GetString(reply.ToByteArray()), new System.Text.RegularExpressions.Regex("127\\.0\\.0\\.1"));
        }
    }
}
