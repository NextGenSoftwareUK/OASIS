using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace NextGenSoftware.OASIS.API.Providers.ChainlinkFunctionsOASIS.IntegrationTests
{
    /// <summary>Calls the real ChainlinkFunctionsOASIS provider against its real public endpoint (no key needed). Optional overrides:
    /// OASIS_CHAINLINKFUNCTIONS_RPC_URL; OASIS_CHAINLINKFUNCTIONS_SUBSCRIPTION_ID.</summary>
    [TestClass]
    public class ChainlinkFunctionsOASISIntegrationTests
    {
        private static string Env(string name, string fallback) => Environment.GetEnvironmentVariable(name) is { Length: > 0 } v ? v : fallback;

        private static async Task<NextGenSoftware.OASIS.API.Providers.ChainlinkFunctionsOASIS.ChainlinkFunctionsOASIS> ActivatedAsync()
        {
            var p = new NextGenSoftware.OASIS.API.Providers.ChainlinkFunctionsOASIS.ChainlinkFunctionsOASIS(Env("OASIS_CHAINLINKFUNCTIONS_RPC_URL", "https://ethereum-rpc.publicnode.com"));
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
        public async Task Getsubscriptioncount()
        {
            var p = await ActivatedAsync();
            var r = await p.GetSubscriptionCountAsync(); var t = (r.IsError, r.Message, $"{r.Result} subscription(s)");
            Assert.IsFalse(t.Item1, t.Item2);
            Assert.IsTrue(!r.IsError && r.Result > 0, $"Unexpected result: {t.Item3} {t.Item2}");
        }
        [TestMethod]
        public async Task LoadavatarbyproviderkeySubscription()
        {
            var p = await ActivatedAsync();
            var r = await p.LoadAvatarByProviderKeyAsync(Env("OASIS_CHAINLINKFUNCTIONS_SUBSCRIPTION_ID", "1")); var t = (r.IsError, r.Message, r.Result == null ? "null" : $"subscription {r.Result.Username}, {r.Result.MetaData?.Count} metadata field(s)");
            Assert.IsFalse(t.Item1, t.Item2);
            Assert.IsTrue(!r.IsError && r.Result != null, $"Unexpected result: {t.Item3} {t.Item2}");
        }
        [TestMethod]
        public async Task LoadavatardetailbyusernameSubscription()
        {
            var p = await ActivatedAsync();
            var r = await p.LoadAvatarDetailByUsernameAsync(Env("OASIS_CHAINLINKFUNCTIONS_SUBSCRIPTION_ID", "1")); var t = (r.IsError, r.Message, r.Result == null ? "null" : $"subscription {r.Result.Username}");
            Assert.IsFalse(t.Item1, t.Item2);
            Assert.IsTrue(!r.IsError && r.Result != null, $"Unexpected result: {t.Item3} {t.Item2}");
        }
    }
}
