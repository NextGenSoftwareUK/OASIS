using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using NextGenSoftware.OASIS.API.Core.Holons;
using NextGenSoftware.OASIS.API.Core.Interfaces;
using NextGenSoftware.OASIS.API.Core.Objects.Search;
using Provider = NextGenSoftware.OASIS.API.Providers.AnkrOASIS.AnkrOASIS;
using PT = NextGenSoftware.OASIS.API.Core.Enums.ProviderType;

namespace NextGenSoftware.OASIS.API.Providers.AnkrOASIS.UnitTests
{
    [TestClass]
    public class AnkrOASISTests
    {
        [TestMethod]
        public void Constructor_SetsProviderIdentity()
        {
            var p = new Provider();
            Assert.AreEqual("AnkrOASIS", p.ProviderName);
            Assert.AreEqual(PT.AnkrOASIS, p.ProviderType.Value);
        }

        [TestMethod]
        public async Task SaveHolon_IsRefusedAsReadOnly()
        {
            var r = await new Provider().SaveHolonAsync(new Holon { Name = "h" });
            Assert.IsTrue(r.IsError);
            StringAssert.Contains(r.Message, "read-only");
        }

        [TestMethod]
        public async Task SaveHolons_ReportsEveryRefusalAndReturnsNoSavedHolons()
        {
            var r = await new Provider().SaveHolonsAsync(new List<IHolon> { new Holon(), new Holon() });
            Assert.IsTrue(r.IsError);
            Assert.AreEqual(0, r.Result.Count());
        }

        [TestMethod]
        public async Task GuidAndEmailLookups_AreRefused()
        {
            var p = new Provider();
            Assert.IsTrue((await p.LoadAvatarAsync(Guid.NewGuid())).IsError);
            Assert.IsTrue((await p.LoadHolonAsync(Guid.NewGuid())).IsError);
            Assert.IsTrue((await p.LoadAvatarByEmailAsync("a@b.c")).IsError);
            Assert.IsTrue((await p.LoadAllHolonsAsync()).IsError);
            Assert.IsTrue((await p.ExportAllAsync()).IsError);
        }

        [TestMethod]
        public async Task WritesAndDeletes_AreRefused()
        {
            var p = new Provider();
            Assert.IsTrue((await p.SaveAvatarAsync(new Avatar())).IsError);
            Assert.IsTrue((await p.DeleteAvatarAsync(Guid.NewGuid())).IsError);
            Assert.IsTrue((await p.DeleteHolonAsync("0xabc")).IsError);
            Assert.IsTrue((await p.ImportAsync(new List<IHolon>())).IsError);
            Assert.IsTrue(p.DeleteHolon("0xabc").IsError);
        }

        [TestMethod]
        public async Task LoadHolonsByMetaData_UnknownKey_ReturnsEmptyWithoutNetwork()
        {
            var r = await new Provider().LoadHolonsByMetaDataAsync("colour", "red");
            Assert.IsFalse(r.IsError);
            Assert.AreEqual(0, r.Result.Count());
        }

        [TestMethod]
        public async Task Search_WithoutQuery_ReturnsEmptyResults()
        {
            var r = await new Provider().SearchAsync(new SearchParams());
            Assert.IsFalse(r.IsError);
            Assert.AreEqual(0, r.Result.SearchResultHolons.Count());
        }

        [TestMethod]
        [TestCategory("Live")]
        [TestCategory("RequiresSetting")]
        public async Task Live_LoadAvatarByProviderKey_ReturnsAddressAvatar()
        {
            const string address = "0x0000000000000000000000000000000000000000";
            var apiKey = Environment.GetEnvironmentVariable("ANKR_API_KEY");
            Assert.IsFalse(string.IsNullOrEmpty(apiKey), "ANKR_API_KEY must be set to a real Ankr API key: Ankr rejects anonymous requests (403), and this Live test must not be skipped.");
            var r = await new Provider(apiKey!).LoadAvatarByProviderKeyAsync(address);
            Assert.IsFalse(r.IsError, r.Message);
            Assert.AreEqual(address, r.Result.Username);
            Assert.IsTrue(r.Result.MetaData.ContainsKey("total_balance_usd"));
        }
    }
}
