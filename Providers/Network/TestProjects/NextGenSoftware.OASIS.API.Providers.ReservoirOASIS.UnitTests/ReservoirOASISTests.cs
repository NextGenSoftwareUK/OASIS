using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using NextGenSoftware.OASIS.API.Core.Enums;
using NextGenSoftware.OASIS.API.Core.Holons;
using NextGenSoftware.OASIS.API.Core.Interfaces;
using NextGenSoftware.OASIS.API.Core.Objects;

namespace NextGenSoftware.OASIS.API.Providers.ReservoirOASIS.UnitTests
{
    [TestClass]
    public class ReservoirOASISTests
    {
        [TestMethod]
        public void Constructor_DeclaresReservoirNetworkProvider()
        {
            var provider = new ReservoirOASIS("test-key");
            Assert.AreEqual("ReservoirOASIS", provider.ProviderName);
            Assert.AreEqual(ProviderType.ReservoirOASIS, provider.ProviderType.Value);
            Assert.AreEqual(ProviderCategory.Network, provider.ProviderCategory.Value);
            Assert.IsFalse(provider.IsProviderActivated);
        }

        [TestMethod]
        public async Task GuidKeyedLoads_AreRefusedWithAnError()
        {
            var provider = new ReservoirOASIS();
            var holon = await provider.LoadHolonAsync(Guid.NewGuid());
            Assert.IsTrue(holon.IsError);
            Assert.IsNull(holon.Result);
            StringAssert.Contains(holon.Message, "provider key");
            var avatar = await provider.LoadAvatarAsync(Guid.NewGuid());
            Assert.IsTrue(avatar.IsError);
            Assert.IsNull(avatar.Result);
            Assert.IsTrue((await provider.LoadHolonsForParentAsync(Guid.NewGuid())).IsError);
        }

        [TestMethod]
        public async Task AvatarWrites_AndDeletes_AreRefused()
        {
            var provider = new ReservoirOASIS();
            Assert.IsTrue((await provider.SaveAvatarAsync(new Avatar { Username = "x" })).IsError);
            Assert.IsTrue((await provider.SaveAvatarDetailAsync(new AvatarDetail())).IsError);
            Assert.IsTrue((await provider.DeleteAvatarAsync(Guid.NewGuid())).IsError);
            Assert.IsTrue((await provider.DeleteAvatarByEmailAsync("a@b.c")).IsError);
            Assert.IsTrue((await provider.DeleteAvatarByUsernameAsync("u")).IsError);
            Assert.IsTrue((await provider.DeleteHolonAsync(Guid.NewGuid())).IsError);
            Assert.IsTrue((await provider.DeleteHolonAsync("0xabc:1")).IsError);
        }

        [TestMethod]
        public async Task EmailLookups_AndUnscopedExports_AreRefused()
        {
            var provider = new ReservoirOASIS();
            Assert.IsTrue((await provider.LoadAvatarByEmailAsync("a@b.c")).IsError);
            Assert.IsTrue((await provider.LoadAvatarDetailByEmailAsync("a@b.c")).IsError);
            Assert.IsTrue((await provider.LoadAllAvatarsAsync()).IsError);
            Assert.IsTrue((await provider.LoadAllAvatarDetailsAsync()).IsError);
            Assert.IsTrue((await provider.ExportAllAsync()).IsError);
            Assert.IsTrue((await provider.ExportAllDataForAvatarByIdAsync(Guid.NewGuid())).IsError);
            Assert.IsTrue((await provider.ExportAllDataForAvatarByEmailAsync("a@b.c")).IsError);
        }

        [TestMethod]
        public async Task MultiKeyMetadataQuery_IsRefused()
        {
            var provider = new ReservoirOASIS();
            var result = await provider.LoadHolonsByMetaDataAsync(new Dictionary<string, string> { ["owner"] = "0x1" }, MetaKeyValuePairMatchMode.All);
            Assert.IsTrue(result.IsError);
            Assert.IsNull(result.Result);
        }

        [TestMethod]
        public void SyncDeleteHolonByKey_CarriesTheAsyncError()
        {
            var provider = new ReservoirOASIS();
            var result = provider.DeleteHolon("0xabc:1");
            Assert.IsTrue(result.IsError);
            StringAssert.Contains(result.Message, "execute/cancel");
        }

        [TestMethod, TestCategory("Live")]
        public async Task Live_ImportOfAnUnlistableHolon_ReportsTheFailure()
        {
            var provider = new ReservoirOASIS();
            var holon = new Holon { Name = "no token key" };
            var result = await provider.ImportAsync(new[] { holon });
            Assert.IsTrue(result.IsError, "Importing a holon without a token or signer cannot succeed against the Reservoir listing API.");
            Assert.IsFalse(result.Result);
        }
    }
}
