using System;
using System.Threading.Tasks;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using NextGenSoftware.OASIS.API.Core.Holons;
using Provider = NextGenSoftware.OASIS.API.Providers.BiconomyOASIS.BiconomyOASIS;
using PT = NextGenSoftware.OASIS.API.Core.Enums.ProviderType;

namespace NextGenSoftware.OASIS.API.Providers.BiconomyOASIS.UnitTests
{
    [TestClass]
    public class BiconomyOASISTests
    {
        [TestMethod]
        public void Constructor_SetsProviderIdentity()
        {
            var p = new Provider();
            Assert.AreEqual("BiconomyOASIS", p.ProviderName);
            Assert.AreEqual(PT.BiconomyOASIS, p.ProviderType.Value);
        }

        [TestMethod]
        public void Constructor_NullUrl_FallsBackToPublicBundlerAndConstructs()
        {
            var p = new Provider(null);
            Assert.AreEqual("BiconomyOASIS", p.ProviderName);
        }

        [TestMethod]
        public async Task Activate_AgainstUnreachableEndpoint_IsError()
        {
            var r = await new Provider("http://127.0.0.1:1").ActivateProviderAsync();
            Assert.IsTrue(r.IsError);
            Assert.IsFalse(r.Result);
            StringAssert.Contains(r.Message, "activation failed");
        }

        [TestMethod]
        public async Task SaveAvatar_RefusesWithNoRecordStoreCode()
        {
            var r = await new Provider("http://127.0.0.1:1").SaveAvatarAsync(new Avatar { Username = "u" });
            Assert.IsTrue(r.IsError);
            Assert.IsNull(r.Result);
            Assert.AreEqual("BICONOMYOASIS_NO_RECORD_STORE", r.ErrorCode);
        }

        [TestMethod]
        public async Task SaveHolon_RefusesInsteadOfEchoing()
        {
            var r = await new Provider("http://127.0.0.1:1").SaveHolonAsync(new Holon { Name = "h" });
            Assert.IsTrue(r.IsError);
            Assert.IsNull(r.Result);
            Assert.AreEqual("BICONOMYOASIS_NO_RECORD_STORE", r.ErrorCode);
        }

        [TestMethod]
        public void Loads_RefuseForAnyId()
        {
            var p = new Provider("http://127.0.0.1:1");
            Assert.IsTrue(p.LoadAvatar(Guid.NewGuid()).IsError);
            Assert.IsTrue(p.LoadHolon(Guid.NewGuid()).IsError);
            Assert.IsTrue(p.LoadAllAvatars().IsError);
            Assert.IsTrue(p.LoadAllHolons().IsError);
        }

        [TestMethod]
        public async Task Deactivate_Succeeds()
        {
            var r = await new Provider("http://127.0.0.1:1").DeActivateProviderAsync();
            Assert.IsFalse(r.IsError);
            Assert.IsTrue(r.Result);
        }

        [TestMethod]
        public void NearMe_ReportsNoRecordStoreInsteadOfAnEmptySuccess()
        {
            var p = new Provider();
            var avatars = p.GetAvatarsNearMe(0, 0, 1000);
            var holons = p.GetHolonsNearMe(0, 0, 1000);
            Assert.IsTrue(avatars.IsError); Assert.AreEqual("BICONOMYOASIS_NO_RECORD_STORE", avatars.ErrorCode);
            Assert.IsTrue(holons.IsError); Assert.AreEqual("BICONOMYOASIS_NO_RECORD_STORE", holons.ErrorCode);
        }
    }
}
