using System;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using NextGenSoftware.OASIS.API.Core.Enums;

namespace NextGenSoftware.OASIS.API.Providers.ReadyPlayerMeOASIS.UnitTests
{
    /// <summary>ReadyPlayerMeOASIS identity and construction contract with no service contacted. Signed: Tess (Claude).</summary>
    [TestClass]
    public class ReadyPlayerMeOASISContractTests
    {
        [TestMethod]
        public void Provider_ReportsItsOwnIdentity()
        {
            var provider = new ReadyPlayerMeOASIS();
            Assert.AreEqual("ReadyPlayerMeOASIS", provider.ProviderName);
            Assert.AreEqual(ProviderType.ReadyPlayerMeOASIS, provider.ProviderType.Value);
            Assert.IsFalse(provider.IsProviderActivated);
        }
    }
}
