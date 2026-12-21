using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace NextGenSoftware.OASIS.API.Providers.SelfProtocolOASIS.IntegrationTests;

/// <summary>Calls the real Celo mainnet RPC (no key needed) to find the Self Identity Verification Hub. Never skipped.</summary>
[TestClass]
public class SelfProtocolOASISIntegrationTests
{
    [TestMethod, TestCategory("Integration")]
    public async Task Activate_finds_the_hub_contract_on_Celo_then_deactivates()
    {
        var provider = new SelfProtocolOASIS("oasis-integration-scope", "https://example.com/api/verify");
        var activated = await provider.ActivateProviderAsync();
        Assert.IsFalse(activated.IsError, activated.Message);
        Assert.IsTrue(activated.Result);
        Assert.IsTrue(provider.IsProviderActivated);
        var deactivated = await provider.DeActivateProviderAsync();
        Assert.IsFalse(deactivated.IsError, deactivated.Message);
        Assert.IsFalse(provider.IsProviderActivated);
    }
}
