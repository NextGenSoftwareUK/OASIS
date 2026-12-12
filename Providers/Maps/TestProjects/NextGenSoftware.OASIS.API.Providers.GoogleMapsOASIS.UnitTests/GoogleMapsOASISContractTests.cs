using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace NextGenSoftware.OASIS.API.Providers.GoogleMapsOASIS.UnitTests
{
    /// <summary>GoogleMapsOASIS identity as a map provider with no service contacted. Signed: Tess (Claude).</summary>
    [TestClass]
    public class GoogleMapsOASISContractTests
    {
        [TestMethod]
        public void Provider_ReportsItsOwnMapIdentity()
        {
            var provider = new GoogleMapsOASIS("k");
            StringAssert.Contains(provider.MapProviderName, "Google Maps");
            Assert.AreEqual("GoogleMaps", provider.MapProviderType.ToString());
            Assert.IsFalse(string.IsNullOrWhiteSpace(provider.MapProviderDescription));
        }
    }
}
