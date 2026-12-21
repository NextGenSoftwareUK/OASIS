using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace NextGenSoftware.OASIS.API.Providers.ChainflipOASIS.IntegrationTests
{
    /// <summary>Calls the real ChainflipOASIS provider against its real public endpoint (no key needed). Optional overrides:
    /// OASIS_CHAINFLIP_API_URL.</summary>
    [TestClass]
    public class ChainflipOASISIntegrationTests
    {
        private static string Env(string name, string fallback) => Environment.GetEnvironmentVariable(name) is { Length: > 0 } v ? v : fallback;

        private static async Task<NextGenSoftware.OASIS.API.Providers.ChainflipOASIS.ChainflipOASIS> ActivatedAsync()
        {
            var p = new NextGenSoftware.OASIS.API.Providers.ChainflipOASIS.ChainflipOASIS(Env("OASIS_CHAINFLIP_API_URL", "https://chainflip-swap.chainflip.io"));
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
        public async Task GetquoteEthBtc()
        {
            var p = await ActivatedAsync();
            var r = await p.GetQuoteAsync("Ethereum", "ETH", "Bitcoin", "BTC", "1000000000000000000"); var t = (r.IsError, r.Message, r.IsError ? "" : r.Result.ToString().Substring(0, System.Math.Min(200, r.Result.ToString().Length)));
            Assert.IsFalse(t.Item1, t.Item2);
            Assert.IsTrue(!r.IsError, $"Unexpected result: {t.Item3} {t.Item2}");
        }
    }
}
