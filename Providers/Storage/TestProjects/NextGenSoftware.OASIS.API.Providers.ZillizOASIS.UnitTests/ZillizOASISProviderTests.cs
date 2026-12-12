using Microsoft.VisualStudio.TestTools.UnitTesting;
using NextGenSoftware.OASIS.API.Core.Enums;
using Provider = global::NextGenSoftware.OASIS.API.Providers.ZillizOASIS.ZillizOASIS;

namespace NextGenSoftware.OASIS.API.Providers.ZillizOASIS.UnitTests;

/// <summary>Offline contract of ZillizOASIS: nothing here connects to a server.</summary>
[TestClass]
public class ZillizOASISProviderTests
{
    [TestMethod]
    public void IdentifiesItselfAndStartsInactive()
    {
        var provider = new Provider("https://zilliz.invalid", "key");
        Assert.AreEqual("ZillizOASIS", provider.ProviderName);
        Assert.AreEqual(ProviderType.ZillizOASIS, provider.ProviderType.Value);
        Assert.IsFalse(provider.IsProviderActivated);
    }
}
