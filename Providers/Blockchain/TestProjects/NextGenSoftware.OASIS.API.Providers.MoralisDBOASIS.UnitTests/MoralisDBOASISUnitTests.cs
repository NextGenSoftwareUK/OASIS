using Microsoft.VisualStudio.TestTools.UnitTesting;
using NextGenSoftware.OASIS.API.Core.Enums;
using NextGenSoftware.OASIS.API.Providers.MoralisOASIS;

namespace NextGenSoftware.OASIS.API.Providers.MoralisDBOASIS.UnitTests
{
    /// <summary>Offline identity of the Moralis provider (the project it covers is MoralisOASIS).</summary>
    [TestClass]
    public class MoralisDBOASISProviderTests
    {
        [TestMethod]
        public void IdentifiesItselfAndStartsInactive()
        {
            var provider = new MoralisOASIS.MoralisOASIS("test-key", "http://127.0.0.1:1");
            Assert.AreEqual(ProviderType.MoralisOASIS, provider.ProviderType.Value);
            Assert.IsFalse(string.IsNullOrWhiteSpace(provider.ProviderName));
            Assert.IsFalse(provider.IsProviderActivated);
        }
    }
}
