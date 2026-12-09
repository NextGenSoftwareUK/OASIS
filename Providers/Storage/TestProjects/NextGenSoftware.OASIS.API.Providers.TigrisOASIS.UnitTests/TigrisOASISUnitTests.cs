using Microsoft.VisualStudio.TestTools.UnitTesting;
using NextGenSoftware.OASIS.API.Core.Enums;

namespace NextGenSoftware.OASIS.API.Providers.TigrisOASIS.UnitTests;

[TestClass]
public class TigrisOASISUnitTests
{
    [TestMethod]
    public void Constructor_registers_the_provider_identity()
    {
        var provider = new TigrisOASIS("key", "secret");
        Assert.AreEqual(ProviderType.TigrisOASIS, provider.ProviderType.Value);
        Assert.IsFalse(string.IsNullOrWhiteSpace(provider.ProviderName));
        Assert.IsFalse(provider.IsProviderActivated);
    }
}
