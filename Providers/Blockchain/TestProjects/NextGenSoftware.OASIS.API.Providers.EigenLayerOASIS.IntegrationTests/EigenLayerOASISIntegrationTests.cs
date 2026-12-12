using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace NextGenSoftware.OASIS.API.Providers.EigenLayerOASIS.IntegrationTests
{
    /// <summary>Calls the real EigenLayerOASIS provider against its real public endpoint (no key needed). Optional overrides:
    /// OASIS_EIGENLAYER_RPC_URL; OASIS_EIGENLAYER_ADDRESS.</summary>
    [TestClass]
    public class EigenLayerOASISIntegrationTests
    {
        private static string Env(string name, string fallback) => Environment.GetEnvironmentVariable(name) is { Length: > 0 } v ? v : fallback;

        private static async Task<NextGenSoftware.OASIS.API.Providers.EigenLayerOASIS.EigenLayerOASIS> ActivatedAsync()
        {
            var p = new NextGenSoftware.OASIS.API.Providers.EigenLayerOASIS.EigenLayerOASIS(Env("OASIS_EIGENLAYER_RPC_URL", "https://ethereum-rpc.publicnode.com"));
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
        public async Task LoadavatarbyproviderkeyAddress()
        {
            var p = await ActivatedAsync();
            var r = await p.LoadAvatarByProviderKeyAsync(Env("OASIS_EIGENLAYER_ADDRESS", "0xd8dA6BF26964aF9D7eEd9e03E53415D37aA96045")); var t = (r.IsError, r.Message, r.Result == null ? "null" : $"{r.Result.Username}, {r.Result.MetaData?.Count} metadata field(s)");
            Assert.IsFalse(t.Item1, t.Item2);
            Assert.IsTrue(!r.IsError && r.Result != null, $"Unexpected result: {t.Item3} {t.Item2}");
        }
        [TestMethod]
        public async Task LoadavatardetailbyusernameAddress()
        {
            var p = await ActivatedAsync();
            var r = await p.LoadAvatarDetailByUsernameAsync(Env("OASIS_EIGENLAYER_ADDRESS", "0xd8dA6BF26964aF9D7eEd9e03E53415D37aA96045")); var t = (r.IsError, r.Message, r.Result == null ? "null" : r.Result.Username);
            Assert.IsFalse(t.Item1, t.Item2);
            Assert.IsTrue(!r.IsError && r.Result != null, $"Unexpected result: {t.Item3} {t.Item2}");
        }
        [TestMethod]
        public async Task LoadHolonRejectsNonOperator()
        {
            var p = await ActivatedAsync();
            // Holons are EigenLayer operators; an ordinary wallet (vitalik.eth, not an operator) must be rejected, not loaded empty.
            var r = await p.LoadHolonAsync("0xd8dA6BF26964aF9D7eEd9e03E53415D37aA96045");
            Assert.IsTrue(r.IsError, "A non-operator address must not load as an operator holon.");
            StringAssert.Contains(r.Message, "not a registered EigenLayer operator");
        }
    }
}
