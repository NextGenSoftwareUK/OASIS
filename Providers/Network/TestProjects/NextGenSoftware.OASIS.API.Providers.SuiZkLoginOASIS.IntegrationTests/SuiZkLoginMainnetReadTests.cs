using System.Linq;
using System.Threading.Tasks;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace NextGenSoftware.OASIS.API.Providers.SuiZkLoginOASIS.IntegrationTests
{
    /// <summary>Read-only calls against Sui's public mainnet GraphQL RPC. No account or key is needed.</summary>
    [TestClass]
    public class SuiZkLoginMainnetReadTests
    {
        [TestMethod]
        public async Task ReadsTheChainAnObjectAndAnOwnedList()
        {
            var provider = new SuiZkLoginOASIS();
            var activated = await provider.ActivateProviderAsync();
            Assert.IsFalse(activated.IsError, activated.Message);

            // 0x5 is the shared SuiSystemState object present on every Sui network.
            var system = await provider.LoadHolonAsync("0x5");
            Assert.IsFalse(system.IsError, system.Message);
            StringAssert.EndsWith(system.Result.MetaData["sui_type"].ToString(), "::sui_system::SuiSystemState");

            // An address that owns nothing returns an empty list, not an error.
            var owned = await provider.ExportAllDataForAvatarByUsernameAsync("0x" + new string('a', 63) + "1");
            Assert.IsFalse(owned.IsError, owned.Message);
            Assert.AreEqual(0, owned.Result.Count());

            var detail = await provider.LoadAvatarDetailByUsernameAsync("0x" + new string('a', 63) + "1");
            Assert.IsFalse(detail.IsError, detail.Message);
            Assert.AreEqual("0", detail.Result.MetaData["sui_owned_object_count"]);
        }
    }
}
