using System;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using NextGenSoftware.OASIS.API.Core.Enums;

namespace NextGenSoftware.OASIS.API.Providers.TigrisOASIS.UnitTests
{
    /// <summary>
    /// TigrisOASIS construction contract and identity, with no service contacted (service behaviour is covered by the
    /// real-engine integration tests and harness in CI). Signed: Tess (Claude).
    /// </summary>
    [TestClass]
    public class TigrisOASISContractTests
    {
        [TestMethod]
        public void Constructor_RefusesBlankRequiredArguments()
        {
            Assert.ThrowsException<ArgumentException>(() => new TigrisOASIS(" ", "s"));
            Assert.ThrowsException<ArgumentException>(() => new TigrisOASIS("k", ""));
        }

        [TestMethod]
        public void Provider_ReportsItsOwnIdentity()
        {
            var provider = new TigrisOASIS("k", "s");
            Assert.AreEqual("TigrisOASIS", provider.ProviderName);
            Assert.AreEqual(ProviderType.TigrisOASIS, provider.ProviderType.Value);
            Assert.IsFalse(provider.IsProviderActivated);
        }
    }
}
