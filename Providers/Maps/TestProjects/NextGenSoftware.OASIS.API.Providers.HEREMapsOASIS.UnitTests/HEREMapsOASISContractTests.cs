using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace NextGenSoftware.OASIS.API.Providers.HEREMapsOASIS.UnitTests
{
    /// <summary>HEREMapsOASIS identity as a map provider with no service contacted. Signed: Tess (Claude).</summary>
    [TestClass]
    public class HEREMapsOASISContractTests
    {
        [TestMethod]
        public void Provider_ReportsItsOwnMapIdentity()
        {
            var provider = new HEREMapsOASIS("k");
            StringAssert.Contains(provider.MapProviderName, "HERE");
            Assert.AreEqual("HEREMaps", provider.MapProviderType.ToString());
            Assert.IsFalse(string.IsNullOrWhiteSpace(provider.MapProviderDescription));
        }
    }
}
