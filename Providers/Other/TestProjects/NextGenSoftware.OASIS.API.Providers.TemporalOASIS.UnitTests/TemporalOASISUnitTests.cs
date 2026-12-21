using Microsoft.VisualStudio.TestTools.UnitTesting;
using NextGenSoftware.OASIS.API.Core.Enums;

namespace NextGenSoftware.OASIS.API.Providers.TemporalOASIS.UnitTests;

[TestClass]
public class TemporalOASISUnitTests
{
    [TestMethod]
    public void Constructor_registers_the_provider_identity()
    {
        var provider = new TemporalOASIS();
        Assert.AreEqual(ProviderType.TemporalOASIS, provider.ProviderType.Value);
        Assert.IsFalse(string.IsNullOrWhiteSpace(provider.ProviderName));
        Assert.IsFalse(provider.IsProviderActivated);
    }
}
