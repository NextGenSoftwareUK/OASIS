using Microsoft.VisualStudio.TestTools.UnitTesting;
using NextGenSoftware.OASIS.API.Core.Enums;
using Provider = global::NextGenSoftware.OASIS.API.Providers.XataOASIS.XataOASIS;

namespace NextGenSoftware.OASIS.API.Providers.XataOASIS.UnitTests;

/// <summary>Offline contract of XataOASIS: nothing here connects to a server.</summary>
[TestClass]
public class XataOASISProviderTests
{
    [TestMethod]
    public void IdentifiesItselfAndStartsInactive()
    {
        var provider = new Provider("https://xata.invalid/db/other:main", "key");
        Assert.AreEqual("XataOASIS", provider.ProviderName);
        Assert.AreEqual(ProviderType.XataOASIS, provider.ProviderType.Value);
        Assert.IsFalse(provider.IsProviderActivated);
    }
}
