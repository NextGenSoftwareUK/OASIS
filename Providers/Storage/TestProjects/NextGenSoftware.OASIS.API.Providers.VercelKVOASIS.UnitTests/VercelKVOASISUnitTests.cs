using Microsoft.VisualStudio.TestTools.UnitTesting;
using NextGenSoftware.OASIS.API.Core.Enums;

namespace NextGenSoftware.OASIS.API.Providers.VercelKVOASIS.UnitTests;

[TestClass]
public class VercelKVOASISUnitTests
{
    [TestMethod]
    public void Constructor_registers_the_provider_identity()
    {
        var provider = new VercelKVOASIS("https://example.invalid", "token");
        Assert.AreEqual(ProviderType.VercelKVOASIS, provider.ProviderType.Value);
        Assert.IsFalse(string.IsNullOrWhiteSpace(provider.ProviderName));
        Assert.IsFalse(provider.IsProviderActivated);
    }
}
