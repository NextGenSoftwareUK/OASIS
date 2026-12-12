using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace NextGenSoftware.OASIS.API.Providers.NianticLightshipOASIS.UnitTests
{
    /// <summary>NianticLightshipOASIS identity as a map provider with no service contacted. Signed: Tess (Claude).</summary>
    [TestClass]
    public class NianticLightshipOASISContractTests
    {
        [TestMethod]
        public void Provider_ReportsItsOwnMapIdentity()
        {
            var provider = new NianticLightshipOASIS();
            StringAssert.Contains(provider.MapProviderName, "NianticLightship");
            Assert.AreEqual("NianticLightship", provider.MapProviderType.ToString());
            Assert.IsFalse(string.IsNullOrWhiteSpace(provider.MapProviderDescription));
        }
    }
}
