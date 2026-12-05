using System;
using System.Collections.Generic;
using System.Linq;
using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using NextGenSoftware.OASIS.API.Core.Enums;

namespace NextGenSoftware.OASIS.API.Providers.ENSOffchainOASIS.UnitTests
{
    /// <summary>
    /// ENSOffchainOASIS against a real HTTP server on loopback that serves web3.bio-shaped responses, so the real
    /// HTTP, status and JSON mapping paths run. Signed: Tess (Claude).
    /// </summary>
    [TestClass]
    public class ENSOffchainOASISTests
    {
        private HttpListener _listener;
        private readonly Dictionary<string, (int Status, string Body)> _routes = new Dictionary<string, (int, string)>();
        private readonly CancellationTokenSource _stop = new CancellationTokenSource();
        private string _baseUrl;

        [TestInitialize]
        public void Start()
        {
            TcpListener probe = new TcpListener(IPAddress.Loopback, 0);
            probe.Start();
            int port = ((IPEndPoint)probe.LocalEndpoint).Port;
            probe.Stop();
            _baseUrl = $"http://127.0.0.1:{port}/";
            _listener = new HttpListener();
            _listener.Prefixes.Add(_baseUrl);
            _listener.Start();
            _ = Task.Run(async () =>
            {
                while (!_stop.IsCancellationRequested)
                {
                    HttpListenerContext c;
                    try { c = await _listener.GetContextAsync(); }
                    catch (Exception) when (_stop.IsCancellationRequested || !_listener.IsListening) { return; }
                    (int status, string body) = _routes.TryGetValue(c.Request.Url.AbsolutePath, out var r) ? r : (404, "{}");
                    byte[] bytes = Encoding.UTF8.GetBytes(body);
                    c.Response.StatusCode = status;
                    await c.Response.OutputStream.WriteAsync(bytes, 0, bytes.Length);
                    c.Response.Close();
                }
            });
            _routes["/ns/ens/vitalik.eth"] = (200, "{\"identity\":\"vitalik.eth\"}");
        }

        [TestCleanup]
        public void Stop()
        {
            _stop.Cancel();
            _listener.Stop();
            _listener.Close();
        }

        private ENSOffchainOASIS Provider() => new ENSOffchainOASIS(new Uri(_baseUrl));

        [TestMethod]
        public async Task Activate_ProbesTheResolverAndDeactivateSucceeds()
        {
            ENSOffchainOASIS provider = Provider();
            var on = await provider.ActivateProviderAsync();
            Assert.IsFalse(on.IsError, on.Message);
            Assert.IsTrue(on.Result);
            Assert.IsTrue((await provider.DeActivateProviderAsync()).Result);
        }

        [TestMethod]
        public async Task Activate_FailsWhenTheResolverErrors()
        {
            _routes["/ns/ens/vitalik.eth"] = (503, "{}");
            var on = await Provider().ActivateProviderAsync();
            Assert.IsTrue(on.IsError);
            StringAssert.Contains(on.Message, "activation failed");
        }

        [TestMethod]
        public async Task LoadAvatarByProviderKey_MapsTheProfile()
        {
            _routes["/ns/ens/tess.eth"] = (200, "{\"displayName\":\"Tess\",\"address\":\"0xabc\",\"avatar\":\"https://a/i.png\",\"description\":\"d\",\"platform\":\"ens\",\"links\":{\"twitter\":{\"handle\":\"tw\"},\"github\":{\"handle\":\"gh\"}}}");

            var result = await Provider().LoadAvatarByUsernameAsync("tess.eth");

            Assert.IsFalse(result.IsError, result.Message);
            Assert.AreEqual("tess.eth", result.Result.Username);
            Assert.AreEqual("Tess", result.Result.FirstName);
            Assert.AreEqual("tess.eth", result.Result.ProviderUniqueStorageKey[ProviderType.ENSOffchainOASIS]);
            Assert.AreEqual("0xabc", result.Result.MetaData["address"]);
            Assert.AreEqual("tw", result.Result.MetaData["twitter"]);
            Assert.AreEqual("gh", result.Result.MetaData["github"]);
        }

        [TestMethod]
        public async Task LoadAvatar_WithMissingFieldsUsesDefaultsAndNotFoundIsAnError()
        {
            _routes["/ns/ens/bare.eth"] = (200, "{}");
            var bare = await Provider().LoadAvatarByProviderKeyAsync("bare.eth");
            Assert.AreEqual("bare.eth", bare.Result.FirstName);
            Assert.AreEqual("ens", bare.Result.MetaData["platform"]);
            Assert.AreEqual("", bare.Result.MetaData["twitter"]);

            var missing = await Provider().LoadAvatarByProviderKeyAsync("nobody.eth");
            Assert.IsTrue(missing.IsError);
            Assert.IsNull(missing.Result);
        }

        [TestMethod]
        public async Task LoadHolon_MapsTheFirstProfileAndEmptyIsAnError()
        {
            _routes["/profile/0xabc"] = (200, "[{\"displayName\":\"Tess\",\"identity\":\"tess.eth\",\"address\":\"0xabc\",\"platform\":\"farcaster\"},{\"displayName\":\"Other\"}]");
            _routes["/profile/0xnone"] = (200, "[]");

            var holon = await Provider().LoadHolonAsync("0xabc");
            Assert.IsFalse(holon.IsError, holon.Message);
            Assert.AreEqual("Tess", holon.Result.Name);
            Assert.AreEqual("tess.eth", holon.Result.MetaData["identity"]);
            Assert.AreEqual("farcaster", holon.Result.MetaData["platform"]);

            var none = await Provider().LoadHolonAsync("0xnone");
            Assert.IsTrue(none.IsError);
            StringAssert.Contains(none.Message, "No web3 profile");
        }

        [TestMethod]
        public async Task Writes_AreRefusedAsReadOnly()
        {
            ENSOffchainOASIS provider = Provider();
            Assert.IsTrue((await provider.SaveAvatarAsync(null)).IsError);
            Assert.IsTrue((await provider.DeleteAvatarAsync(Guid.NewGuid())).IsError);
            Assert.IsTrue((await provider.DeleteAvatarAsync("x")).IsError);
            Assert.IsTrue((await provider.LoadAvatarAsync(Guid.NewGuid())).IsError);
            var all = await provider.LoadAllAvatarsAsync();
            Assert.IsTrue(all.IsError);
            Assert.AreEqual(0, all.Result.Count());
        }

        [TestMethod]
        public void Constructor_RejectsANullBaseAddressAndDescribesItself()
        {
            Assert.ThrowsException<ArgumentNullException>(() => new ENSOffchainOASIS(null));
            Assert.AreEqual("ENSOffchainOASIS", new ENSOffchainOASIS().ProviderName);
        }
    }
}
