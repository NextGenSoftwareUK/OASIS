using Microsoft.VisualStudio.TestTools.UnitTesting;
using NextGenSoftware.OASIS.API.Core.Enums;
using Provider = global::NextGenSoftware.OASIS.API.Providers.RedshiftOASIS.RedshiftOASIS;

namespace NextGenSoftware.OASIS.API.Providers.RedshiftOASIS.UnitTests;

/// <summary>Offline contract of RedshiftOASIS: nothing here connects to a server.</summary>
[TestClass]
public class RedshiftOASISProviderTests
{
    [TestMethod]
    public void IdentifiesItselfAndStartsInactive()
    {
        var provider = new Provider("Host=127.0.0.1;Port=1;Database=d;Username=u;Password=p");
        Assert.AreEqual("RedshiftOASIS", provider.ProviderName);
        Assert.AreEqual(ProviderType.RedshiftOASIS, provider.ProviderType.Value);
        Assert.IsFalse(provider.IsProviderActivated);
    }
}
