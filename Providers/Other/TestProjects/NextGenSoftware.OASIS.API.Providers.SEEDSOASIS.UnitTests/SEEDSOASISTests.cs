using Microsoft.VisualStudio.TestTools.UnitTesting;
using NextGenSoftware.OASIS.API.Core.Enums;
using Provider = global::NextGenSoftware.OASIS.API.Providers.SEEDSOASIS.SEEDSOASIS;

namespace NextGenSoftware.OASIS.API.Providers.SEEDSOASIS.UnitTests;

/// <summary>Offline contract of SEEDSOASIS: nothing here can leave the machine.</summary>
[TestClass]
public class SEEDSOASISProviderTests
{
    [TestMethod]
    public void IdentifiesItselfAndStartsInactive()
    {
        var provider = new Provider(new global::NextGenSoftware.OASIS.API.Providers.TelosOASIS.TelosOASIS("http://127.0.0.1:1", "account", "1", "pk"));
        Assert.AreEqual("SEEDSOASIS", provider.ProviderName);
        Assert.AreEqual(ProviderType.SEEDSOASIS, provider.ProviderType.Value);
        Assert.IsFalse(provider.IsProviderActivated);
    }
}
