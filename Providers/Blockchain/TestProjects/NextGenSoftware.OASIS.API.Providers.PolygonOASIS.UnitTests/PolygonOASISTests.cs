using System.Threading.Tasks;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using NextGenSoftware.OASIS.API.Core.Enums;
using NextGenSoftware.OASIS.API.Providers.PolygonOASIS;

namespace NextGenSoftware.OASIS.API.Providers.PolygonOASIS.UnitTests;

/// <summary>Offline contract of PolygonOASIS: nothing here needs a chain; no request can leave the machine.</summary>
[TestClass]
public class PolygonOASISTests
{
    private static PolygonOASIS Provider() => new PolygonOASIS("http://127.0.0.1:1",
        "0000000000000000000000000000000000000000000000000000000000000001",
        "0x0000000000000000000000000000000000000001");

    [TestMethod]
    public void IdentifiesItself()
    {
        var provider = Provider();
        Assert.AreEqual("PolygonOASIS", provider.ProviderName);
        Assert.AreEqual(ProviderType.PolygonOASIS, provider.ProviderType.Value);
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
