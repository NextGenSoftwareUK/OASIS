using System;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using NextGenSoftware.OASIS.API.Core.Enums;

namespace NextGenSoftware.OASIS.API.Providers.NetlifyBlobsOASIS.UnitTests
{
    /// <summary>
    /// NetlifyBlobsOASIS construction contract and identity, with no service contacted (service behaviour is covered by the
    /// real-engine integration tests and harness in CI). Signed: Tess (Claude).
    /// </summary>
    [TestClass]
    public class NetlifyBlobsOASISContractTests
    {
        [TestMethod]
        public void Constructor_RefusesBlankRequiredArguments()
        {
            Assert.ThrowsException<ArgumentException>(() => new NetlifyBlobsOASIS("", "tok"));
            Assert.ThrowsException<ArgumentException>(() => new NetlifyBlobsOASIS("site", ""));
            Assert.ThrowsException<ArgumentException>(() => new NetlifyBlobsOASIS("site", "tok", " "));
        }

        [TestMethod]
        public void Provider_ReportsItsOwnIdentity()
        {
            var provider = new NetlifyBlobsOASIS("site", "tok");
            Assert.AreEqual("NetlifyBlobsOASIS", provider.ProviderName);
            Assert.AreEqual(ProviderType.NetlifyBlobsOASIS, provider.ProviderType.Value);
            Assert.IsFalse(provider.IsProviderActivated);
        }
    }
}
