using System;
using System.Linq;
using System.Net;
using System.Net.Sockets;
using System.Text;
using System.Threading.Tasks;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using NextGenSoftware.OASIS.API.Core.Objects.Search;

namespace NextGenSoftware.OASIS.API.Providers.BlockscoutOASIS.UnitTests
{
    /// <summary>
    /// The explorer reads over real HTTP against recorded Blockscout v2 shapes served on loopback, and the read-only refusals.
    /// The live explorer is covered by BlockscoutPublicAddressNativeTests. Signed: Tess (Claude).
    /// </summary>
    [TestClass]
    public class BlockscoutExplorerReadTests
    {
        private static readonly string Hash = "0x" + new string('a', 64);
        private static HttpListener _listener;
        private static string _url;

        [ClassInitialize]
        public static void Start(TestContext _)
        {
            var probe = new TcpListener(IPAddress.Loopback, 0);
            probe.Start();
            var port = ((IPEndPoint)probe.LocalEndpoint).Port;
            probe.Stop();
            _url = $"http://127.0.0.1:{port}/api/v2";
            _listener = new HttpListener();
            _listener.Prefixes.Add($"http://127.0.0.1:{port}/");
            _listener.Start();
            Task.Run(async () =>
            {
                while (_listener.IsListening)
                {
                    HttpListenerContext context;
                    try { context = await _listener.GetContextAsync(); } catch { return; }
                    var path = context.Request.Url.AbsolutePath;
                    var body = path.EndsWith("/stats") ? "{}"
                        : path.EndsWith("/transactions") ? $"{{\"items\":[{{\"hash\":\"{Hash}\",\"value\":\"5\",\"status\":\"ok\",\"from\":{{\"hash\":\"0xf\"}}}}]}}"
                        : path.EndsWith("/token-balances") ? "{\"items\":[{\"token\":{\"symbol\":\"OA\"},\"value\":\"7\"}]}"
                        : path.Contains("/transactions/") ? "{\"value\":\"5\",\"status\":\"ok\",\"block\":3}"
                        : path.Contains("/blocks/") ? "{\"hash\":\"0xb\",\"miner\":{\"hash\":\"0xm\"}}"
                        : path.EndsWith("/blocks") ? "{\"items\":[{\"height\":3,\"hash\":\"0xb\"}]}"
                        : path.EndsWith("/search") ? "{\"items\":[{\"address\":\"0xc\",\"type\":\"contract\"}]}"
                        : path.EndsWith("/addresses/missing-address") ? null
                        : "{\"coin_balance\":\"9\",\"name\":\"Deposit\",\"is_contract\":true}";
                    context.Response.StatusCode = body == null ? 404 : 200;
                    context.Response.ContentType = "application/json";
                    var bytes = Encoding.UTF8.GetBytes(body ?? "{}");
                    await context.Response.OutputStream.WriteAsync(bytes);
                    context.Response.Close();
                }
            });
        }

        [ClassCleanup]
        public static void Stop() => _listener.Close();

        [TestMethod]
        public async Task An_activated_provider_returns_the_block_it_asked_for()
        {
            var provider = new BlockscoutOASIS(_url);

            var activation = await provider.ActivateProviderAsync();
            var block = await provider.LoadHolonAsync("1");

            Assert.IsFalse(activation.IsError, activation.Message);
            Assert.IsFalse(block.IsError, block.Message);
            Assert.AreEqual("0xb", block.Result.MetaData["hash"].ToString());
        }

        [TestMethod]
        public async Task Addresses_transactions_blocks_search_and_export_are_mapped()
        {
            var provider = new BlockscoutOASIS(_url, "key");
            Assert.IsTrue((await provider.ActivateProviderAsync()).Result);

            var avatar = await provider.LoadAvatarByUsernameAsync("0xabcdef0123");
            Assert.AreEqual("9", avatar.Result.MetaData["balance"].ToString());
            Assert.AreEqual("5", (await provider.LoadHolonAsync(Hash)).Result.MetaData["value"].ToString());
            Assert.AreEqual("0xm", (await provider.LoadHolonAsync("3")).Result.MetaData["miner"].ToString());
            Assert.AreEqual("Deposit", (await provider.LoadHolonAsync("0xabcdef0123")).Result.Name);
            Assert.AreEqual("0xf", (await provider.LoadHolonsForParentAsync("0xabc")).Result.Single().MetaData["from"].ToString());
            Assert.AreEqual("Block 3", (await provider.LoadAllHolonsAsync()).Result.Single().Name);
            Assert.AreEqual("0xc", (await provider.SearchAsync(new SearchParams())).Result.SearchResultHolons.Single().Name);
            Assert.AreEqual(2, (await provider.ExportAllDataForAvatarByUsernameAsync("0xabc")).Result.Count());
            Assert.IsTrue((await provider.LoadAvatarByProviderKeyAsync("missing-address")).IsError);
            Assert.IsTrue((await provider.DeActivateProviderAsync()).Result);
        }

        [TestMethod]
        public async Task Writes_and_guid_lookups_are_refused()
        {
            var provider = new BlockscoutOASIS(_url);
            var id = Guid.NewGuid();
            Assert.IsTrue((await provider.SaveHolonAsync(null)).IsError);
            Assert.IsTrue((await provider.SaveAvatarAsync(null)).IsError);
            Assert.IsTrue((await provider.ImportAsync(null)).IsError);
            Assert.IsTrue((await provider.LoadHolonAsync(id)).IsError);
            Assert.IsTrue((await provider.LoadAvatarAsync(id)).IsError);
            Assert.IsTrue((await provider.LoadAvatarByEmailAsync("a@b.c")).IsError);
            Assert.IsTrue((await provider.LoadAllAvatarsAsync()).IsError);
            Assert.IsTrue((await provider.LoadAvatarDetailAsync(id)).IsError);
            Assert.IsTrue((await provider.LoadAvatarDetailByEmailAsync("a@b.c")).IsError);
            Assert.IsTrue((await provider.LoadAvatarDetailByUsernameAsync("a")).IsError);
            Assert.IsTrue((await provider.SaveAvatarDetailAsync(null)).IsError);
            Assert.IsTrue((await provider.LoadAllAvatarDetailsAsync()).IsError);
            Assert.IsTrue((await provider.SaveHolonsAsync(null)).IsError);
            Assert.IsTrue((await provider.LoadHolonsForParentAsync(id)).IsError);
            Assert.IsTrue((await provider.LoadHolonsByMetaDataAsync("k", "v")).IsError);
            Assert.IsTrue((await provider.DeleteHolonAsync(id)).IsError);
            Assert.IsTrue((await provider.DeleteHolonAsync("k")).IsError);
            Assert.IsTrue((await provider.DeleteAvatarAsync(id)).IsError);
            Assert.IsTrue((await provider.DeleteAvatarAsync("k")).IsError);
            Assert.IsTrue((await provider.DeleteAvatarByEmailAsync("e")).IsError);
            Assert.IsTrue((await provider.DeleteAvatarByUsernameAsync("u")).IsError);
            Assert.IsTrue((await provider.ExportAllDataForAvatarByIdAsync(id)).IsError);
            Assert.IsTrue((await provider.ExportAllDataForAvatarByEmailAsync("e")).IsError);
            Assert.IsTrue((await provider.ExportAllAsync()).IsError);
        }

        [TestMethod]
        public async Task Native_transaction_reader_refuses_unsafe_connections()
        {
            var reader = new BlockscoutNativeTransactionReader();
            var result = await reader.ReadNativeRecordsAsync("indexed-transactions", null, 4, null);
            Assert.AreEqual("NATIVE_IMPORT_CONNECTION_REFUSED", result.ErrorCode);
            Assert.AreEqual("NATIVE_IMPORT_CONNECTION_REFUSED", (await reader.ListNativeDataSourcesAsync()).ErrorCode);
        }
    }
}
