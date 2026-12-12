using System;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using NextGenSoftware.OASIS.API.Core.Enums;

namespace NextGenSoftware.OASIS.API.Providers.DecentralandOASIS.UnitTests
{
    /// <summary>DecentralandOASIS identity and construction contract with no service contacted. Signed: Tess (Claude).</summary>
    [TestClass]
    public class DecentralandOASISContractTests
    {
        [TestMethod]
        public void Provider_ReportsItsOwnIdentity()
        {
            var provider = new DecentralandOASIS();
            Assert.AreEqual("DecentralandOASIS", provider.ProviderName);
            Assert.AreEqual(ProviderType.DecentralandOASIS, provider.ProviderType.Value);
            Assert.IsFalse(provider.IsProviderActivated);
        }
    }
}
