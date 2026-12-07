using System;
using System.Threading.Tasks;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using NextGenSoftware.OASIS.API.Core.Holons;

namespace NextGenSoftware.OASIS.API.Providers.LivepeerOASIS.UnitTests
{
    [TestClass]
    public class LivepeerStudioRetiredTests
    {
        [TestMethod]
        public async Task StoreOperationsSayStudioIsRetired()
        {
            var provider = new global::NextGenSoftware.OASIS.API.Providers.LivepeerOASIS.LivepeerOASIS();
            foreach (var result in new[]
            {
                await provider.SaveHolonAsync(new Holon()),
                await provider.LoadHolonAsync("asset"),
                await provider.DeleteHolonAsync("asset")
            })
            {
                Assert.IsTrue(result.IsError);
                StringAssert.Contains(result.Message, "retired");
            }
            Assert.IsTrue((await provider.LoadHolonsForParentAsync("asset")).IsError);
            Assert.IsTrue(provider.LoadAllHolons().IsError);
        }

        [TestMethod]
        public async Task ActivationFailsWhenTheRpcCannotBeReached()
        {
            var provider = new global::NextGenSoftware.OASIS.API.Providers.LivepeerOASIS.LivepeerOASIS("http://127.0.0.1:1");
            var result = await provider.ActivateProviderAsync();
            Assert.IsTrue(result.IsError);
            Assert.IsFalse(provider.IsProviderActivated);
        }
    }
}
