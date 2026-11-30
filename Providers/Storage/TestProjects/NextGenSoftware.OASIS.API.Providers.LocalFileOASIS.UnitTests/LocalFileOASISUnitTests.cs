using Microsoft.VisualStudio.TestTools.UnitTesting;
using NextGenSoftware.OASIS.API.Core.Enums;
using Provider = global::NextGenSoftware.OASIS.API.Providers.LocalFileOASIS.LocalFileOASIS;

namespace NextGenSoftware.OASIS.API.Providers.LocalFileOASIS.UnitTests;

/// <summary>Offline contract of LocalFileOASIS: nothing here connects to a server or writes a file.</summary>
[TestClass]
public class LocalFileOASISProviderTests
{
    [TestMethod]
    public void IdentifiesItselfAndStartsInactive()
    {
        var provider = new Provider("unused.json", System.IO.Path.GetTempPath());
        Assert.AreEqual("LocalFileOASIS", provider.ProviderName);
        Assert.AreEqual(ProviderType.LocalFileOASIS, provider.ProviderType.Value);
        Assert.IsFalse(provider.IsProviderActivated);
    }
}
