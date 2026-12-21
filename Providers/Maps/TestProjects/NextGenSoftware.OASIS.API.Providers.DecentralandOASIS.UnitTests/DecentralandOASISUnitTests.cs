using Microsoft.VisualStudio.TestTools.UnitTesting;
using NextGenSoftware.OASIS.API.Core.Enums;

namespace NextGenSoftware.OASIS.API.Providers.DecentralandOASIS.UnitTests;

[TestClass]
public class DecentralandOASISUnitTests
{
    [TestMethod]
    public void Constructor_registers_the_provider_identity()
    {
        var provider = new DecentralandOASIS();
        Assert.AreEqual(ProviderType.DecentralandOASIS, provider.ProviderType.Value);
        Assert.IsFalse(string.IsNullOrWhiteSpace(provider.ProviderName));
        Assert.IsFalse(string.IsNullOrWhiteSpace(provider.ProviderDescription));
        Assert.IsFalse(provider.IsProviderActivated);
    }
}
