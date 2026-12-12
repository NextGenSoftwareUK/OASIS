using Microsoft.VisualStudio.TestTools.UnitTesting;
using NextGenSoftware.OASIS.API.Core.Enums;
using Provider = NextGenSoftware.OASIS.API.Providers.ConnextOASIS.ConnextOASIS;

namespace NextGenSoftware.OASIS.API.Providers.ConnextOASIS.UnitTests
{
    /// <summary>With no record store there is nothing to search, so "near me" must say so rather than answer "nobody".</summary>
    [TestClass]
    public class ConnextNearMeTests
    {
        [TestMethod]
        public void NearMeIsAnErrorNotAnEmptyAnswer()
        {
            var provider = new Provider();
            Assert.IsTrue(provider.GetAvatarsNearMe(0, 0, 1).IsError);
            Assert.IsTrue(provider.GetHolonsNearMe(0, 0, 1, HolonType.All).IsError);
        }
    }
}
