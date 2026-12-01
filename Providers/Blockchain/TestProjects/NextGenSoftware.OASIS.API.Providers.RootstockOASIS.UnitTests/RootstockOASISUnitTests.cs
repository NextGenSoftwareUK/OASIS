using System.Threading.Tasks;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using NextGenSoftware.OASIS.API.Core.Enums;
using NextGenSoftware.OASIS.API.Providers.RootstockOASIS;

namespace NextGenSoftware.OASIS.API.Providers.RootstockOASIS.UnitTests;

/// <summary>Offline contract of RootstockOASIS: nothing here needs a chain; no request can leave the machine.</summary>
[TestClass]
public class RootstockOASISProviderTests
{
    private static RootstockOASIS Provider() => new RootstockOASIS("http://127.0.0.1:1",
        "0000000000000000000000000000000000000000000000000000000000000001",
        "0x0000000000000000000000000000000000000001");

    [TestMethod]
    public void IdentifiesItself()
    {
        var provider = Provider();
        Assert.AreEqual("RootstockOASIS", provider.ProviderName);
        Assert.AreEqual(ProviderType.RootstockOASIS, provider.ProviderType.Value);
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
