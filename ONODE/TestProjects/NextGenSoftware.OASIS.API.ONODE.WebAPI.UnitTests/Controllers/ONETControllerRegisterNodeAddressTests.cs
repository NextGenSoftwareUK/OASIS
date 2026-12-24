using System;
using System.Net;
using System.Net.Sockets;
using System.Reflection;
using System.Security.Cryptography;
using System.Text.Json;
using System.Threading.Tasks;
using FluentAssertions;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.Extensions.Logging;
using Moq;
using NextGenSoftware.OASIS.API.DNA;
using NextGenSoftware.OASIS.API.ONODE.Core.Managers;
using NextGenSoftware.OASIS.API.ONODE.Core.Network;
using NextGenSoftware.OASIS.API.ONODE.WebAPI.Controllers;
using NextGenSoftware.OASIS.Common;
using Xunit;

namespace NextGenSoftware.OASIS.API.ONODE.WebAPI.UnitTests.Controllers
{
    /// <summary>
    /// POST api/v1/onet/nodes/register with a NodeAddress makes this server connect to that address and enrol the node as
    /// a peer, so the address needs authority (X-ONET-API-Key or a Wizard), must be a public host, and the reply never
    /// says why a connection failed. Each caller address registers a bounded number of nodes.
    /// </summary>
    [Collection(ONETControllerSingletonCollection.Name)]
    public class ONETControllerRegisterNodeAddressTests : IDisposable
    {
        private const string ApiKey = "bootstrap-operator-key";

        private static readonly FieldInfo ManagerTaskField =
            typeof(ONETController).GetField("_onetManagerTask", BindingFlags.Static | BindingFlags.NonPublic)!;

        private static (string NodeId, string PublicKey) NewIdentity()
        {
            using var ecdsa = ECDsa.Create(ECCurve.NamedCurves.nistP256);
            var publicKey = Convert.ToBase64String(ecdsa.ExportSubjectPublicKeyInfo());
            return (ONETSecurity.DeriveNodeId(publicKey)!, publicKey);
        }

        private static ONETController BuildController(FakeOnetManager manager, string? suppliedApiKey, string remoteAddress = "198.51.100.7")
        {
            ManagerTaskField.SetValue(null, Task.FromResult<ONETManager>(manager));
            var httpContext = new DefaultHttpContext();
            httpContext.Connection.RemoteIpAddress = IPAddress.Parse(remoteAddress);
            if (suppliedApiKey != null)
                httpContext.Request.Headers["X-ONET-API-Key"] = suppliedApiKey;
            httpContext.Request.Headers["X-ONET-Timestamp"] = DateTimeOffset.UtcNow.ToUnixTimeSeconds().ToString();
            httpContext.Request.Headers["X-ONET-Signature"] = "signature-checked-by-the-fake";
            return new ONETController(new Mock<ILogger<ONETController>>().Object)
            {
                ControllerContext = new ControllerContext { HttpContext = httpContext }
            };
        }

        private static FakeOnetManager Manager(string configuredApiKey) =>
            new FakeOnetManager(new OASISDNA { OASIS = { ONET = new ONETConfig { ONETApiKey = configuredApiKey, BootstrapServers = new() } } });

        [Theory]
        [InlineData("203.0.113.10:1")]
        [InlineData("203.0.113.10:38470")]
        [InlineData("203.0.113.10:65535")]
        public async Task RegisterNode_AnonymousCallerNamingABootstrapHostOnAnyPort_RegistersNeitherKeyNorAddress(string address)
        {
            var (nodeId, publicKey) = NewIdentity();
            var manager = new FakeOnetManager(new OASISDNA
            {
                OASIS = { ONET = new ONETConfig { ONETApiKey = "", AllowOpenNodeRegistration = false, BootstrapServers = new() { "https://203.0.113.10" } } }
            });

            var result = await BuildController(manager, suppliedApiKey: null).RegisterNode(
                new RegisterNodeRequest { NodeId = nodeId, PublicKey = publicKey, NodeAddress = address });

            result.Should().BeOfType<UnauthorizedObjectResult>();
            manager.Keys.Should().BeEmpty("a bootstrap host name is not authority to register a node or its address");
        }

        [Fact]
        public async Task RegisterNode_WhenTheAddressIsNotProven_TheKeyAndTheSourceAllowanceAreGivenBack()
        {
            var (nodeId, publicKey) = NewIdentity();
            var manager = Manager(ApiKey);

            var result = await BuildController(manager, ApiKey).RegisterNode(
                new RegisterNodeRequest { NodeId = nodeId, PublicKey = publicKey, NodeAddress = "203.0.113.5:38470" });

            result.Should().BeOfType<BadRequestObjectResult>();
            manager.Keys.Should().BeEmpty("a node whose address was not proven leaves no key behind");
        }

        private static string BodyOf(IActionResult result) =>
            JsonSerializer.Serialize(((ObjectResult)result).Value);

        [Fact]
        public async Task RegisterNode_AnonymousCallerWithAddress_IsRefused()
        {
            var (nodeId, publicKey) = NewIdentity();
            var controller = BuildController(Manager(configuredApiKey: ""), suppliedApiKey: null);

            var result = await controller.RegisterNode(new RegisterNodeRequest
            {
                NodeId = nodeId,
                PublicKey = publicKey,
                NodeAddress = "203.0.113.5:38470"
            });

            result.Should().BeOfType<UnauthorizedObjectResult>();
        }

        [Theory]
        [InlineData("10.0.0.5:38470")]
        [InlineData("169.254.169.254:80")]
        [InlineData("192.168.1.20:38470")]
        [InlineData("localhost:38470")]
        [InlineData("metadata.google.internal:80")]
        public async Task RegisterNode_InternalAddress_IsRefusedEvenWithTheApiKey(string address)
        {
            var (nodeId, publicKey) = NewIdentity();
            var controller = BuildController(Manager(ApiKey), ApiKey);

            var result = await controller.RegisterNode(new RegisterNodeRequest { NodeId = nodeId, PublicKey = publicKey, NodeAddress = address });

            result.Should().BeOfType<BadRequestObjectResult>();
            BodyOf(result).Should().Contain("public host");
        }

        [Fact]
        public async Task RegisterNode_LoopbackAddress_IsRefusedBeforeAnyConnection()
        {
            var listener = new TcpListener(IPAddress.Loopback, 0);
            listener.Start();
            try
            {
                var port = ((IPEndPoint)listener.LocalEndpoint).Port;
                var (nodeId, publicKey) = NewIdentity();
                var controller = BuildController(Manager(ApiKey), ApiKey);

                var result = await controller.RegisterNode(new RegisterNodeRequest
                {
                    NodeId = nodeId,
                    PublicKey = publicKey,
                    NodeAddress = $"127.0.0.1:{port}"
                });

                result.Should().BeOfType<BadRequestObjectResult>();
                BodyOf(result).Should().Contain("public host");
                listener.Pending().Should().BeFalse("the server must not open a connection to a refused address");
            }
            finally
            {
                listener.Stop();
            }
        }

        [Fact]
        public async Task RegisterNode_AddressThatDoesNotConnect_ReplyCarriesNoConnectionDetail()
        {
            // The fake has no network stack, so the connection attempt fails inside the manager with an exception message.
            var (nodeId, publicKey) = NewIdentity();
            var controller = BuildController(Manager(ApiKey), ApiKey);

            var result = await controller.RegisterNode(new RegisterNodeRequest
            {
                NodeId = nodeId,
                PublicKey = publicKey,
                NodeAddress = "203.0.113.5:38470"
            });

            result.Should().BeOfType<BadRequestObjectResult>();
            var body = BodyOf(result);
            body.Should().Contain("could not be verified");
            body.Should().NotContain("Object reference");
            body.Should().NotContain("Error connecting");
            body.Should().NotContain("203.0.113.5");
        }

        [Theory]
        [InlineData("10.0.0.5:38470")]
        [InlineData("localhost:38470")]
        [InlineData("[64:ff9b::a00:5]:38470")]
        public async Task ConnectToNode_InternalAddress_IsRefusedBeforeAnyConnection(string address)
        {
            var (nodeId, _) = NewIdentity();
            var controller = BuildController(Manager(ApiKey), ApiKey);

            var result = await controller.ConnectToNode(new ConnectNodeRequest { NodeId = nodeId, NodeAddress = address });

            result.Should().BeOfType<BadRequestObjectResult>();
            BodyOf(result).Should().Contain("public host");
        }

        [Fact]
        public async Task ConnectToNode_WhenTheConnectionFails_ReplyCarriesNoConnectionDetail()
        {
            var (nodeId, _) = NewIdentity();
            var controller = BuildController(Manager(ApiKey), ApiKey);

            var result = await controller.ConnectToNode(new ConnectNodeRequest { NodeId = nodeId, NodeAddress = "203.0.113.5:38470" });

            result.Should().BeOfType<BadRequestObjectResult>();
            var body = BodyOf(result);
            body.Should().NotContain("Error connecting").And.NotContain("Object reference").And.NotContain("203.0.113.5");
        }

        [Fact]
        public async Task RegisterNode_OneCallerAddress_RegistersABoundedNumberOfNodes()
        {
            var manager = Manager(ApiKey);
            // 8 = ONETManager.MaxNodeRegistrationsPerSource.
            for (var i = 0; i < 8; i++)
            {
                var (nodeId, publicKey) = NewIdentity();
                (await BuildController(manager, ApiKey).RegisterNode(new RegisterNodeRequest { NodeId = nodeId, PublicKey = publicKey }))
                    .Should().BeOfType<OkObjectResult>();
            }

            var (extraId, extraKey) = NewIdentity();
            var refused = await BuildController(manager, ApiKey).RegisterNode(new RegisterNodeRequest { NodeId = extraId, PublicKey = extraKey });
            ((ObjectResult)refused).StatusCode.Should().Be(429);

            var (otherId, otherKey) = NewIdentity();
            (await BuildController(manager, ApiKey, remoteAddress: "198.51.100.8").RegisterNode(new RegisterNodeRequest { NodeId = otherId, PublicKey = otherKey }))
                .Should().BeOfType<OkObjectResult>("the limit is per caller address");
        }

        public void Dispose() => ManagerTaskField.SetValue(null, null);

        private sealed class FakeOnetManager : ONETManager
        {
            private readonly OASISDNA _dna;

            public FakeOnetManager(OASISDNA dna) : base(dna) => _dna = dna;

            public override Task<OASISResult<OASISDNA>> GetOASISDNAAsync()
                => Task.FromResult(new OASISResult<OASISDNA> { Result = _dna });

            public System.Collections.Generic.HashSet<string> Keys { get; } = new();

            public override bool HasNodePublicKey(string nodeId) => Keys.Contains(nodeId);

            public override bool RemoveNodePublicKey(string nodeId) => Keys.Remove(nodeId);

            public override bool RegisterNodePublicKey(string nodeId, string publicKey)
            {
                if (ONETSecurity.DeriveNodeId(publicKey) != nodeId) return false;
                Keys.Add(nodeId);
                return true;
            }

            public override Task<bool> VerifyFreshRequestSignatureAsync(string nodeId, string purpose, long unixSeconds, string base64Signature)
                => Task.FromResult(true);
        }
    }
}
