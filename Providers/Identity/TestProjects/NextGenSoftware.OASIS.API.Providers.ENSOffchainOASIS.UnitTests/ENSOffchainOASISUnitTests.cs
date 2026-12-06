using Microsoft.VisualStudio.TestTools.UnitTesting;
using NextGenSoftware.OASIS.API.Core.Enums;

namespace NextGenSoftware.OASIS.API.Providers.ENSOffchainOASIS.UnitTests;

[TestClass]
public class ENSOffchainOASISUnitTests
{
    [TestMethod]
    public void Constructor_registers_the_provider_identity()
    {
        var provider = new ENSOffchainOASIS();
        Assert.AreEqual(ProviderType.ENSOffchainOASIS, provider.ProviderType.Value);
        Assert.IsFalse(string.IsNullOrWhiteSpace(provider.ProviderName));
        Assert.IsFalse(string.IsNullOrWhiteSpace(provider.ProviderDescription));
        Assert.IsFalse(provider.IsProviderActivated);
    }
}
