using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace NextGenSoftware.OASIS.API.Providers.TheSandboxOASIS.IntegrationTests;

/// <summary>Calls the real TheSandboxOASIS against its real public endpoint (no key needed). Never skipped.</summary>
[TestClass]
public class TheSandboxOASISIntegrationTests
{
    private static async Task<TheSandboxOASIS> ActivateAsync()
    {
        var provider = new TheSandboxOASIS();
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
}
