using System;
using System.Threading.Tasks;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using NextGenSoftware.OASIS.API.Core.Enums;
using NextGenSoftware.OASIS.API.Providers.ScrollOASIS;

namespace NextGenSoftware.OASIS.API.Providers.ScrollOASIS.UnitTests;

/// <summary>Offline contract of ScrollOASIS: nothing here needs a chain; no request can leave the machine.</summary>
[TestClass]
public class ScrollOASISProviderTests
{
    private static ScrollOASIS Provider() => new ScrollOASIS("http://127.0.0.1:1",
        "0000000000000000000000000000000000000000000000000000000000000001",
        "0x0000000000000000000000000000000000000001");

    [TestMethod]
    public void IdentifiesItselfAsAStorageAndNetworkProvider()
    {
        var provider = Provider();
        Assert.AreEqual("ScrollOASIS", provider.ProviderName);
        Assert.IsTrue(!string.IsNullOrWhiteSpace(provider.ProviderDescription));
        Assert.AreEqual(ProviderType.ScrollOASIS, provider.ProviderType.Value);
        Assert.AreEqual(ProviderCategory.StorageAndNetwork, provider.ProviderCategory.Value);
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
