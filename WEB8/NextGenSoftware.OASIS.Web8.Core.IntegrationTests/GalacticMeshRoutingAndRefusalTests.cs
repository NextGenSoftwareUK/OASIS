using System.Net;
using System.Net.Sockets;
using System.Text.Json;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using NextGenSoftware.OASIS.API.Core;
using NextGenSoftware.OASIS.API.Core.Enums;
using NextGenSoftware.OASIS.API.Core.Holons;
using NextGenSoftware.OASIS.API.Core.Managers;
using NextGenSoftware.OASIS.API.DNA;
using NextGenSoftware.OASIS.API.Providers.LocalFileOASIS;
using NextGenSoftware.OASIS.Web8.Core.Managers;
using NextGenSoftware.OASIS.Web8.Core.Models;
using NodeType = NextGenSoftware.OASIS.Web8.Core.Enums.NodeType;

namespace NextGenSoftware.OASIS.Web8.Core.IntegrationTests
{
    /// <summary>Failover, hop limits, liveness and refusals of GalacticMeshManager on a real store with loopback HTTP nodes. Signed: Tess (Claude).</summary>
    [TestClass]
    public sealed class GalacticMeshRoutingAndRefusalTests
    {
        private DirectoryInfo _folder;
        private LocalFileOASIS _store;
        private OASISDNA _dna;
        private OASISDNA _previousDna;
        private readonly List<HttpListener> _listeners = new List<HttpListener>();

        [TestInitialize]
        public void Start()
        {
            _folder = Directory.CreateTempSubdirectory("oasis-web8-routing-");
            _dna = new OASISDNA { OASIS = new NextGenSoftware.OASIS.API.DNA.OASIS { StorageProviders = new StorageProviderSettings(), Web8 = new Web8Settings { AllowDevelopmentMeshEndpoints = true } } };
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

        private static string FreeUrl()
        {
            TcpListener probe = new TcpListener(IPAddress.Loopback, 0);
            probe.Start();
            int port = ((IPEndPoint)probe.LocalEndpoint).Port;
            probe.Stop();
            return $"http://127.0.0.1:{port}/";
        }

        private string Listen(int status = 200)
        {
            string url = FreeUrl();
            HttpListener listener = new HttpListener();
            listener.Prefixes.Add(url);
            listener.Start();
            _listeners.Add(listener);

            _ = Task.Run(async () =>
            {
                while (listener.IsListening)
                {
                    HttpListenerContext context;
                    try { context = await listener.GetContextAsync(); }
                    catch (Exception) when (!listener.IsListening) { return; }

                    context.Response.StatusCode = status;
                    context.Response.Close();
                }
            });

            return url;
        }

        private async Task<Guid> RegisterAsync(Guid owner, string url)
        {
            var result = await As(owner).RegisterNodeAsync(new GalacticNode { Name = "node", Type = NodeType.Relay, EndpointUrl = url });
            Assert.IsFalse(result.IsError, result.Message);
            return result.Result.Id;
        }

        private async Task LinkAsync(Guid owner, Guid a, Guid b, double latency) =>
            Assert.IsFalse((await As(owner).AddLinkAsync(a, b, latency)).IsError);

        private async Task<Guid> StoreAsync(Guid owner, string url, DateTime lastSeen)
        {
            Holon holon = new Holon(HolonType.GalacticNode) { Id = Guid.NewGuid(), Name = "stored" };
            holon.MetaData["Name"] = "stored";
            holon.MetaData["Type"] = NodeType.Relay.ToString();
            holon.MetaData["EndpointUrl"] = url;
            holon.MetaData["OwnerAvatarId"] = owner.ToString();
            holon.MetaData["LastSeenUtc"] = lastSeen.ToString("o");
            holon.MetaData["Adjacency"] = JsonSerializer.Serialize(new Dictionary<string, double> { ["not-a-guid"] = 1 });
            var saved = await new HolonManager(_store, _dna).SaveHolonAsync(holon, owner, false);
            Assert.IsFalse(saved.IsError, saved.Message);
            return saved.Result.Id;
        }

        [TestMethod]
        public async Task Send_RoutesRoundANodeThatRefusesTheRelay()
        {
            Guid owner = Guid.NewGuid();
            Guid a = await RegisterAsync(owner, Listen());
            Guid failing = await RegisterAsync(owner, Listen(500));
            Guid c = await RegisterAsync(owner, Listen());
            Guid d = await RegisterAsync(owner, Listen());
            await LinkAsync(owner, a, failing, 1);
            await LinkAsync(owner, failing, d, 1);
            await LinkAsync(owner, a, c, 5);
            await LinkAsync(owner, c, d, 5);
            CollectionAssert.AreEqual(new[] { a, failing, d }, (await As(owner).ComputeRouteAsync(a, d)).Result);
            CollectionAssert.AreEqual(new[] { a, c, d }, (await As(owner).ComputeRouteAsync(a, d, new[] { failing })).Result);

            var sent = await As(owner).SendMessageAsync(new MeshMessage { SourceNodeId = a, DestinationNodeId = d, Payload = "{}" });

            Assert.IsTrue(sent.Result.Delivered, string.Join(" | ", sent.Result.RelayLog));
            CollectionAssert.AreEqual(new[] { c, d }, sent.Result.Path);
            Assert.IsTrue(sent.Result.RelayLog.Any(line => line.Contains("was not accepted")));
        }

        [TestMethod]
        public async Task Send_StopsAtTheHopLimit()
        {
            Guid owner = Guid.NewGuid();
            Guid a = await RegisterAsync(owner, Listen()), b = await RegisterAsync(owner, Listen()), c = await RegisterAsync(owner, Listen());
            await LinkAsync(owner, a, b, 1);
            await LinkAsync(owner, b, c, 1);

            var sent = await As(owner).SendMessageAsync(new MeshMessage { SourceNodeId = a, DestinationNodeId = c, Payload = "{}", Ttl = 1 });

            Assert.IsFalse(sent.Result.Delivered);
            CollectionAssert.AreEqual(new[] { b }, sent.Result.Path);
        }

        [TestMethod]
        public async Task Send_ReportsADeadHopAndAHopWithoutAnEndpoint()
        {
            Guid owner = Guid.NewGuid();
            Guid a = await RegisterAsync(owner, Listen());
            Guid dead = await RegisterAsync(owner, FreeUrl());
            Guid silent = await StoreAsync(owner, "", DateTime.UtcNow);
            await LinkAsync(owner, a, dead, 1);
            await LinkAsync(owner, a, silent, 2);

            var toDead = await As(owner).SendMessageAsync(new MeshMessage { SourceNodeId = a, DestinationNodeId = dead, Payload = "{}" });
            var toSilent = await As(owner).SendMessageAsync(new MeshMessage { SourceNodeId = a, DestinationNodeId = silent, Payload = "{}" });

            Assert.IsFalse(toDead.Result.Delivered);
            Assert.IsFalse(toSilent.Result.Delivered);
            Assert.IsTrue(toSilent.Result.RelayLog.Any(line => line.Contains("no reachable endpoint")), string.Join(" | ", toSilent.Result.RelayLog));
        }

        [TestMethod]
        public async Task StaleNode_IsNotRoutedUntilItsHeartbeat()
        {
            Guid owner = Guid.NewGuid();
            Guid stale = await StoreAsync(owner, Listen(), DateTime.UtcNow.AddHours(-1));
            Guid live = await RegisterAsync(owner, Listen());
            await LinkAsync(owner, live, stale, 1);
            Assert.IsTrue((await As(owner).ComputeRouteAsync(live, stale)).IsError);

            Assert.IsFalse((await As(owner).HeartbeatAsync(stale)).IsError);

            Assert.IsFalse((await As(owner).ComputeRouteAsync(live, stale)).IsError);
        }

        [TestMethod]
        public async Task Route_ReportsThatTheNodesCouldNotBeLoaded()
        {
            Guid owner = Guid.NewGuid();
            Guid a = await RegisterAsync(owner, "http://127.0.0.1:9/"), b = await RegisterAsync(owner, "http://127.0.0.1:9/");
            Guid? previousCaller = OASISRequestContext.CurrentAvatarId;
            ProviderFaultGate.Enable();

            try
            {
                // Takes the real store offline for this caller only, so loading the graph fails.
                OASISRequestContext.CurrentAvatarId = owner;
                ProviderFaultGate.Fault(owner, ProviderType.LocalFileOASIS, TimeSpan.FromMinutes(1));

                var route = await As(owner).ComputeRouteAsync(a, b);

                Assert.IsTrue(route.IsError);
                Assert.AreEqual("The mesh nodes could not be loaded.", route.Message);
            }
            finally
            {
                ProviderFaultGate.Restore(owner, ProviderType.LocalFileOASIS);
                OASISRequestContext.CurrentAvatarId = previousCaller;
            }
        }

        [TestMethod]
        public async Task GetNode_HidesAnotherOwnersEndpointAndRefusesUnknownIds()
        {
            Guid alice = Guid.NewGuid(), bob = Guid.NewGuid();
            Guid node = await RegisterAsync(alice, "http://127.0.0.1:9/");

            Assert.AreEqual("http://127.0.0.1:9/", (await As(alice).GetNodeAsync(node)).Result.EndpointUrl);
            GalacticNode seen = (await As(bob).GetNodeAsync(node)).Result;
            Assert.IsNull(seen.EndpointUrl);
            Assert.AreEqual(Guid.Empty, seen.OwnerAvatarId);

            Holon other = new Holon(HolonType.Holon) { Id = Guid.NewGuid(), Name = "not a node" };
            Guid otherId = (await new HolonManager(_store, _dna).SaveHolonAsync(other, alice, false)).Result.Id;

            foreach (Guid id in new[] { Guid.Empty, Guid.NewGuid(), otherId })
            {
                Assert.AreEqual(GalacticMeshManager.NodeNotFoundCode, (await As(alice).GetNodeAsync(id)).ErrorCode);
                Assert.AreEqual(GalacticMeshManager.NodeNotFoundCode, (await As(alice).HeartbeatAsync(id)).ErrorCode);
                Assert.AreEqual(GalacticMeshManager.NodeNotFoundCode, (await As(alice).AddLinkAsync(node, id, 1)).ErrorCode);
            }
        }

        [TestMethod]
        public async Task BadLinksNamesEndpointsAndMessagesAreRefused()
        {
            Guid owner = Guid.NewGuid();
            Guid a = await RegisterAsync(owner, "http://127.0.0.1:9/"), b = await RegisterAsync(owner, "http://127.0.0.1:9/");

            foreach (double latency in new[] { double.NaN, double.PositiveInfinity, 0, -1, GalacticMeshManager.MaxLinkLatencyMs + 1 })
                Assert.IsTrue((await As(owner).AddLinkAsync(a, b, latency)).IsError, latency.ToString());

            Assert.IsTrue((await As(owner).AddLinkAsync(a, a, 1)).IsError);

            foreach (string name in new[] { null, " ", new string('n', GalacticMeshManager.MaxNameLength + 1) })
                Assert.IsTrue((await As(owner).RegisterNodeAsync(new GalacticNode { Name = name, EndpointUrl = "http://127.0.0.1:9/" })).IsError);

            Assert.IsTrue((await As(owner).RegisterNodeAsync(null)).IsError);

            foreach (string url in new[] { null, "", "relative/path", "ftp://127.0.0.1/", "http://user:pass@127.0.0.1/",
                "http://127.0.0.1/" + new string('x', GalacticMeshManager.MaxEndpointUrlLength) })
                Assert.IsNotNull(await As(owner).ValidateEndpointAsync(url), url);

            Assert.IsNull(await As(owner).ValidateEndpointAsync("http://127.0.0.1:9/"));
            Assert.IsTrue((await As(owner).SendMessageAsync(null)).IsError);
        }
    }
}
