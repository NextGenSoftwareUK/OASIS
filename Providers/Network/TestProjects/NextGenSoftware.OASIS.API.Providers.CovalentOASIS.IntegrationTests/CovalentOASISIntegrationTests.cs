using System;
using System.Linq;
using System.Threading.Tasks;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace NextGenSoftware.OASIS.API.Providers.CovalentOASIS.IntegrationTests
{
    /// <summary>
    /// Real calls to the live Covalent endpoint. Environment variables:
    ///   OASIS_COVALENT_API_KEY: Covalent (GoldRush) API key.
    ///   OASIS_COVALENT_CHAIN (optional): Chain name (default eth-mainnet).
    /// A missing required variable fails the test (never skipped).
    /// </summary>
    [TestClass]
    public class CovalentOASISIntegrationTests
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

        private static CovalentOASIS Create() => new CovalentOASIS(Req("OASIS_COVALENT_API_KEY"), Opt("OASIS_COVALENT_CHAIN", "eth-mainnet"));

        private static async Task<CovalentOASIS> ActivatedAsync()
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
        public async Task Live_SupportedChains()
        {
            var provider = await ActivatedAsync();
            var r = await provider.LoadAllHolonsAsync();
            Assert.IsFalse(r.IsError, r.Message);
            Assert.IsNotNull(r.Result);
            var x = r.Result;
            Assert.IsTrue(x.Any(), "Unexpected result: " + $"{x.Count()} chains");
        }

        [TestMethod, TestCategory("Live")]
        public async Task Live_WalletBalances()
        {
            var provider = await ActivatedAsync();
            var r = await provider.LoadAvatarByProviderKeyAsync("0xd8dA6BF26964aF9D7eEd9e03E53415D37aA96045");
            Assert.IsFalse(r.IsError, r.Message);
            Assert.IsNotNull(r.Result);
            var x = r.Result;
            Assert.IsTrue(!string.IsNullOrEmpty(x.MetaData["items"]?.ToString()), "Unexpected result: " + $"total_quote={x.MetaData["total_quote"]}");
        }

        [TestMethod, TestCategory("Live")]
        public async Task Live_TransactionByHash()
        {
            var provider = await ActivatedAsync();
            var r = await provider.LoadHolonAsync("0x5c504ed432cb51138bcf09aa5e8a410dd4a1e204ef84bfed1be16dfba1b22060");
            Assert.IsFalse(r.IsError, r.Message);
            Assert.IsNotNull(r.Result);
            var x = r.Result;
            Assert.IsTrue(!string.IsNullOrEmpty(x.MetaData["from"]?.ToString()), "Unexpected result: " + $"from={x.MetaData["from"]} block={x.MetaData["block_height"]}");
        }
    }
}
