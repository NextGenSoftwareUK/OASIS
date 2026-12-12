using System;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using NextGenSoftware.OASIS.API.Core.Enums;

namespace NextGenSoftware.OASIS.API.Providers.GaladrielOASIS.UnitTests
{
    /// <summary>GaladrielOASIS identity and construction contract with no service contacted. Signed: Tess (Claude).</summary>
    [TestClass]
    public class GaladrielOASISContractTests
    {
        [TestMethod]
        public void Provider_ReportsItsOwnIdentity()
        {
            var provider = new GaladrielOASIS();
            Assert.AreEqual("GaladrielOASIS", provider.ProviderName);
            Assert.AreEqual(ProviderType.GaladrielOASIS, provider.ProviderType.Value);
            Assert.IsFalse(provider.IsProviderActivated);
        }
    }
}
