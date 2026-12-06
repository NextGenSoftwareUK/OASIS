using System;
using System.Threading.Tasks;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using NextGenSoftware.OASIS.API.Core.Holons;
using Provider = NextGenSoftware.OASIS.API.Providers.OpenZeppelinDefenderOASIS.OpenZeppelinDefenderOASIS;
using PT = NextGenSoftware.OASIS.API.Core.Enums.ProviderType;

namespace NextGenSoftware.OASIS.API.Providers.OpenZeppelinDefenderOASIS.UnitTests
{
    [TestClass]
    public class OpenZeppelinDefenderOASISTests
    {
        [TestMethod]
        public void Constructor_SetsProviderIdentity()
        {
            var p = new Provider();
            Assert.AreEqual("OpenZeppelinDefenderOASIS", p.ProviderName);
            Assert.AreEqual(PT.OpenZeppelinDefenderOASIS, p.ProviderType.Value);
        }

        [TestMethod]
        public async Task Activate_WithoutApiKey_FailsWithApiKeyMessage()
        {
            var r = await new Provider().ActivateProviderAsync();
            Assert.IsTrue(r.IsError);
            Assert.IsFalse(r.Result);
            StringAssert.Contains(r.Message, "API key");
        }

        [TestMethod]
        public async Task Activate_AgainstUnreachableEndpoint_IsError()
        {
            var r = await new Provider("test-key", "test-secret", "http://127.0.0.1:1").ActivateProviderAsync();
            Assert.IsTrue(r.IsError);
            Assert.IsFalse(r.Result);
            StringAssert.Contains(r.Message, "activation failed");
        }

        [TestMethod]
        public async Task SaveAvatar_RefusesBecauseDefenderHasNoRecordStore()
        {
            var r = await new Provider("k", "s", "http://127.0.0.1:1").SaveAvatarAsync(new Avatar { Username = "x" });
            Assert.IsTrue(r.IsError);
            Assert.IsNull(r.Result);
            StringAssert.Contains(r.Message, "no OASIS record store");
        }

        [TestMethod]
        public async Task SaveHolon_RefusesInsteadOfCreatingProposal()
        {
            var r = await new Provider().SaveHolonAsync(new Holon { Name = "h" });
            Assert.IsTrue(r.IsError);
            Assert.IsNull(r.Result);
        }

        [TestMethod]
        public void LoadAndDelete_RefuseSynchronously()
        {
            var p = new Provider();
            Assert.IsTrue(p.LoadAvatar(Guid.NewGuid()).IsError);
            Assert.IsTrue(p.LoadHolon("proposal-1").IsError);
            Assert.IsTrue(p.DeleteHolon(Guid.NewGuid()).IsError);
            Assert.IsTrue(p.LoadAllHolons().IsError);
            var del = p.DeleteAvatar(Guid.NewGuid());
            Assert.IsTrue(del.IsError);
            Assert.IsFalse(del.Result);
        }

        [TestMethod]
        public async Task Deactivate_Succeeds()
        {
            var r = await new Provider().DeActivateProviderAsync();
            Assert.IsFalse(r.IsError);
            Assert.IsTrue(r.Result);
        }
    }
}
