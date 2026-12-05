using System;
using System.Linq;
using System.Threading.Tasks;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace NextGenSoftware.OASIS.API.Providers.ZapperOASIS.IntegrationTests
{
    /// <summary>
    /// Real calls to the live Zapper endpoint. Environment variables:
    ///   OASIS_ZAPPER_API_KEY: Zapper API key.
    /// A missing required variable fails the test (never skipped).
    /// </summary>
    [TestClass]
    public class ZapperOASISIntegrationTests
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

        private static ZapperOASIS Create() => new ZapperOASIS(Req("OASIS_ZAPPER_API_KEY"));

        private static async Task<ZapperOASIS> ActivatedAsync()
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
        public async Task Live_DefiBalances()
        {
            var provider = await ActivatedAsync();
            var r = await provider.LoadAvatarByProviderKeyAsync("0xd8dA6BF26964aF9D7eEd9e03E53415D37aA96045");
            Assert.IsFalse(r.IsError, r.Message);
            Assert.IsNotNull(r.Result);
            var x = r.Result;
            Assert.IsTrue(!string.IsNullOrEmpty(x.MetaData["balances"]?.ToString()), "Unexpected result: " + $"{x.MetaData["balances"]?.ToString()?.Length} chars of balances");
        }

        [TestMethod, TestCategory("Live")]
        public async Task Live_NftsOwned()
        {
            var provider = await ActivatedAsync();
            var r = await provider.LoadHolonAsync("0xd8dA6BF26964aF9D7eEd9e03E53415D37aA96045");
            Assert.IsFalse(r.IsError, r.Message);
            Assert.IsNotNull(r.Result);
            var x = r.Result;
            Assert.IsTrue(!string.IsNullOrEmpty(x.MetaData["nft_count"]?.ToString()), "Unexpected result: " + $"nft_count={x.MetaData["nft_count"]}");
        }
    }
}
