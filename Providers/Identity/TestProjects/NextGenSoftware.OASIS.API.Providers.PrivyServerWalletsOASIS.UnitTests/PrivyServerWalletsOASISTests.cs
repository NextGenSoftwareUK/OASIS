using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using NextGenSoftware.OASIS.API.Core.Enums;
using NextGenSoftware.OASIS.API.Core.Holons;

namespace NextGenSoftware.OASIS.API.Providers.PrivyServerWalletsOASIS.UnitTests
{
    /// <summary>
    /// PrivyServerWalletsOASIS against a real loopback HTTP server shaped like the Privy REST API: checks the auth
    /// headers sent, request bodies, and the user and wallet mapping. Signed: Tess (Claude).
    /// </summary>
    [TestClass]
    public class PrivyServerWalletsOASISTests
    {
        private HttpListener _listener;
        private readonly CancellationTokenSource _stop = new CancellationTokenSource();
        private readonly Dictionary<string, (int Status, string Body)> _routes = new Dictionary<string, (int, string)>();
        private readonly ConcurrentQueue<(string Method, string Path, string Auth, string AppId, string Body)> _requests = new ConcurrentQueue<(string, string, string, string, string)>();
        private Uri _base;

        [TestInitialize]
        public void Start()
        {
            TcpListener probe = new TcpListener(IPAddress.Loopback, 0);
            probe.Start();
            int port = ((IPEndPoint)probe.LocalEndpoint).Port;
            probe.Stop();
            _base = new Uri($"http://127.0.0.1:{port}/api/v1/");
            _listener = new HttpListener();
            _listener.Prefixes.Add($"http://127.0.0.1:{port}/");
            _listener.Start();
            _ = Task.Run(async () =>
            {
                while (!_stop.IsCancellationRequested)
                {
                    HttpListenerContext c;
                    try { c = await _listener.GetContextAsync(); }
                    catch (Exception) when (_stop.IsCancellationRequested || !_listener.IsListening) { return; }
                    string body = new StreamReader(c.Request.InputStream).ReadToEnd();
                    string key = c.Request.HttpMethod + " " + c.Request.Url.PathAndQuery;
                    _requests.Enqueue((c.Request.HttpMethod, c.Request.Url.PathAndQuery, c.Request.Headers["Authorization"], c.Request.Headers["privy-app-id"], body));
                    (int status, string response) = _routes.TryGetValue(key, out var r) ? r : (404, "{}");
                    byte[] bytes = Encoding.UTF8.GetBytes(response);
                    c.Response.StatusCode = status;
                    await c.Response.OutputStream.WriteAsync(bytes, 0, bytes.Length);
                    c.Response.Close();
                }
            });
            _routes["GET /api/v1/apps/wallets?limit=1"] = (200, "{\"data\":[]}");
        }

        [TestCleanup]
        public void Stop()
        {
            _stop.Cancel();
            _listener.Stop();
            _listener.Close();
        }

        private PrivyServerWalletsOASIS Provider() => new PrivyServerWalletsOASIS("app-1", "secret-1", _base);

        [TestMethod]
        public async Task Activate_SendsBasicAuthAndTheAppIdHeader()
        {
            var on = await Provider().ActivateProviderAsync();

            Assert.IsFalse(on.IsError, on.Message);
            Assert.IsTrue(on.Result);
            var request = _requests.Single();
            Assert.AreEqual("Basic " + Convert.ToBase64String(Encoding.ASCII.GetBytes("app-1:secret-1")), request.Auth);
            Assert.AreEqual("app-1", request.AppId);
        }

        [TestMethod]
        public async Task WithoutCredentials_EveryCallFailsBeforeAnyRequest()
        {
            PrivyServerWalletsOASIS provider = new PrivyServerWalletsOASIS(apiBaseAddress: _base);
            Assert.IsTrue((await provider.ActivateProviderAsync()).IsError);
            StringAssert.Contains((await provider.LoadAvatarByProviderKeyAsync("did:privy:1")).Message, "requires appId and appSecret");
            Assert.IsTrue(_requests.IsEmpty);
        }

        [TestMethod]
        public async Task LoadAvatar_MapsAPrivyUser()
        {
            _routes["GET /api/v1/users/did%3Aprivy%3A1"] = (200, "{\"id\":\"did:privy:1\",\"email\":{\"address\":\"t@example.test\"},\"wallet\":{\"address\":\"0xabc\"},\"linked_accounts\":[{\"type\":\"email\"}],\"created_at\":1700000000}");

            var result = await Provider().LoadAvatarByUsernameAsync("did:privy:1");

            Assert.IsFalse(result.IsError, result.Message);
            Assert.AreEqual("did:privy:1", result.Result.Username);
            Assert.AreEqual("t@example.test", result.Result.Email);
            Assert.AreEqual("did:privy:1", result.Result.ProviderUniqueStorageKey[ProviderType.PrivyServerWalletsOASIS]);
            Assert.AreEqual("0xabc", result.Result.MetaData["wallet_address"]);
            Assert.AreEqual("[{\"type\":\"email\"}]", result.Result.MetaData["linked_accounts"]);
        }

        [TestMethod]
        public async Task LoadAllAvatarsAndWallets_MapTheDataArrays()
        {
            _routes["GET /api/v1/users?limit=100"] = (200, "{\"data\":[{\"id\":\"a\"},{\"id\":\"b\"},\"skip\"]}");
            _routes["GET /api/v1/apps/wallets"] = (200, "{\"data\":[{\"id\":\"w1\",\"address\":\"0x1\",\"chain_type\":\"solana\",\"policy_ids\":[\"p\"]},{\"id\":\"w2\"}]}");

            var users = await Provider().LoadAllAvatarsAsync();
            CollectionAssert.AreEqual(new[] { "a", "b" }, users.Result.Select(u => u.Username).ToArray());

            var wallets = (await Provider().LoadAllHolonsAsync()).Result.ToList();
            Assert.AreEqual("0x1", wallets[0].Name);
            Assert.AreEqual("solana", wallets[0].MetaData["chain_type"]);
            Assert.AreEqual("[\"p\"]", wallets[0].MetaData["policy_ids"]);
            Assert.AreEqual("w2", wallets[1].Name);
            Assert.AreEqual("ethereum", wallets[1].MetaData["chain_type"]);
        }

        [TestMethod]
        public async Task SaveHolon_CreatesAWalletThenUpdatesItsPolicies()
        {
            _routes["POST /api/v1/apps/wallets"] = (200, "{\"id\":\"w9\",\"address\":\"0x9\"}");
            _routes["PATCH /api/v1/apps/wallets/w9"] = (200, "{\"id\":\"w9\",\"address\":\"0x9\",\"policy_ids\":[\"p1\"]}");
            Holon holon = new Holon();
            holon.MetaData["chain_type"] = "solana";

            var created = await Provider().SaveHolonAsync(holon);
            Assert.IsFalse(created.IsError, created.Message);
            Assert.AreEqual("w9", holon.ProviderUniqueStorageKey[ProviderType.PrivyServerWalletsOASIS]);
            Assert.AreEqual("0x9", holon.MetaData["address"]);
            Assert.AreNotEqual(Guid.Empty, holon.Id);

            holon.MetaData["policy_ids"] = "[\"p1\"]";
            var updated = await Provider().SaveHolonAsync(holon);
            Assert.IsFalse(updated.IsError, updated.Message);
            Assert.AreEqual("[\"p1\"]", updated.Result.MetaData["policy_ids"]);

            var bodies = _requests.Where(r => r.Method != "GET").Select(r => r.Body).ToArray();
            Assert.AreEqual("{\"chain_type\":\"solana\"}", bodies[0]);
            Assert.AreEqual("{\"policy_ids\":[\"p1\"]}", bodies[1]);
        }

        [TestMethod]
        public async Task HttpErrors_AreReturnedAsErrorsAndGuidLookupsAreUnsupported()
        {
            _routes["GET /api/v1/apps/wallets/missing"] = (404, "{}");
            var missing = await Provider().LoadHolonAsync("missing");
            Assert.IsTrue(missing.IsError);
            StringAssert.Contains(missing.Message, "LoadHolon failed");

            Assert.IsTrue((await Provider().LoadAvatarAsync(Guid.NewGuid())).IsError);
            Assert.IsTrue((await Provider().LoadHolonAsync(Guid.NewGuid())).IsError);
            Assert.IsTrue((await Provider().DeleteHolonAsync(Guid.NewGuid())).IsError);
        }

        [TestMethod]
        public async Task SaveHolons_StopsAtTheFirstFailure()
        {
            _routes["POST /api/v1/apps/wallets"] = (500, "{}");
            var result = await Provider().SaveHolonsAsync(new[] { new Holon(), new Holon() });
            Assert.IsTrue(result.IsError);
            Assert.AreEqual(1, _requests.Count(r => r.Method == "POST"));
        }
    }
}
