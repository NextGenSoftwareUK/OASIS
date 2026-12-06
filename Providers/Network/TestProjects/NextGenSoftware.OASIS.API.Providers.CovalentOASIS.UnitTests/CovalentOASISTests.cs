using System;
using System.Threading.Tasks;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using NextGenSoftware.OASIS.API.Core.Enums;
using NextGenSoftware.OASIS.API.Core.Holons;
using NextGenSoftware.OASIS.API.Core.Objects;

namespace NextGenSoftware.OASIS.API.Providers.CovalentOASIS.UnitTests
{
    [TestClass]
    public class CovalentOASISTests
    {
        private const string Wallet = "0xd8da6bf26964af9d7eed9e03e53415d37aa96045";

        private static CovalentOASIS InvalidKey() => new CovalentOASIS("invalid-oasis-test-key");

        private static string RequiredKey()
        {
            var key = Environment.GetEnvironmentVariable("COVALENT_API_KEY");
            if (string.IsNullOrWhiteSpace(key))
                Assert.Fail("COVALENT_API_KEY is not set: this Live test needs a real Covalent API key and must not be skipped.");
            return key;
        }

        [TestMethod]
        public void Declares_Covalent_network_provider()
        {
            var provider = InvalidKey();
            Assert.AreEqual(ProviderType.CovalentOASIS, provider.ProviderType.Value);
            Assert.AreEqual(ProviderCategory.Network, provider.ProviderCategory.Value);
            Assert.AreEqual("CovalentOASIS", provider.ProviderName);
        }

        [TestMethod]
        public async Task Holon_and_avatar_writes_are_refused()
        {
            var provider = InvalidKey();
            var save = await provider.SaveHolonAsync(new Holon { Name = "x" });
            Assert.IsTrue(save.IsError);
            Assert.IsNull(save.Result);
            StringAssert.Contains(save.Message, "read-only");
            Assert.IsTrue((await provider.SaveAvatarAsync(new Avatar())).IsError);
            Assert.IsTrue((await provider.SaveAvatarDetailAsync(new AvatarDetail())).IsError);
        }

        [TestMethod]
        public async Task Deletes_are_refused()
        {
            var provider = InvalidKey();
            Assert.IsTrue((await provider.DeleteHolonAsync(Guid.NewGuid())).IsError);
            Assert.IsTrue((await provider.DeleteHolonAsync("key")).IsError);
            Assert.IsTrue((await provider.DeleteAvatarAsync(Guid.NewGuid())).IsError);
            Assert.IsTrue((await provider.DeleteAvatarByEmailAsync("a@b.c")).IsError);
        }

        [TestMethod]
        public async Task Guid_and_email_lookups_have_no_record_store()
        {
            var provider = InvalidKey();
            var byId = await provider.LoadAvatarAsync(Guid.NewGuid());
            Assert.IsTrue(byId.IsError);
            Assert.IsNull(byId.Result);
            Assert.IsTrue((await provider.LoadAvatarByEmailAsync("a@b.c")).IsError);
            Assert.IsTrue((await provider.LoadHolonAsync(Guid.NewGuid())).IsError);
            Assert.IsTrue((await provider.LoadAllAvatarsAsync()).IsError);
            Assert.IsTrue((await provider.LoadAvatarDetailAsync(Guid.NewGuid())).IsError);
        }

        [TestMethod]
        public async Task Export_and_import_need_an_address_and_are_refused()
        {
            var provider = InvalidKey();
            var export = await provider.ExportAllAsync();
            Assert.IsTrue(export.IsError);
            StringAssert.Contains(export.Message, "requires an address");
            Assert.IsTrue((await provider.ImportAsync(new[] { new Holon() })).IsError);
        }

        /// <summary>The real service must reject an invalid key; activation must not report success.</summary>
        [TestMethod, TestCategory("Live")]
        public async Task Live_invalid_key_fails_activation()
        {
            var result = await InvalidKey().ActivateProviderAsync();
            Assert.IsTrue(result.IsError, "an invalid key must not activate the provider");
            Assert.IsFalse(result.Result);
        }

        [TestMethod, TestCategory("Live")]
        public async Task Live_real_key_activates_and_reads_a_wallet()
        {
            var provider = new CovalentOASIS(RequiredKey());
            var activation = await provider.ActivateProviderAsync();
            Assert.IsFalse(activation.IsError, activation.Message);
            Assert.IsTrue(activation.Result);
            var avatar = await provider.LoadAvatarByProviderKeyAsync(Wallet);
            Assert.IsFalse(avatar.IsError, avatar.Message);
            Assert.AreEqual(Wallet, avatar.Result.Username);
        }
    }
}
