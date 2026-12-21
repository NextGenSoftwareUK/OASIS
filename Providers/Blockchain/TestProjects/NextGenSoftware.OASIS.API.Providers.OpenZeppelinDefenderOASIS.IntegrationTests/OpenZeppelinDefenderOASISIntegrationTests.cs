using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace NextGenSoftware.OASIS.API.Providers.OpenZeppelinDefenderOASIS.IntegrationTests;

/// <summary>Real calls to the OpenZeppelin Defender API. Defender needs a team key: set OASIS_OPENZEPPELINDEFENDER_API_KEY and
/// OASIS_OPENZEPPELINDEFENDER_API_SECRET (optional OASIS_OPENZEPPELINDEFENDER_BASE_URL); the tests fail when they are missing.</summary>
[TestClass]
public sealed class OpenZeppelinDefenderOASISIntegrationTests
{
    private static string Required(string name)
    {
        var value = Environment.GetEnvironmentVariable(name);
        if (string.IsNullOrWhiteSpace(value)) Assert.Fail($"Set {name} to run this real OpenZeppelin Defender test.");
        return value;
    }

    private static OpenZeppelinDefenderOASIS NewProvider()
        => new(Required("OASIS_OPENZEPPELINDEFENDER_API_KEY"), Required("OASIS_OPENZEPPELINDEFENDER_API_SECRET"),
            Environment.GetEnvironmentVariable("OASIS_OPENZEPPELINDEFENDER_BASE_URL") is { Length: > 0 } url ? url : "https://defender-api.openzeppelin.com");

    [TestMethod]
    public async Task Activate_ListsAutotasks_ThenDeactivates()
    {
        var provider = NewProvider();
        var activated = await provider.ActivateProviderAsync();
        Assert.IsFalse(activated.IsError, activated.Message);
        Assert.IsTrue(provider.IsProviderActivated);
        var deactivated = await provider.DeActivateProviderAsync();
        Assert.IsFalse(deactivated.IsError);
        Assert.IsFalse(provider.IsProviderActivated);
    }

    [TestMethod]
    public async Task StorageReads_OnActivatedProvider_FailExplicitly()
    {
        var provider = NewProvider();
        var activated = await provider.ActivateProviderAsync();
        Assert.IsFalse(activated.IsError, activated.Message);
        var holons = await provider.LoadAllHolonsAsync();
        Assert.IsTrue(holons.IsError);
        Assert.IsNull(holons.Result);
    }
}
