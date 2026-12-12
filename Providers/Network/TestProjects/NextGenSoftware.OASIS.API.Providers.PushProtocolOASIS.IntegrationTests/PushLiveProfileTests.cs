using System.Threading.Tasks;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace NextGenSoftware.OASIS.API.Providers.PushProtocolOASIS.IntegrationTests
{
    /// <summary>Read-only calls against Push's public API. No account or key is needed.</summary>
    [TestClass]
    public class PushLiveProfileTests
    {
        [TestMethod]
        public async Task ReadsTheProfileOfAWalletAddress()
        {
            var provider = new PushProtocolOASIS();
            var activated = await provider.ActivateProviderAsync();
            Assert.IsFalse(activated.IsError, activated.Message);

            // The zero address: no person's data, and the API answers it with a default profile.
            var detail = await provider.LoadAvatarDetailByUsernameAsync("0x0000000000000000000000000000000000000000");
            Assert.IsFalse(detail.IsError, detail.Message);
            StringAssert.StartsWith(detail.Result.MetaData["push_did"].ToString(), "eip155:");
        }
    }
}
