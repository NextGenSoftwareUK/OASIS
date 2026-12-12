using Microsoft.VisualStudio.TestTools.UnitTesting;
using NextGenSoftware.OASIS.API.Core.Enums;

namespace NextGenSoftware.OASIS.API.Providers.FlyIOOASIS.UnitTests;

[TestClass]
public class FlyIOOASISUnitTests
{
    [TestMethod]
    public void Constructor_registers_the_provider_identity()
    {
        var provider = new FlyIOOASIS("Host=localhost;Database=x;Username=x;Password=x");
        Assert.AreEqual(ProviderType.FlyIOOASIS, provider.ProviderType.Value);
        Assert.IsFalse(string.IsNullOrWhiteSpace(provider.ProviderName));
        Assert.IsFalse(provider.IsProviderActivated);
    }
}
