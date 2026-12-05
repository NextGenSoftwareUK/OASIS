using System;
using System.Linq;
using System.Threading.Tasks;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace NextGenSoftware.OASIS.API.Providers.NansenOASIS.IntegrationTests
{
    /// <summary>
    /// Real calls to the live Nansen endpoint. Environment variables:
    ///   OASIS_NANSEN_API_KEY: Nansen API key.
    /// A missing required variable fails the test (never skipped).
    /// </summary>
    [TestClass]
    public class NansenOASISIntegrationTests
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

        private static NansenOASIS Create() => new NansenOASIS(Req("OASIS_NANSEN_API_KEY"));

        private static async Task<NansenOASIS> ActivatedAsync()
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
        public async Task Live_WalletProfileAndPortfolio()
        {
            var provider = await ActivatedAsync();
            var r = await provider.LoadAvatarByProviderKeyAsync("0xd8dA6BF26964aF9D7eEd9e03E53415D37aA96045");
            Assert.IsFalse(r.IsError, r.Message);
            Assert.IsNotNull(r.Result);
            var x = r.Result;
            Assert.IsTrue(x.MetaData.ContainsKey("labels"), "Unexpected result: " + $"portfolio_value_usd={x.MetaData["portfolio_value_usd"]}");
        }

        [TestMethod, TestCategory("Live")]
        public async Task Live_WalletTransactions()
        {
            var provider = await ActivatedAsync();
            var r = await provider.LoadHolonAsync("0xd8dA6BF26964aF9D7eEd9e03E53415D37aA96045");
            Assert.IsFalse(r.IsError, r.Message);
            Assert.IsNotNull(r.Result);
            var x = r.Result;
            Assert.IsTrue(x.MetaData.Count > 0, "Unexpected result: " + $"{x.MetaData.Count} metadata keys");
        }

        [TestMethod, TestCategory("Live")]
        public async Task Live_TransactionsForAddress()
        {
            var provider = await ActivatedAsync();
            var r = await provider.LoadHolonsForParentAsync("0xd8dA6BF26964aF9D7eEd9e03E53415D37aA96045");
            Assert.IsFalse(r.IsError, r.Message);
            Assert.IsNotNull(r.Result);
            var x = r.Result;
            Assert.IsTrue(x != null, "Unexpected result: " + $"{x.Count()} items");
        }
    }
}
