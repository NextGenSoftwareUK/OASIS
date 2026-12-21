using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using NextGenSoftware.OASIS.API.Core.Enums;
using NextGenSoftware.OASIS.API.Core.Holons;
using NextGenSoftware.OASIS.API.Core.Interfaces;
using NextGenSoftware.OASIS.API.Core.Objects.Search;

namespace NextGenSoftware.OASIS.API.Providers.ZeroDevOASIS.UnitTests
{
    [TestClass]
    public class ZeroDevOASISTests
    {
        private const string NoStoreCode = "ZERODEVOASIS_NO_RECORD_STORE";

        [TestMethod]
        public void Constructor_DeclaresNetworkProvider()
        {
            var provider = new ZeroDevOASIS("http://127.0.0.1:1/");
            Assert.AreEqual("ZeroDevOASIS", provider.ProviderName);
            Assert.AreEqual(ProviderType.ZeroDevOASIS, provider.ProviderType.Value);
            Assert.AreEqual(ProviderCategory.Network, provider.ProviderCategory.Value);
        }

        [TestMethod]
        public void Constructor_RejectsAMalformedRpcUrl()
        {
            Assert.ThrowsException<UriFormatException>(() => new ZeroDevOASIS("not a url"));
        }

        [TestMethod]
        public async Task Activation_AgainstAnUnreachableEndpoint_IsAnError()
        {
            var provider = new ZeroDevOASIS("http://127.0.0.1:1");
            var result = await provider.ActivateProviderAsync();
            Assert.IsTrue(result.IsError);
            Assert.IsFalse(result.Result);
            StringAssert.Contains(result.Message, "activation failed");
        }

        [TestMethod]
        public async Task AvatarOperations_ReportNoRecordStore()
        {
            var provider = new ZeroDevOASIS("http://127.0.0.1:1");
            foreach (var r in new[] { (await provider.LoadAvatarAsync(Guid.NewGuid())).ErrorCode,
                                      (await provider.SaveAvatarAsync(new Avatar { Username = "u" })).ErrorCode,
                                      (await provider.DeleteAvatarAsync(Guid.NewGuid())).ErrorCode,
                                      (await provider.LoadAllAvatarsAsync()).ErrorCode })
                Assert.AreEqual(NoStoreCode, r);
        }

        [TestMethod]
        public async Task HolonWrites_AreNotEchoedBackAsSuccess()
        {
            var provider = new ZeroDevOASIS("http://127.0.0.1:1");
            var holon = new Holon { Id = Guid.NewGuid(), Name = "should not persist" };
            var saved = await provider.SaveHolonAsync(holon);
            Assert.IsTrue(saved.IsError);
            Assert.IsNull(saved.Result);
            Assert.AreEqual(NoStoreCode, saved.ErrorCode);
            var many = await provider.SaveHolonsAsync(new IHolon[] { holon });
            Assert.IsTrue(many.IsError);
        }

        [TestMethod]
        public async Task HolonReads_AndSearch_ReportNoRecordStore()
        {
            var provider = new ZeroDevOASIS("http://127.0.0.1:1");
            Assert.IsTrue((await provider.LoadHolonAsync(Guid.NewGuid())).IsError);
            Assert.IsTrue((await provider.LoadHolonAsync("some-key")).IsError);
            Assert.IsTrue((await provider.LoadAllHolonsAsync()).IsError);
            Assert.IsTrue((await provider.LoadHolonsForParentAsync(Guid.NewGuid())).IsError);
            Assert.IsTrue((await provider.LoadHolonsByMetaDataAsync("k", "v")).IsError);
            Assert.IsTrue((await provider.SearchAsync(new SearchParams())).IsError);
        }

        [TestMethod]
        public void SyncWrappers_CarryTheSameRefusal()
        {
            var provider = new ZeroDevOASIS("http://127.0.0.1:1");
            Assert.AreEqual(NoStoreCode, provider.LoadAvatar(Guid.NewGuid()).ErrorCode);
            Assert.AreEqual(NoStoreCode, provider.SaveHolon(new Holon()).ErrorCode);
        }
    }
}
