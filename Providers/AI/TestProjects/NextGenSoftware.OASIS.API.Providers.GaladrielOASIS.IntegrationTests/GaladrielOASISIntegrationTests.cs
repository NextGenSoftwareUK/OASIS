using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace NextGenSoftware.OASIS.API.Providers.GaladrielOASIS.IntegrationTests;

/// <summary>Calls the real GaladrielOASIS against its real public endpoint (no key needed). Never skipped.</summary>
[TestClass]
public class GaladrielOASISIntegrationTests
{
    private static async Task<GaladrielOASIS> ActivateAsync()
    {
        var provider = new GaladrielOASIS();
        var activated = await provider.ActivateProviderAsync();
        Assert.IsFalse(activated.IsError, activated.Message);
        Assert.IsTrue(activated.Result, activated.Message);
        Assert.IsTrue(provider.IsProviderActivated);
        return provider;
    }

    [TestMethod, TestCategory("Integration")]
    public async Task ActivateAndDeactivate()
    {
        var provider = await ActivateAsync();
        var deactivated = await provider.DeActivateProviderAsync();
        Assert.IsFalse(deactivated.IsError, deactivated.Message);
        Assert.IsTrue(deactivated.Result);
        Assert.IsFalse(provider.IsProviderActivated);
    }

    [TestMethod, TestCategory("Integration")]
    public async Task Read1_LoadAvatarByProviderKeyAsync()
    {
        var provider = await ActivateAsync();
        try
        {
            var r = await provider.LoadAvatarByProviderKeyAsync("0xd8dA6BF26964aF9D7eEd9e03E53415D37aA96045");
            Assert.IsFalse(r.IsError, r.Message);
        }
        finally { await provider.DeActivateProviderAsync(); }
    }
}
