using System;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using NextGenSoftware.OASIS.API.Core.Enums;

namespace NextGenSoftware.OASIS.API.Providers.FastlyOASIS.UnitTests
{
    /// <summary>
    /// FastlyOASIS construction contract and identity, with no service contacted (service behaviour is covered by the
    /// real-engine integration tests and harness in CI). Signed: Tess (Claude).
    /// </summary>
    [TestClass]
    public class FastlyOASISContractTests
    {
        [TestMethod]
        public void Constructor_RefusesBlankRequiredArguments()
        {
            Assert.ThrowsException<ArgumentException>(() => new FastlyOASIS("", "store"));
            Assert.ThrowsException<ArgumentException>(() => new FastlyOASIS("tok", ""));
        }

        [TestMethod]
        public void Provider_ReportsItsOwnIdentity()
        {
            var provider = new FastlyOASIS("tok", "store");
            Assert.AreEqual("FastlyOASIS", provider.ProviderName);
            Assert.AreEqual(ProviderType.FastlyOASIS, provider.ProviderType.Value);
            Assert.IsFalse(provider.IsProviderActivated);
        }
    }
}
