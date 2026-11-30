using Microsoft.VisualStudio.TestTools.UnitTesting;
using NextGenSoftware.OASIS.API.Core.Enums;
using NextGenSoftware.OASIS.API.Providers.PinataOASIS;

namespace NextGenSoftware.OASIS.API.Providers.PinataOASIS.UnitTests;

/// <summary>Offline contract of PinataOASIS: nothing here calls Pinata.</summary>
[TestClass]
public class PinataOASISProviderTests
{
    [TestMethod]
    public void IdentifiesItselfAndStartsInactive()
    {
        var provider = new PinataOASIS("https://pinata.invalid", "key", "secret", "jwt", "https://gateway.invalid");
        Assert.AreEqual("PinataOASIS", provider.ProviderName);
        Assert.AreEqual(ProviderType.PinataOASIS, provider.ProviderType.Value);
        Assert.IsFalse(provider.IsProviderActivated);
    }
}
