using System.Threading.Tasks;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace NextGenSoftware.OASIS.API.Providers.LivepeerOASIS.IntegrationTests
{
    /// <summary>Runs against the public Arbitrum One RPC, where the Livepeer protocol is deployed. No key is needed.</summary>
    [TestClass]
    public class LivepeerOASISIntegrationTests
    {
        [TestMethod]
        public async Task ActivatesAgainstArbitrumOne()
        {
            var provider = new global::NextGenSoftware.OASIS.API.Providers.LivepeerOASIS.LivepeerOASIS();
            var result = await provider.ActivateProviderAsync();
            Assert.IsFalse(result.IsError, result.Message);
            Assert.IsTrue(provider.IsProviderActivated);
        }
    }
}
