using Microsoft.VisualStudio.TestTools.UnitTesting;
using NextGenSoftware.OASIS.API.Core.Enums;
using Provider = global::NextGenSoftware.OASIS.API.Providers.OrionProtocolOASIS.OrionProtocolOASIS;

namespace NextGenSoftware.OASIS.API.Providers.OrionProtocolOASIS.UnitTests;

/// <summary>Offline contract of OrionProtocolOASIS: nothing here can leave the machine.</summary>
[TestClass]
public class OrionProtocolOASISProviderTests
{
    [TestMethod]
    public void IdentifiesItselfAndStartsInactive()
    {
        var provider = new Provider("https://orion.invalid/api/v1/");
        Assert.AreEqual("OrionProtocolOASIS", provider.ProviderName);
        Assert.AreEqual(ProviderType.OrionProtocolOASIS, provider.ProviderType.Value);
        Assert.IsFalse(provider.IsProviderActivated);
    }
}
