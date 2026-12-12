using System.Threading.Tasks;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using NextGenSoftware.OASIS.API.Core.Enums;
using NextGenSoftware.OASIS.API.Providers.TelosOASIS;

namespace NextGenSoftware.OASIS.API.Providers.TelosOASIS.UnitTests;

/// <summary>Offline contract of TelosOASIS: nothing here needs a chain; no request can leave the machine.</summary>
[TestClass]
public class TelosOASISTests
{
    private static TelosOASIS Provider() => new TelosOASIS("http://127.0.0.1:1", "account", "1", "pk");

    [TestMethod]
    public void IdentifiesItself()
    {
        var provider = Provider();
        Assert.AreEqual("TelosOASIS", provider.ProviderName);
        Assert.AreEqual(ProviderType.TelosOASIS, provider.ProviderType.Value);
        Assert.IsFalse(provider.IsProviderActivated);
    }

    [TestMethod]
    public async Task ActivationWithoutAReachableNodeReportsTheErrorAndStaysInactive()
    {
        var provider = Provider();
        var result = await provider.ActivateProviderAsync();
        Assert.IsTrue(result.IsError);
        Assert.IsFalse(provider.IsProviderActivated);
    }
}
