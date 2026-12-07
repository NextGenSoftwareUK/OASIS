using System;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using NextGenSoftware.OASIS.API.Core.Enums;

namespace NextGenSoftware.OASIS.API.Providers.RitualOASIS.UnitTests
{
    /// <summary>RitualOASIS identity and construction contract with no service contacted. Signed: Tess (Claude).</summary>
    [TestClass]
    public class RitualOASISContractTests
    {
        [TestMethod]
        public void Provider_ReportsItsOwnIdentity()
        {
            var provider = new RitualOASIS();
            Assert.AreEqual("RitualOASIS", provider.ProviderName);
            Assert.AreEqual(ProviderType.RitualOASIS, provider.ProviderType.Value);
            Assert.IsFalse(provider.IsProviderActivated);
        }

        [TestMethod]
        public void Constructor_RequiresAnRpcEndpoint() => Assert.ThrowsException<ArgumentException>(() => new RitualOASIS(" "));
    }
}
