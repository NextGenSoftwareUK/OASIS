using Microsoft.VisualStudio.TestTools.UnitTesting;
using NextGenSoftware.OASIS.API.Core.Enums;
using Provider = global::NextGenSoftware.OASIS.API.Providers.PLANOASIS.PLANOASIS;

namespace NextGenSoftware.OASIS.API.Providers.PLANOASIS.UnitTests;

/// <summary>Offline contract of PLANOASIS: nothing here can leave the machine.</summary>
[TestClass]
public class PLANOASISProviderTests
{
    [TestMethod]
    public void IdentifiesItselfAndStartsInactive()
    {
        var provider = new Provider("https://plan.invalid/v1", "key");
        Assert.AreEqual("PLANOASIS", provider.ProviderName);
        Assert.AreEqual(ProviderType.PLANOASIS, provider.ProviderType.Value);
        Assert.IsFalse(provider.IsProviderActivated);
    }
}
