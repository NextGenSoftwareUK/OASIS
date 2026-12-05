using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace NextGenSoftware.OASIS.API.Providers.SynapseOASIS.IntegrationTests
{
    /// <summary>Calls the real SynapseOASIS provider against its real public endpoint (no key needed). Optional overrides:
    /// OASIS_SYNAPSE_API_URL.</summary>
    [TestClass]
    public class SynapseOASISIntegrationTests
    {
        private static string Env(string name, string fallback) => Environment.GetEnvironmentVariable(name) is { Length: > 0 } v ? v : fallback;

        private static async Task<NextGenSoftware.OASIS.API.Providers.SynapseOASIS.SynapseOASIS> ActivatedAsync()
        {
            var p = new NextGenSoftware.OASIS.API.Providers.SynapseOASIS.SynapseOASIS(Env("OASIS_SYNAPSE_API_URL", "https://api.synapseprotocol.com"));
            var a = await p.ActivateProviderAsync();
            Assert.IsFalse(a.IsError, a.Message);
            Assert.IsTrue(a.Result);
            return p;
        }

        [TestMethod]
        public async Task ActivatesAndDeactivates()
        {
            var p = await ActivatedAsync();
            var d = await p.DeActivateProviderAsync();
            Assert.IsFalse(d.IsError, d.Message);
            Assert.IsTrue(d.Result);
        }

        [TestMethod]
        public async Task GettransfersbysourcetxUnknownHash()
        {
            var p = await ActivatedAsync();
            var r = await p.GetTransfersBySourceTxAsync("0x0000000000000000000000000000000000000000000000000000000000000000"); var t = (r.IsError, r.Message, r.Result == null ? "null" : $"{r.Result.Count} transfer(s)");
            Assert.IsFalse(t.Item1, t.Item2);
            Assert.IsTrue(r.Result != null && r.Result.Count == 0, $"Unexpected result: {t.Item3} {t.Item2}");
        }
        [TestMethod]
        public async Task GetbridgequotesUsdcEthereumArbitrum()
        {
            var p = await ActivatedAsync();
            var r = await p.GetBridgeQuotesAsync(1, "0xA0b86991c6218b36c1d19D4a2e9Eb0cE3606eB48", "1000000000", 42161, "0xaf88d065e77c8cC2239327C5EDb3A432268e5831"); var t = (r.IsError, r.Message, r.IsError ? "" : r.Result.ToString().Substring(0, System.Math.Min(200, r.Result.ToString().Length)));
            Assert.IsFalse(t.Item1, t.Item2);
            Assert.IsTrue(!r.IsError, $"Unexpected result: {t.Item3} {t.Item2}");
        }
    }
}
