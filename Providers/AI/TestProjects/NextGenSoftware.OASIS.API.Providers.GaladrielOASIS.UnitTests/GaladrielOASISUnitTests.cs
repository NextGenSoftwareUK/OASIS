using Microsoft.VisualStudio.TestTools.UnitTesting;
using NextGenSoftware.OASIS.API.Core.Enums;

namespace NextGenSoftware.OASIS.API.Providers.GaladrielOASIS.UnitTests;

[TestClass]
public class GaladrielOASISUnitTests
{
    [TestMethod]
    public void Constructor_registers_the_provider_identity()
    {
        var provider = new GaladrielOASIS();
        Assert.AreEqual(ProviderType.GaladrielOASIS, provider.ProviderType.Value);
        Assert.IsFalse(string.IsNullOrWhiteSpace(provider.ProviderName));
        Assert.IsFalse(string.IsNullOrWhiteSpace(provider.ProviderDescription));
        Assert.IsFalse(provider.IsProviderActivated);
    }
}
