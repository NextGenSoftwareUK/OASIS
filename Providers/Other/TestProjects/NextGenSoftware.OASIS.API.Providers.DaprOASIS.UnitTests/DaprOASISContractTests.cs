using System;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using NextGenSoftware.OASIS.API.Core.Enums;

namespace NextGenSoftware.OASIS.API.Providers.DaprOASIS.UnitTests
{
    /// <summary>DaprOASIS identity and construction contract with no service contacted. Signed: Tess (Claude).</summary>
    [TestClass]
    public class DaprOASISContractTests
    {
        [TestMethod]
        public void Provider_ReportsItsOwnIdentity()
        {
            var provider = new DaprOASIS();
            Assert.AreEqual("DaprOASIS", provider.ProviderName);
            Assert.AreEqual(ProviderType.DaprOASIS, provider.ProviderType.Value);
            Assert.IsFalse(provider.IsProviderActivated);
        }
    }
}
