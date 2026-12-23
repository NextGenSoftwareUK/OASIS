using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Text.Json;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using NextGenSoftware.OASIS.API.Core.Enums;
using NextGenSoftware.OASIS.API.Core.Holons;
using NextGenSoftware.OASIS.API.Core.Managers;
using NextGenSoftware.OASIS.API.DNA;
using NextGenSoftware.OASIS.API.Providers.LocalFileOASIS;
using NextGenSoftware.OASIS.Web8.Core.Enums;
using NextGenSoftware.OASIS.Web8.Core.Managers;
using NextGenSoftware.OASIS.Web8.Core.Models;
using NodeType = NextGenSoftware.OASIS.Web8.Core.Enums.NodeType;

namespace NextGenSoftware.OASIS.Web8.Core.IntegrationTests
{
    /// <summary>
    /// GalacticMeshManager on a real LocalFileOASIS store in a temporary folder, relaying to real HTTP listeners on loopback
    /// (allowed only when the DNA allows development endpoints). Covers ownership, the one-sided link model, endpoint checks,
    /// redirects, stored endpoints and nodes stored without an owner.
    /// </summary>
    [TestClass]
    public sealed class GalacticMeshManagerIntegrationTests
    {
        private DirectoryInfo _folder;
        private LocalFileOASIS _store;
        private OASISDNA _dna;
        private OASISDNA _previousDna;
        private readonly List<HttpListener> _listeners = new List<HttpListener>();

        [TestInitialize]
        public void Start()
        {
            _folder = Directory.CreateTempSubdirectory("oasis-web8-mesh-");
            _dna = new OASISDNA { OASIS = new NextGenSoftware.OASIS.API.DNA.OASIS { StorageProviders = new StorageProviderSettings(), Web8 = new Web8Settings() } };
            _previousDna = OASISBootLoader.OASISBootLoader.OASISDNA;
            OASISBootLoader.OASISBootLoader.OASISDNA = _dna;
            _store = new LocalFileOASIS(storageDirectory: _folder.FullName);
            Assert.IsFalse(_store.ActivateProviderAsync().Result.IsError);
            Assert.IsTrue(ProviderManager.Instance.RegisterProvider(_store), "Another test left a LocalFileOASIS provider registered.");
            Assert.IsFalse(ProviderManager.Instance.SetAndActivateCurrentStorageProvider(_store).IsError);
        }

        [TestCleanup]
        public void Stop()
        {
            foreach (HttpListener listener in _listeners)
                listener.Close();

            ProviderManager.Instance.UnRegisterProvider(_store);
            OASISBootLoader.OASISBootLoader.OASISDNA = _previousDna;
            _folder.Delete(true);
        }

        private GalacticMeshManager As(Guid avatarId) => new GalacticMeshManager(_store, avatarId, _dna);

        private static int FreePort()
        {
            TcpListener listener = new TcpListener(IPAddress.Loopback, 0);
            listener.Start();
            int port = ((IPEndPoint)listener.LocalEndpoint).Port;
            listener.Stop();
            return port;
        }

        /// <summary>A loopback HTTP listener answering every request with <paramref name="status"/>; returns its URL and request count.</summary>
        private (string Url, Func<int> Hits, List<string> Bodies) Listen(int status = 200, string location = null)
        {
            string url = $"http://127.0.0.1:{FreePort()}/";
            HttpListener listener = new HttpListener();
            listener.Prefixes.Add(url);
            listener.Start();
            _listeners.Add(listener);
            int hits = 0;
            List<string> bodies = new List<string>();

            _ = Task.Run(async () =>
            {
                while (listener.IsListening)
                {
                    HttpListenerContext context;
                    try { context = await listener.GetContextAsync(); }
                    catch (Exception) when (!listener.IsListening) { return; }

                    Interlocked.Increment(ref hits);
                    string body;
                    using (StreamReader reader = new StreamReader(context.Request.InputStream))
                        body = await reader.ReadToEndAsync();
                    lock (bodies) bodies.Add(body);

                    context.Response.StatusCode = status;
                    if (location != null)
                        context.Response.RedirectLocation = location;
                    context.Response.Close();
                }
            });

            return (url, () => Volatile.Read(ref hits), bodies);
        }

        private async Task<Guid> RegisterAsync(Guid owner, string endpointUrl)
        {
            var result = await As(owner).RegisterNodeAsync(new GalacticNode { Name = "node", Type = NodeType.Relay, EndpointUrl = endpointUrl });
            Assert.IsFalse(result.IsError, result.Message);
            return result.Result.Id;
        }

        /// <summary>Stores a node holon directly, as records written before owners and endpoints were checked may look.</summary>
        private async Task<Guid> StoreLegacyNodeAsync(Guid owner, string endpointUrl, Dictionary<Guid, double> adjacency = null)
        {
            Holon holon = new Holon(HolonType.GalacticNode) { Id = Guid.NewGuid(), Name = "legacy" };
            holon.MetaData["Name"] = "legacy";
            holon.MetaData["Type"] = NodeType.Relay.ToString();
            holon.MetaData["EndpointUrl"] = endpointUrl;
            holon.MetaData["IsSovereign"] = true;
            holon.MetaData["OwnerAvatarId"] = owner.ToString();
            holon.MetaData["RegisteredUtc"] = DateTime.UtcNow.ToString("o");
            holon.MetaData["LastSeenUtc"] = DateTime.UtcNow.ToString("o");
            holon.MetaData["Adjacency"] = JsonSerializer.Serialize((adjacency ?? new Dictionary<Guid, double>()).ToDictionary(kv => kv.Key.ToString(), kv => kv.Value));

            var saved = await new HolonManager(_store, _dna).SaveHolonAsync(holon, owner == Guid.Empty ? Guid.NewGuid() : owner, false);
            Assert.IsFalse(saved.IsError, saved.Message);
            return saved.Result.Id;
        }

        [TestMethod]
        public async Task Relay_ReachesAnOwnNodeOverAnOwnLink_WhenDevelopmentEndpointsAreAllowed()
        {
            _dna.OASIS.Web8.AllowDevelopmentMeshEndpoints = true;
            Guid owner = Guid.NewGuid();
            var destination = Listen();
            Guid source = await RegisterAsync(owner, Listen().Url);
            Guid target = await RegisterAsync(owner, destination.Url);
            Assert.IsFalse((await As(owner).AddLinkAsync(source, target, 5)).IsError);

            var sent = await As(owner).SendMessageAsync(new MeshMessage { SourceNodeId = source, DestinationNodeId = target, Payload = "{\"hello\":1}", Ttl = 4 });

            Assert.IsFalse(sent.IsError, sent.Message);
            Assert.IsTrue(sent.Result.Delivered, string.Join(" | ", sent.Result.RelayLog));
            CollectionAssert.AreEqual(new[] { target }, sent.Result.Path);
            Assert.AreEqual(1, destination.Hits());
            StringAssert.Contains(destination.Bodies.Single(), "hello");
        }

        [TestMethod]
        public async Task Relay_DoesNotFollowRedirects()
        {
            _dna.OASIS.Web8.AllowDevelopmentMeshEndpoints = true;
            Guid owner = Guid.NewGuid();
            var elsewhere = Listen();
            var redirecting = Listen(302, elsewhere.Url);
            Guid source = await RegisterAsync(owner, Listen().Url);
            Guid target = await RegisterAsync(owner, redirecting.Url);
            Assert.IsFalse((await As(owner).AddLinkAsync(source, target, 5)).IsError);

            var sent = await As(owner).SendMessageAsync(new MeshMessage { SourceNodeId = source, DestinationNodeId = target, Payload = "{}", Ttl = 4 });

            Assert.IsFalse(sent.Result.Delivered);
            Assert.AreEqual(1, redirecting.Hits());
            Assert.AreEqual(0, elsewhere.Hits());
            Assert.IsFalse(sent.Result.RelayLog.Any(line => line.Contains("302") || line.Contains("127.0.0.1")), string.Join(" | ", sent.Result.RelayLog));
        }

        [TestMethod]
        public async Task Registration_RefusesLoopbackAndPlainHttp_UnlessDevelopmentEndpointsAreAllowed()
        {
            Guid owner = Guid.NewGuid();

            foreach (string endpoint in new[] { "http://127.0.0.1:9/", "https://127.0.0.1/", "https://192.168.1.10/", "https://[fe80::1]/", "https://169.254.169.254/", "http://1.1.1.1/" })
            {
                var refused = await As(owner).RegisterNodeAsync(new GalacticNode { Name = "n", EndpointUrl = endpoint });
                Assert.IsTrue(refused.IsError, endpoint);
                Assert.AreEqual(GalacticMeshManager.EndpointRefusedCode, refused.ErrorCode, endpoint);
            }

            Assert.IsFalse((await As(owner).RegisterNodeAsync(new GalacticNode { Name = "n", EndpointUrl = "https://1.1.1.1/mesh" })).IsError);

            _dna.OASIS.Web8.AllowDevelopmentMeshEndpoints = true;
            Assert.IsFalse((await As(owner).RegisterNodeAsync(new GalacticNode { Name = "n", EndpointUrl = "http://127.0.0.1:9/" })).IsError);
        }

        [TestMethod]
        public async Task Relay_ChecksAStoredEndpointAgain()
        {
            Guid owner = Guid.NewGuid();
            var stored = Listen();
            Guid source = await RegisterAsync(owner, "https://1.1.1.1/mesh");
            Guid legacy = await StoreLegacyNodeAsync(owner, stored.Url);
            Assert.IsFalse((await As(owner).AddLinkAsync(source, legacy, 5)).IsError);

            var sent = await As(owner).SendMessageAsync(new MeshMessage { SourceNodeId = source, DestinationNodeId = legacy, Payload = "{}", Ttl = 4 });

            Assert.IsFalse(sent.Result.Delivered);
            Assert.AreEqual(0, stored.Hits());
        }

        [TestMethod]
        public async Task LinkToAnotherOwnersNode_IsOneDirectional()
        {
            Guid alice = Guid.NewGuid(), bob = Guid.NewGuid();
            Guid aliceNode = await RegisterAsync(alice, "https://1.1.1.1/a");
            Guid bobNode = await RegisterAsync(bob, "https://1.1.1.1/b");

            Assert.IsFalse((await As(alice).AddLinkAsync(aliceNode, bobNode, 5)).IsError);

            Assert.IsFalse((await As(bob).ComputeRouteAsync(aliceNode, bobNode)).IsError);
            Assert.IsTrue((await As(bob).ComputeRouteAsync(bobNode, aliceNode)).IsError, "Bob's node gained a link Bob did not add.");

            var refused = await As(alice).AddLinkAsync(bobNode, aliceNode, 5);
            Assert.AreEqual(GalacticMeshManager.NodeForbiddenCode, refused.ErrorCode);
        }

        [TestMethod]
        public async Task LinkBetweenOwnNodes_IsAddedBothWays()
        {
            Guid owner = Guid.NewGuid();
            Guid a = await RegisterAsync(owner, "https://1.1.1.1/a");
            Guid b = await RegisterAsync(owner, "https://1.1.1.1/b");

            Assert.IsFalse((await As(owner).AddLinkAsync(a, b, 5)).IsError);

            Assert.IsFalse((await As(owner).ComputeRouteAsync(a, b)).IsError);
            Assert.IsFalse((await As(owner).ComputeRouteAsync(b, a)).IsError);
        }

        [TestMethod]
        public async Task Heartbeat_MarksTheNodeSeen_WithoutSavingIt()
        {
            Guid owner = Guid.NewGuid();
            Guid node = await RegisterAsync(owner, "https://1.1.1.1/beat");
            var manager = new HolonManager(_store, _dna);
            var before = (await manager.LoadHolonAsync(node, false)).Result.MetaData["LastSeenUtc"].ToString();

            await Task.Delay(20);
            Assert.IsFalse((await As(owner).HeartbeatAsync(node)).IsError);

            Assert.AreEqual(before, (await manager.LoadHolonAsync(node, false)).Result.MetaData["LastSeenUtc"].ToString());
            var seen = (await As(owner).GetNodeAsync(node)).Result.LastSeenUtc;
            Assert.IsTrue(seen > DateTime.Parse(before, null, System.Globalization.DateTimeStyles.RoundtripKind));
        }

        [TestMethod]
        public async Task NodeStoredWithoutAnOwner_IsNobodys()
        {
            Guid caller = Guid.NewGuid();
            Guid orphan = await StoreLegacyNodeAsync(Guid.Empty, "https://1.1.1.1/orphan");
            Guid own = await RegisterAsync(caller, "https://1.1.1.1/own");

            Assert.AreEqual(GalacticMeshManager.NodeForbiddenCode, (await As(caller).HeartbeatAsync(orphan)).ErrorCode);
            Assert.AreEqual(GalacticMeshManager.NodeForbiddenCode, (await As(caller).AddLinkAsync(orphan, own, 5)).ErrorCode);
            Assert.AreEqual(GalacticMeshManager.NodeForbiddenCode,
                (await As(caller).SendMessageAsync(new MeshMessage { SourceNodeId = orphan, DestinationNodeId = own, Ttl = 2 })).ErrorCode);
            Assert.AreEqual(GalacticMeshManager.NodeForbiddenCode, (await As(Guid.Empty).HeartbeatAsync(orphan)).ErrorCode);

            GalacticNode listed = (await As(caller).GetNodesAsync()).Result.Single(n => n.Id == orphan);
            Assert.IsNull(listed.EndpointUrl);
            Assert.AreEqual(Guid.Empty, listed.OwnerAvatarId);

            Assert.IsFalse((await As(caller).AddLinkAsync(own, orphan, 5)).IsError, "A node without an owner can still be linked to.");
        }

        [TestMethod]
        public async Task StoredNonPositiveWeights_AreNotRouted()
        {
            Guid owner = Guid.NewGuid();
            Guid target = await RegisterAsync(owner, "https://1.1.1.1/t");
            Guid source = await StoreLegacyNodeAsync(owner, "https://1.1.1.1/s", new Dictionary<Guid, double> { [target] = -100 });

            Assert.IsTrue((await As(owner).ComputeRouteAsync(source, target)).IsError);
        }

        [TestMethod]
        public async Task SignedOutManager_CannotRegister()
        {
            var refused = await As(Guid.Empty).RegisterNodeAsync(new GalacticNode { Name = "n", EndpointUrl = "https://1.1.1.1/x" });
            Assert.IsTrue(refused.IsError);
        }

        [TestMethod]
        public async Task NodesPerAvatar_AreBounded()
        {
            Guid owner = Guid.NewGuid();
            for (int i = 0; i < GalacticMeshManager.MaxNodesPerAvatar; i++)
                await RegisterAsync(owner, "https://1.1.1.1/n" + i);

            Assert.IsTrue((await As(owner).RegisterNodeAsync(new GalacticNode { Name = "one too many", EndpointUrl = "https://1.1.1.1/x" })).IsError);
            Assert.IsFalse((await As(Guid.NewGuid()).RegisterNodeAsync(new GalacticNode { Name = "other owner", EndpointUrl = "https://1.1.1.1/y" })).IsError);
        }

        [TestMethod]
        public async Task MessageTtlAndPayload_AreBounded()
        {
            Guid owner = Guid.NewGuid();
            Guid a = await RegisterAsync(owner, "https://1.1.1.1/a");
            Guid b = await RegisterAsync(owner, "https://1.1.1.1/b");

            Assert.IsTrue((await As(owner).SendMessageAsync(new MeshMessage { SourceNodeId = a, DestinationNodeId = b, Ttl = 0 })).IsError);
            Assert.IsTrue((await As(owner).SendMessageAsync(new MeshMessage { SourceNodeId = a, DestinationNodeId = b, Ttl = GalacticMeshManager.MaxTtl + 1 })).IsError);
            Assert.IsTrue((await As(owner).SendMessageAsync(new MeshMessage
            {
                SourceNodeId = a, DestinationNodeId = b, Ttl = 2, Payload = new string('x', GalacticMeshManager.MaxPayloadLength + 1)
            })).IsError);

            var unrouted = await As(owner).SendMessageAsync(new MeshMessage { SourceNodeId = a, DestinationNodeId = b, Ttl = 2, Payload = "{}" });
            Assert.IsFalse(unrouted.IsError, unrouted.Message);
            Assert.IsFalse(unrouted.Result.Delivered);
        }
    }
}
