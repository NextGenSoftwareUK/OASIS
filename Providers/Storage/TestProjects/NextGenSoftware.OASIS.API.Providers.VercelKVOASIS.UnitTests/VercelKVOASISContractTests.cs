using System;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using NextGenSoftware.OASIS.API.Core.Enums;

namespace NextGenSoftware.OASIS.API.Providers.VercelKVOASIS.UnitTests
{
    /// <summary>
    /// VercelKVOASIS construction contract and identity, with no service contacted (service behaviour is covered by the
    /// real-engine integration tests and harness in CI). Signed: Tess (Claude).
    /// </summary>
    [TestClass]
    public class VercelKVOASISContractTests
    {
        [TestMethod]
        public void Constructor_RefusesBlankRequiredArguments()
        {
            Assert.ThrowsException<ArgumentException>(() => new VercelKVOASIS("", "tok"));
            Assert.ThrowsException<ArgumentException>(() => new VercelKVOASIS("https://kv.example.test", " "));
        }

        [TestMethod]
        public void Provider_ReportsItsOwnIdentity()
        {
            var provider = new VercelKVOASIS("https://kv.example.test", "tok");
            Assert.AreEqual("VercelKVOASIS", provider.ProviderName);
            Assert.AreEqual(ProviderType.VercelKVOASIS, provider.ProviderType.Value);
            Assert.IsFalse(provider.IsProviderActivated);
        }
    }
}
