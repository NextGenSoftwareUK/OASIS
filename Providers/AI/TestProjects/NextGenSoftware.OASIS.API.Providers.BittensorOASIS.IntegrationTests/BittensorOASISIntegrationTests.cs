using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace NextGenSoftware.OASIS.API.Providers.BittensorOASIS.IntegrationTests;

/// <summary>Calls the real BittensorOASIS against its real public endpoint (no key needed). Never skipped.</summary>
[TestClass]
public class BittensorOASISIntegrationTests
{
    private static async Task<BittensorOASIS> ActivateAsync()
    {
        var provider = new BittensorOASIS();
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
            var r = await provider.LoadAvatarByProviderKeyAsync("5GrwvaEF5zXb26Fz9rcQpDWS57CtERHpNehXCPcNoHGKutQY");
            Assert.IsFalse(r.IsError, r.Message);
        }
        finally { await provider.DeActivateProviderAsync(); }
    }
}
