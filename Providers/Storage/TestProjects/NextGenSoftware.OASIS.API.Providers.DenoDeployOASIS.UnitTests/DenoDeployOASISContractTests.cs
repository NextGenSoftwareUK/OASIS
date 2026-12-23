using System;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using NextGenSoftware.OASIS.API.Core.Enums;

namespace NextGenSoftware.OASIS.API.Providers.DenoDeployOASIS.UnitTests
{
    /// <summary>
    /// DenoDeployOASIS construction contract and identity, with no service contacted (service behaviour is covered by the
    /// real-engine integration tests and harness in CI). Signed: Tess (Claude).
    /// </summary>
    [TestClass]
    public class DenoDeployOASISContractTests
    {
        [TestMethod]
        public void Constructor_RefusesBlankRequiredArguments()
        {
            Assert.ThrowsException<ArgumentException>(() => new DenoDeployOASIS("", "db"));
            Assert.ThrowsException<ArgumentException>(() => new DenoDeployOASIS("tok", ""));
        }

        [TestMethod]
        public void Provider_ReportsItsOwnIdentity()
        {
            var provider = new DenoDeployOASIS("tok", "db");
            Assert.AreEqual("DenoDeployOASIS", provider.ProviderName);
            Assert.AreEqual(ProviderType.DenoDeployOASIS, provider.ProviderType.Value);
            Assert.IsFalse(provider.IsProviderActivated);
        }
    }
}
