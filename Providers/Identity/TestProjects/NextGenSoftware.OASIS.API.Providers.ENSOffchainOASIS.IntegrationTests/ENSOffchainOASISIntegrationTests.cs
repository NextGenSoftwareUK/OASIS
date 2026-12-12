using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace NextGenSoftware.OASIS.API.Providers.ENSOffchainOASIS.IntegrationTests;

/// <summary>Calls the real ENSOffchainOASIS against its real public endpoint (no key needed). Never skipped.</summary>
[TestClass]
public class ENSOffchainOASISIntegrationTests
{
    private static async Task<ENSOffchainOASIS> ActivateAsync()
    {
        var provider = new ENSOffchainOASIS();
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
            var r = await provider.LoadAvatarByProviderKeyAsync("vitalik.eth");
            Assert.IsFalse(r.IsError, r.Message);
        }
        finally { await provider.DeActivateProviderAsync(); }
    }
}
