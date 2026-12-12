using System.Numerics;
using System.Threading.Tasks;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using NextGenSoftware.OASIS.API.Core.Enums;
using NextGenSoftware.OASIS.API.Providers.EthereumOASIS;

namespace NextGenSoftware.OASIS.API.Providers.EthereumOASIS.UnitTests;

/// <summary>Offline contract of EthereumOASIS: nothing here needs a chain; no request can leave the machine.</summary>
[TestClass]
public class EthereumOASISTests
{
    private static EthereumOASIS Provider() => new EthereumOASIS("http://127.0.0.1:1",
        "0000000000000000000000000000000000000000000000000000000000000001", new BigInteger(11155111),
        "0x0000000000000000000000000000000000000001");

    [TestMethod]
    public void IdentifiesItself()
    {
        var provider = Provider();
        Assert.AreEqual("EthereumOASIS", provider.ProviderName);
        Assert.AreEqual(ProviderType.EthereumOASIS, provider.ProviderType.Value);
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
