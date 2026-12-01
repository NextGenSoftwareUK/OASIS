using System.Numerics;
using System.Threading.Tasks;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using NextGenSoftware.OASIS.API.Core.Enums;
using Provider = global::NextGenSoftware.OASIS.API.Providers.zkSyncOASIS.zkSyncOASIS;

namespace NextGenSoftware.OASIS.API.Providers.ZkSyncOASIS.UnitTests;

/// <summary>Offline contract of zkSyncOASIS: nothing here needs a chain; no request can leave the machine.</summary>
[TestClass]
public class ZkSyncOASISProviderTests
{
    private static Provider NewProvider() => new Provider("http://127.0.0.1:1",
        "0000000000000000000000000000000000000000000000000000000000000001",
        "0x0000000000000000000000000000000000000001", new BigInteger(300));

    [TestMethod]
    public void IdentifiesItself()
    {
        var provider = NewProvider();
        Assert.AreEqual("zkSyncOASIS", provider.ProviderName);
        Assert.AreEqual(ProviderType.ZkSyncOASIS, provider.ProviderType.Value);
        Assert.IsFalse(provider.IsProviderActivated);
    }

    [TestMethod]
    public async Task ActivationWithoutAReachableNodeReportsTheErrorAndStaysInactive()
    {
        var provider = NewProvider();
        var result = await provider.ActivateProviderAsync();
        Assert.IsTrue(result.IsError);
        Assert.IsFalse(provider.IsProviderActivated);
    }
}
