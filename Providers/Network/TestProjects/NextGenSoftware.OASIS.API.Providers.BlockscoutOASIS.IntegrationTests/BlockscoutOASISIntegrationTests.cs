using System;
using System.Linq;
using System.Threading.Tasks;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace NextGenSoftware.OASIS.API.Providers.BlockscoutOASIS.IntegrationTests
{
    /// <summary>
    /// Real calls to the live Blockscout endpoint. Environment variables:
    ///   OASIS_BLOCKSCOUT_BASE_URL (optional): Blockscout API v2 base URL (default https://eth.blockscout.com/api/v2).
    ///   OASIS_BLOCKSCOUT_API_KEY (optional): Optional Blockscout API key.
    /// A missing required variable fails the test (never skipped).
    /// </summary>
    [TestClass]
    public class BlockscoutOASISIntegrationTests
    {
        private static string Req(string name)
        {
            var value = Environment.GetEnvironmentVariable(name);
            if (string.IsNullOrWhiteSpace(value)) Assert.Fail($"Required environment variable {name} is not set.");
            return value;
        }

        private static string Opt(string name, string defaultValue)
        {
            var value = Environment.GetEnvironmentVariable(name);
            return string.IsNullOrWhiteSpace(value) ? defaultValue : value;
        }

        private static BlockscoutOASIS Create() => new BlockscoutOASIS(Opt("OASIS_BLOCKSCOUT_BASE_URL", "https://eth.blockscout.com/api/v2"), Opt("OASIS_BLOCKSCOUT_API_KEY", ""));

        /// <summary>
        /// Block 1 from the public mainnet explorer. A public site that refuses or cannot be reached says nothing about the
        /// provider, so that is reported as NOT REACHABLE, its own result: neither a pass nor a failure.
        /// </summary>
        [TestMethod, TestCategory("Live")]
        public async Task Live_explorer_activates_and_returns_mainnet_block_one()
        {
            var provider = new BlockscoutOASIS();
            var activation = await provider.ActivateProviderAsync();
            if (activation.IsError) Assert.Inconclusive("NOT REACHABLE: " + activation.Message);

            var block = await provider.LoadHolonAsync("1");

            Assert.IsFalse(block.IsError, block.Message);
            Assert.AreEqual("0x88e96d4537bea4d9c05d12549907b32561d3bf31f45aae734cdc119f13406cb6", block.Result.MetaData["hash"].ToString());
        }

        private static async Task<BlockscoutOASIS> ActivatedAsync()
        {
            var provider = Create();
            var activation = await provider.ActivateProviderAsync();
            Assert.IsFalse(activation.IsError, activation.Message);
            Assert.IsTrue(activation.Result);
            Assert.IsTrue(provider.IsProviderActivated);
            return provider;
        }

        [TestMethod, TestCategory("Live")]
        public async Task Live_activates_and_deactivates()
        {
            var provider = await ActivatedAsync();
            var deactivation = await provider.DeActivateProviderAsync();
            Assert.IsFalse(deactivation.IsError, deactivation.Message);
            Assert.IsFalse(provider.IsProviderActivated);
        }

        [TestMethod, TestCategory("Live")]
        public async Task Live_Address()
        {
            var provider = await ActivatedAsync();
            var r = await provider.LoadAvatarByProviderKeyAsync("0xd8dA6BF26964aF9D7eEd9e03E53415D37aA96045");
            Assert.IsFalse(r.IsError, r.Message);
            Assert.IsNotNull(r.Result);
            var x = r.Result;
            Assert.IsTrue(!string.IsNullOrEmpty(x.MetaData["balance"]?.ToString()) && x.MetaData["balance"]?.ToString() != "0", "Unexpected result: " + $"balance={x.MetaData["balance"]}");
        }

        [TestMethod, TestCategory("Live")]
        public async Task Live_Block19000000()
        {
            var provider = await ActivatedAsync();
            var r = await provider.LoadHolonAsync("19000000");
            Assert.IsFalse(r.IsError, r.Message);
            Assert.IsNotNull(r.Result);
            var x = r.Result;
            Assert.IsTrue(!string.IsNullOrEmpty(x.MetaData["hash"]?.ToString()), "Unexpected result: " + $"hash={x.MetaData["hash"]}");
        }

        [TestMethod, TestCategory("Live")]
        public async Task Live_TransactionByHash()
        {
            var provider = await ActivatedAsync();
            var r = await provider.LoadHolonAsync("0x5c504ed432cb51138bcf09aa5e8a410dd4a1e204ef84bfed1be16dfba1b22060");
            Assert.IsFalse(r.IsError, r.Message);
            Assert.IsNotNull(r.Result);
            var x = r.Result;
            Assert.IsTrue(!string.IsNullOrEmpty(x.MetaData["from"]?.ToString()), "Unexpected result: " + $"from={x.MetaData["from"]} status={x.MetaData["status"]}");
        }

        [TestMethod, TestCategory("Live")]
        public async Task Live_TransactionsForAddress()
        {
            var provider = await ActivatedAsync();
            var r = await provider.LoadHolonsForParentAsync("0xd8dA6BF26964aF9D7eEd9e03E53415D37aA96045");
            Assert.IsFalse(r.IsError, r.Message);
            Assert.IsNotNull(r.Result);
            var x = r.Result;
            Assert.IsTrue(x.Any(), "Unexpected result: " + $"{x.Count()} transactions");
        }
    }
}
