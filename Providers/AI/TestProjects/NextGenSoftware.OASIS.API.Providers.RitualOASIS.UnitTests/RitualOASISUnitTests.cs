using Microsoft.VisualStudio.TestTools.UnitTesting;
using NextGenSoftware.OASIS.API.Core.Enums;

namespace NextGenSoftware.OASIS.API.Providers.RitualOASIS.UnitTests;

[TestClass]
public class RitualOASISUnitTests
{
    [TestMethod]
    public void Constructor_registers_the_provider_identity()
    {
        var provider = new RitualOASIS();
        Assert.AreEqual(ProviderType.RitualOASIS, provider.ProviderType.Value);
        Assert.IsFalse(string.IsNullOrWhiteSpace(provider.ProviderName));
        Assert.IsFalse(string.IsNullOrWhiteSpace(provider.ProviderDescription));
        Assert.IsFalse(provider.IsProviderActivated);
    }
}
