using System;
using System.Linq;
using System.Threading.Tasks;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace NextGenSoftware.OASIS.API.Providers.QuickNodeOASIS.IntegrationTests
{
    /// <summary>
    /// Real calls to the live QuickNode endpoint. Environment variables:
    ///   OASIS_QUICKNODE_ENDPOINT_URL: Full QuickNode Ethereum mainnet HTTP endpoint URL (includes the token).
    /// A missing required variable fails the test (never skipped).
    /// </summary>
    [TestClass]
    public class QuickNodeOASISIntegrationTests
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

        private static QuickNodeOASIS Create() => new QuickNodeOASIS(Req("OASIS_QUICKNODE_ENDPOINT_URL"));

        private static async Task<QuickNodeOASIS> ActivatedAsync()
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
        public async Task Live_BalanceAndTokens()
        {
            var provider = await ActivatedAsync();
            var r = await provider.LoadAvatarByProviderKeyAsync("0xd8dA6BF26964aF9D7eEd9e03E53415D37aA96045");
            Assert.IsFalse(r.IsError, r.Message);
            Assert.IsNotNull(r.Result);
            var x = r.Result;
            Assert.IsTrue(!string.IsNullOrEmpty(x.MetaData["eth_balance_wei"]?.ToString()) && x.MetaData["eth_balance_wei"]?.ToString() != "0x0", "Unexpected result: " + $"eth_balance_wei={x.MetaData["eth_balance_wei"]}");
        }

        [TestMethod, TestCategory("Live")]
        public async Task Live_TransactionByHash()
        {
            var provider = await ActivatedAsync();
            var r = await provider.LoadHolonAsync("0x5c504ed432cb51138bcf09aa5e8a410dd4a1e204ef84bfed1be16dfba1b22060");
            Assert.IsFalse(r.IsError, r.Message);
            Assert.IsNotNull(r.Result);
            var x = r.Result;
            Assert.IsTrue(!string.IsNullOrEmpty(x.MetaData["from"]?.ToString()), "Unexpected result: " + $"from={x.MetaData["from"]} block={x.MetaData["block_number"]}");
        }
    }
}
