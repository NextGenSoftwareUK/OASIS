using System;
using System.Threading.Tasks;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using NextGenSoftware.OASIS.API.Core.Enums;
using NextGenSoftware.OASIS.API.Core.Holons;
using NextGenSoftware.OASIS.API.Core.Objects.Search;

namespace NextGenSoftware.OASIS.API.Providers.PimlicoOASIS.UnitTests
{
    [TestClass]
    public class PimlicoOASISTests
    {
        private const string NoStore = "PIMLICOOASIS_NO_RECORD_STORE";
        private static PimlicoOASIS Unreachable() => new PimlicoOASIS("http://127.0.0.1:1");

        [TestMethod]
        public void Declares_pimlico_network_provider()
        {
            var provider = Unreachable();
            Assert.AreEqual(ProviderType.PimlicoOASIS, provider.ProviderType.Value);
            Assert.AreEqual(ProviderCategory.Network, provider.ProviderCategory.Value);
        }

        [TestMethod]
        public async Task Unreachable_bundler_fails_activation()
        {
            var result = await Unreachable().ActivateProviderAsync();
            Assert.IsTrue(result.IsError);
            Assert.IsFalse(result.Result);
            StringAssert.Contains(result.Message, "PimlicoOASIS activation failed");
        }

        [TestMethod]
        public async Task Avatar_operations_report_no_record_store()
        {
            var provider = Unreachable();
            foreach (var r in new[] { await provider.LoadAvatarAsync(Guid.NewGuid()), await provider.SaveAvatarAsync(new Avatar()),
                                      await provider.LoadAvatarByProviderKeyAsync("0x1"), await provider.LoadAvatarByEmailAsync("a@b.c") })
            {
                Assert.IsTrue(r.IsError);
                Assert.AreEqual(NoStore, r.ErrorCode);
                Assert.IsNull(r.Result);
            }
        }

        [TestMethod]
        public async Task Holon_operations_and_search_report_no_record_store()
        {
            var provider = Unreachable();
            Assert.AreEqual(NoStore, (await provider.SaveHolonAsync(new Holon())).ErrorCode);
            Assert.AreEqual(NoStore, (await provider.LoadHolonAsync("0xabc")).ErrorCode);
            Assert.AreEqual(NoStore, (await provider.DeleteHolonAsync(Guid.NewGuid())).ErrorCode);
            Assert.AreEqual(NoStore, (await provider.LoadAllHolonsAsync()).ErrorCode);
            Assert.AreEqual(NoStore, (await provider.SearchAsync(new SearchParams())).ErrorCode);
            Assert.AreEqual(NoStore, (await provider.ImportAsync(new[] { new Holon() })).ErrorCode);
            Assert.AreEqual(NoStore, (await provider.ExportAllAsync()).ErrorCode);
        }

        [TestMethod]
        public async Task Deactivation_succeeds_without_a_network_call()
        {
            var provider = Unreachable();
            var off = await provider.DeActivateProviderAsync();
            Assert.IsFalse(off.IsError, off.Message);
            Assert.IsTrue(off.Result);
        }

        [TestMethod, TestCategory("Live")]
        public async Task Live_configured_pimlico_rpc_activates()
        {
            var url = Environment.GetEnvironmentVariable("PIMLICO_RPC_URL");
            if (string.IsNullOrWhiteSpace(url))
                Assert.Fail("PIMLICO_RPC_URL must be set to a real Pimlico bundler URL: this Live test must not be skipped.");
            var result = await new PimlicoOASIS(url).ActivateProviderAsync();
            Assert.IsFalse(result.IsError, result.Message);
            Assert.IsTrue(result.Result);
        }
    
    [TestMethod]
    public void NearMe_ReportsNoRecordStoreInsteadOfAnEmptySuccess()
    {
        var p = new PimlicoOASIS("http://127.0.0.1:1");
        var avatars = p.GetAvatarsNearMe(0, 0, 1000);
        var holons = p.GetHolonsNearMe(0, 0, 1000);
        Assert.IsTrue(avatars.IsError); Assert.AreEqual("PIMLICOOASIS_NO_RECORD_STORE", avatars.ErrorCode);
        Assert.IsTrue(holons.IsError); Assert.AreEqual("PIMLICOOASIS_NO_RECORD_STORE", holons.ErrorCode);
    }
}
}
