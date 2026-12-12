using Microsoft.VisualStudio.TestTools.UnitTesting;
using NextGenSoftware.OASIS.API.Core.Enums;

namespace NextGenSoftware.OASIS.API.Providers.ReadyPlayerMeOASIS.UnitTests;

[TestClass]
public class ReadyPlayerMeOASISUnitTests
{
    [TestMethod]
    public void Constructor_registers_the_provider_identity()
    {
        var provider = new ReadyPlayerMeOASIS();
        Assert.AreEqual(ProviderType.ReadyPlayerMeOASIS, provider.ProviderType.Value);
        Assert.IsFalse(string.IsNullOrWhiteSpace(provider.ProviderName));
        Assert.IsFalse(string.IsNullOrWhiteSpace(provider.ProviderDescription));
        Assert.IsFalse(provider.IsProviderActivated);
    }
}
