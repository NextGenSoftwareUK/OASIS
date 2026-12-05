using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace NextGenSoftware.OASIS.API.Providers.StargateOASIS.IntegrationTests
{
    /// <summary>Calls the real StargateOASIS provider against its real public endpoint (no key needed). Optional overrides:
    /// OASIS_STARGATE_API_KEY; OASIS_STARGATE_API_URL; OASIS_STARGATE_ADDRESS; OASIS_STARGATE_SCAN_API_URL.</summary>
    [TestClass]
    public class StargateOASISIntegrationTests
    {
        private static string Env(string name, string fallback) => Environment.GetEnvironmentVariable(name) is { Length: > 0 } v ? v : fallback;

        private static async Task<NextGenSoftware.OASIS.API.Providers.StargateOASIS.StargateOASIS> ActivatedAsync()
        {
            var p = new NextGenSoftware.OASIS.API.Providers.StargateOASIS.StargateOASIS(Environment.GetEnvironmentVariable("OASIS_STARGATE_API_KEY"), Env("OASIS_STARGATE_API_URL", "https://transfer.layerzero-api.com/v1"), Env("OASIS_STARGATE_SCAN_API_URL", "https://scan.layerzero-api.com/v1"));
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
        public async Task Gettransfersbyaddress()
        {
            var p = await ActivatedAsync();
            var r = await p.GetTransfersByAddressAsync(Env("OASIS_STARGATE_ADDRESS", "0xd8dA6BF26964aF9D7eEd9e03E53415D37aA96045"), 5); var t = (r.IsError, r.Message, r.Result == null ? "null" : $"{r.Result.Count} transfer(s)");
            Assert.IsFalse(t.Item1, t.Item2);
            Assert.IsTrue(r.Result != null, $"Unexpected result: {t.Item3} {t.Item2}");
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
        public async Task Getchains()
        {
            var p = await ActivatedAsync();
            var r = await p.GetChainsAsync(); var t = (r.IsError, r.Message, r.IsError ? "" : $"{r.Result.GetArrayLength()} chain(s)");
            Assert.IsFalse(t.Item1, t.Item2);
            Assert.IsTrue(!r.IsError && r.Result.GetArrayLength() > 0, $"Unexpected result: {t.Item3} {t.Item2}");
        }
        [TestMethod]
        public async Task Gettokens()
        {
            var p = await ActivatedAsync();
            var r = await p.GetTokensAsync(); var t = (r.IsError, r.Message, r.IsError ? "" : $"{r.Result.GetArrayLength()} token(s)");
            Assert.IsFalse(t.Item1, t.Item2);
            Assert.IsTrue(!r.IsError && r.Result.GetArrayLength() > 0, $"Unexpected result: {t.Item3} {t.Item2}");
        }
    }
}
