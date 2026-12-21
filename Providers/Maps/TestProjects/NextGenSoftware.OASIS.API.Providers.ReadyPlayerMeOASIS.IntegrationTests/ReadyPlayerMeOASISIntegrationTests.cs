using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace NextGenSoftware.OASIS.API.Providers.ReadyPlayerMeOASIS.IntegrationTests;

/// <summary>Calls the real ReadyPlayerMeOASIS against its real public endpoint (no key needed). Never skipped.</summary>
[TestClass]
public class ReadyPlayerMeOASISIntegrationTests
{
    private static async Task<ReadyPlayerMeOASIS> ActivateAsync()
    {
        var provider = new ReadyPlayerMeOASIS();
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
