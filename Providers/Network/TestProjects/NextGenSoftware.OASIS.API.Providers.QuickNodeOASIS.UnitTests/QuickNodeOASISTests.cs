using System;
using System.Threading.Tasks;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using NextGenSoftware.OASIS.API.Core.Enums;
using NextGenSoftware.OASIS.API.Core.Holons;

namespace NextGenSoftware.OASIS.API.Providers.QuickNodeOASIS.UnitTests
{
    [TestClass]
    public class QuickNodeOASISTests
    {
        private const string Wallet = "0xd8da6bf26964af9d7eed9e03e53415d37aa96045";
        private static QuickNodeOASIS Unreachable() => new QuickNodeOASIS("http://127.0.0.1:1");

        [TestMethod]
        public void Declares_quicknode_network_provider()
        {
            var provider = Unreachable();
            Assert.AreEqual(ProviderType.QuickNodeOASIS, provider.ProviderType.Value);
            Assert.AreEqual(ProviderCategory.Network, provider.ProviderCategory.Value);
        }

        [TestMethod]
        public async Task Unreachable_rpc_fails_activation()
        {
            var provider = Unreachable();
            var result = await provider.ActivateProviderAsync();
            Assert.IsTrue(result.IsError);
            Assert.IsFalse(result.Result);
            Assert.IsFalse(provider.IsProviderActivated);
        }

        [TestMethod]
        public async Task Unreachable_rpc_is_an_error_for_wallet_and_transaction_reads()
        {
            var provider = Unreachable();
            var avatar = await provider.LoadAvatarByProviderKeyAsync(Wallet);
            Assert.IsTrue(avatar.IsError);
            Assert.IsNull(avatar.Result);
            var tx = await provider.LoadHolonAsync("0x" + new string('a', 64));
            Assert.IsTrue(tx.IsError);
            Assert.IsNull(tx.Result);
        }

        [TestMethod]
        public async Task Writes_imports_and_deletes_are_refused()
        {
            var provider = Unreachable();
            var save = await provider.SaveHolonAsync(new Holon { Name = "x" });
            Assert.IsTrue(save.IsError);
            StringAssert.Contains(save.Message, "read-only");
            var import = await provider.ImportAsync(new[] { new Holon() });
            Assert.IsTrue(import.IsError);
            StringAssert.Contains(import.Message, "eth_sendRawTransaction");
            Assert.IsTrue((await provider.DeleteHolonAsync("0xabc")).IsError);
            Assert.IsTrue((await provider.SaveAvatarAsync(new Avatar())).IsError);
        }

        [TestMethod]
        public async Task Bulk_and_guid_lookups_are_refused()
        {
            var provider = Unreachable();
            Assert.IsTrue((await provider.LoadAllHolonsAsync()).IsError);
            Assert.IsTrue((await provider.ExportAllAsync()).IsError);
            Assert.IsTrue((await provider.LoadAvatarAsync(Guid.NewGuid())).IsError);
            Assert.IsTrue((await provider.LoadAvatarByEmailAsync("a@b.c")).IsError);
        }

        [TestMethod, TestCategory("Live")]
        [TestCategory("RequiresSetting")]
        public async Task Live_quicknode_endpoint_activates_and_reads_a_balance()
        {
            var url = Environment.GetEnvironmentVariable("QUICKNODE_ENDPOINT_URL");
            if (string.IsNullOrWhiteSpace(url))
                Assert.Fail("QUICKNODE_ENDPOINT_URL must be set to a real QuickNode Ethereum endpoint: this Live test must not be skipped.");
            var provider = new QuickNodeOASIS(url);
            var result = await provider.ActivateProviderAsync();
            Assert.IsFalse(result.IsError, result.Message);
            Assert.IsTrue(provider.IsProviderActivated);
            var avatar = await provider.LoadAvatarByProviderKeyAsync(Wallet);
            Assert.IsFalse(avatar.IsError, avatar.Message);
            StringAssert.StartsWith(avatar.Result.MetaData["eth_balance_wei"].ToString(), "0x");
        }
    }
}
