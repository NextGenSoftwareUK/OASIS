using Microsoft.VisualStudio.TestTools.UnitTesting;
using NextGenSoftware.OASIS.API.Core.Enums;

namespace NextGenSoftware.OASIS.API.Providers.NetlifyBlobsOASIS.UnitTests;

[TestClass]
public class NetlifyBlobsOASISUnitTests
{
    [TestMethod]
    public void Constructor_registers_the_provider_identity()
    {
        var provider = new NetlifyBlobsOASIS("site", "token");
        Assert.AreEqual(ProviderType.NetlifyBlobsOASIS, provider.ProviderType.Value);
        Assert.IsFalse(string.IsNullOrWhiteSpace(provider.ProviderName));
        Assert.IsFalse(provider.IsProviderActivated);
    }
}
