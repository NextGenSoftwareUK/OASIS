using System.Threading.Tasks;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace NextGenSoftware.OASIS.API.Providers.EspressoSystemsOASIS.IntegrationTests
{
    /// <summary>Read-only calls to the public Espresso mainnet query service (query.main.net.espresso.network); no key needed.</summary>
    [TestClass]
    public class EspressoMainnetReadTests
    {
        [TestMethod]
        public async Task ActivateReadsLatestBlockHeight()
        {
            var provider = new EspressoSystemsOASIS();
            var result = await provider.ActivateProviderAsync();
            Assert.IsFalse(result.IsError, result.Message);
            StringAssert.Contains(result.Message, "block height");
        }

        [TestMethod]
        public async Task LoadAllHolonsReturnsTenRealBlocks()
        {
            var provider = new EspressoSystemsOASIS();
            Assert.IsFalse((await provider.ActivateProviderAsync()).IsError);
            var result = await provider.LoadAllHolonsAsync();
            Assert.IsFalse(result.IsError, result.Message);
            var blocks = new System.Collections.Generic.List<NextGenSoftware.OASIS.API.Core.Interfaces.IHolon>(result.Result);
            Assert.AreEqual(10, blocks.Count);
            foreach (var b in blocks)
            {
                Assert.IsTrue(long.Parse(b.MetaData["height"].ToString()) > 0, "block height must be read from header.fields.height");
                StringAssert.StartsWith(b.MetaData["hash"].ToString(), "BLOCK~");
            }
        }

        [TestMethod]
        public async Task LoadHolonByHeightReturnsThatBlock()
        {
            var provider = new EspressoSystemsOASIS();
            var result = await provider.LoadHolonAsync("35849000");
            Assert.IsFalse(result.IsError, result.Message);
            Assert.AreEqual("35849000", result.Result.MetaData["height"].ToString());
        }
    }
}
