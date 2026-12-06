using System;
using System.Threading.Tasks;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using NextGenSoftware.OASIS.API.Core.Enums;
using NextGenSoftware.OASIS.API.Core.Holons;
using NextGenSoftware.OASIS.API.Core.Objects;

namespace NextGenSoftware.OASIS.API.Providers.DuneAnalyticsOASIS.UnitTests
{
    [TestClass]
    public class DuneAnalyticsOASISTests
    {
        private const string Wallet = "0xd8da6bf26964af9d7eed9e03e53415d37aa96045";

        private static DuneAnalyticsOASIS InvalidKey() => new DuneAnalyticsOASIS("invalid-oasis-test-key");

        private static string RequiredKey()
        {
            var key = Environment.GetEnvironmentVariable("DUNE_API_KEY");
            if (string.IsNullOrWhiteSpace(key))
                Assert.Fail("DUNE_API_KEY is not set: this Live test needs a real DuneAnalytics API key and must not be skipped.");
            return key;
        }

        [TestMethod]
        public void Declares_DuneAnalytics_network_provider()
        {
            var provider = InvalidKey();
            Assert.AreEqual(ProviderType.DuneAnalyticsOASIS, provider.ProviderType.Value);
            Assert.AreEqual(ProviderCategory.Network, provider.ProviderCategory.Value);
            Assert.AreEqual("DuneAnalyticsOASIS", provider.ProviderName);
        }

        [TestMethod]
        public async Task Avatar_writes_are_refused()
        {
            var provider = InvalidKey();
            var save = await provider.SaveAvatarAsync(new Avatar());
            Assert.IsTrue(save.IsError);
            Assert.IsNull(save.Result);
            Assert.IsTrue((await provider.SaveAvatarAsync(new Avatar())).IsError);
            Assert.IsTrue((await provider.SaveAvatarDetailAsync(new AvatarDetail())).IsError);
        }

        [TestMethod]
        public async Task Deletes_are_refused()
        {
            var provider = InvalidKey();
            Assert.IsTrue((await provider.DeleteHolonAsync(Guid.NewGuid())).IsError);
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
        public async Task Query_operations_require_a_numeric_query_id()
        {
            var provider = InvalidKey();
            var children = await provider.LoadHolonsForParentAsync("not-a-number");
            Assert.IsTrue(children.IsError);
            StringAssert.Contains(children.Message, "numeric query ID");
            var all = await provider.LoadAllHolonsAsync();
            Assert.IsTrue(all.IsError);
            StringAssert.Contains(all.Message, "query ID");
            var export = await provider.ExportAllAsync();
            Assert.IsTrue(export.IsError);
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
        public async Task Live_import_rejected_by_the_service_is_an_error()
        {
            var result = await InvalidKey().ImportAsync(new[] { new Holon { Name = "oasis-import-check" } });
            Assert.IsTrue(result.IsError, "a failed remote create must not be reported as a successful import");
            Assert.IsFalse(result.Result);
        }

        [TestMethod, TestCategory("Live")]
        public async Task Live_real_key_activates_and_reads_a_wallet()
        {
            var provider = new DuneAnalyticsOASIS(RequiredKey());
            var activation = await provider.ActivateProviderAsync();
            Assert.IsFalse(activation.IsError, activation.Message);
            Assert.IsTrue(activation.Result);
            var avatar = await provider.LoadAvatarByProviderKeyAsync(Wallet);
            Assert.IsFalse(avatar.IsError, avatar.Message);
            Assert.AreEqual(Wallet, avatar.Result.Username);
        }
    }
}
