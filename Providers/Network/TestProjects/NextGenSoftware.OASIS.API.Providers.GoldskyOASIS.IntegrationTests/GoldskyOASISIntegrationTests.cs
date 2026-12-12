using System;
using System.Linq;
using System.Threading.Tasks;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace NextGenSoftware.OASIS.API.Providers.GoldskyOASIS.IntegrationTests
{
    /// <summary>
    /// Real calls to the live Goldsky endpoint. Environment variables:
    ///   OASIS_GOLDSKY_PROJECT_ID: Goldsky project id hosting the public subgraph.
    ///   OASIS_GOLDSKY_SUBGRAPH (optional): Subgraph name (default uniswap-v3).
    ///   OASIS_GOLDSKY_VERSION (optional): Subgraph version (default v0.0.1).
    ///   OASIS_GOLDSKY_API_KEY (optional): Optional bearer key for private subgraphs.
    /// A missing required variable fails the test (never skipped).
    /// </summary>
    [TestClass]
    public class GoldskyOASISIntegrationTests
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

        private static GoldskyOASIS Create() => new GoldskyOASIS(Req("OASIS_GOLDSKY_PROJECT_ID"), Opt("OASIS_GOLDSKY_SUBGRAPH", "uniswap-v3"), Opt("OASIS_GOLDSKY_VERSION", "v0.0.1"), Opt("OASIS_GOLDSKY_API_KEY", ""));

        private static async Task<GoldskyOASIS> ActivatedAsync()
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
        public async Task Live_TopTokensByTvl()
        {
            var provider = await ActivatedAsync();
            var r = await provider.LoadAllHolonsAsync();
            Assert.IsFalse(r.IsError, r.Message);
            Assert.IsNotNull(r.Result);
            var x = r.Result;
            Assert.IsTrue(x.Any(), "Unexpected result: " + $"{x.Count()} tokens");
        }

        [TestMethod, TestCategory("Live")]
        public async Task Live_WethToken()
        {
            var provider = await ActivatedAsync();
            var r = await provider.LoadHolonAsync("0xc02aaa39b223fe8d0a0e5c4f27ead9083c756cc2");
            Assert.IsFalse(r.IsError, r.Message);
            Assert.IsNotNull(r.Result);
            var x = r.Result;
            Assert.IsTrue(x.MetaData.ContainsKey("symbol"), "Unexpected result: " + $"symbol={x.MetaData["symbol"]}");
        }

        [TestMethod, TestCategory("Live")]
        public async Task Live_SwapsByOrigin()
        {
            var provider = await ActivatedAsync();
            var r = await provider.LoadHolonsForParentAsync("0xd8dA6BF26964aF9D7eEd9e03E53415D37aA96045");
            Assert.IsFalse(r.IsError, r.Message);
            Assert.IsNotNull(r.Result);
            var x = r.Result;
            Assert.IsTrue(x != null, "Unexpected result: " + $"{x.Count()} swaps");
        }
    }
}
