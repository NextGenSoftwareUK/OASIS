using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using NextGenSoftware.OASIS.API.Core.Enums;
using NextGenSoftware.OASIS.API.Core.Holons;
using NextGenSoftware.OASIS.API.Core.Interfaces;
using NextGenSoftware.OASIS.API.Core.Objects;
using NextGenSoftware.OASIS.API.Core.Objects.Search;

namespace NextGenSoftware.OASIS.API.Providers.ZapperOASIS.UnitTests
{
    [TestClass]
    public class ZapperOASISTests
    {
        [TestMethod]
        public void Constructor_DeclaresZapperNetworkProvider()
        {
            var provider = new ZapperOASIS("test-key");
            Assert.AreEqual("ZapperOASIS", provider.ProviderName);
            Assert.AreEqual(ProviderType.ZapperOASIS, provider.ProviderType.Value);
            Assert.AreEqual(ProviderCategory.Network, provider.ProviderCategory.Value);
            Assert.IsFalse(provider.IsProviderActivated);
        }

        [TestMethod]
        public async Task ReadOnlyApi_RefusesEveryWrite()
        {
            var provider = new ZapperOASIS();
            var holon = new Holon { Id = Guid.NewGuid(), Name = "x" };
            var saved = await provider.SaveHolonAsync(holon);
            Assert.IsTrue(saved.IsError);
            Assert.IsNull(saved.Result);
            Assert.IsTrue((await provider.SaveHolonsAsync(new IHolon[] { holon })).IsError);
            Assert.IsTrue((await provider.SaveAvatarAsync(new Avatar())).IsError);
            Assert.IsTrue((await provider.SaveAvatarDetailAsync(new AvatarDetail())).IsError);
            var imported = await provider.ImportAsync(new IHolon[] { holon });
            Assert.IsTrue(imported.IsError);
            Assert.IsFalse(imported.Result);
        }

        [TestMethod]
        public async Task Deletes_AreRefused()
        {
            var provider = new ZapperOASIS();
            Assert.IsTrue((await provider.DeleteHolonAsync(Guid.NewGuid())).IsError);
            Assert.IsTrue((await provider.DeleteHolonAsync("0xabc")).IsError);
            Assert.IsTrue((await provider.DeleteAvatarAsync(Guid.NewGuid())).IsError);
            Assert.IsTrue((await provider.DeleteAvatarByEmailAsync("a@b.c")).IsError);
            Assert.IsTrue((await provider.DeleteAvatarByUsernameAsync("u")).IsError);
        }

        [TestMethod]
        public async Task GuidAndEmailLookups_AreRefused()
        {
            var provider = new ZapperOASIS();
            Assert.IsTrue((await provider.LoadHolonAsync(Guid.NewGuid())).IsError);
            Assert.IsTrue((await provider.LoadAvatarAsync(Guid.NewGuid())).IsError);
            Assert.IsTrue((await provider.LoadAvatarByEmailAsync("a@b.c")).IsError);
            Assert.IsTrue((await provider.LoadAllAvatarsAsync()).IsError);
            Assert.IsTrue((await provider.LoadHolonsForParentAsync(Guid.NewGuid())).IsError);
            Assert.IsTrue((await provider.ExportAllDataForAvatarByIdAsync(Guid.NewGuid())).IsError);
        }

        [TestMethod]
        public async Task SearchWithoutAddressOrQuery_ReturnsEmptyResultsWithoutNetwork()
        {
            var provider = new ZapperOASIS();
            var result = await provider.SearchAsync(new SearchParams());
            Assert.IsFalse(result.IsError);
            Assert.AreEqual(0, result.Result.SearchResultHolons.Count);
        }

        [TestMethod, TestCategory("Live")]
        public async Task Live_ActivationWithoutAnApiKey_IsRejected()
        {
            var provider = new ZapperOASIS();
            var result = await provider.ActivateProviderAsync();
            Assert.IsTrue(result.IsError, "The Zapper API requires an API key; activation without one must fail.");
            Assert.IsFalse(provider.IsProviderActivated);
        }
    }
}
