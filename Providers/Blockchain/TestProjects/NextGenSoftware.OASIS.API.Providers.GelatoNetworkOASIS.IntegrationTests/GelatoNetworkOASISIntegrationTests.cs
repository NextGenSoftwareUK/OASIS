using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace NextGenSoftware.OASIS.API.Providers.GelatoNetworkOASIS.IntegrationTests;

/// <summary>Real calls to the public Gelato relay API (default https://api.gelato.digital, override with
/// OASIS_GELATONETWORK_RELAY_URL). Activation and the conversion-rate read are keyless and always run; the task status read
/// needs OASIS_GELATONETWORK_TASK_ID (an existing relay task) and fails when it is missing.</summary>
[TestClass]
public sealed class GelatoNetworkOASISIntegrationTests
{
    private static GelatoNetworkOASIS NewProvider()
        => new("", Environment.GetEnvironmentVariable("OASIS_GELATONETWORK_RELAY_URL") is { Length: > 0 } url ? url : "https://api.gelato.digital");

    private static async Task<GelatoNetworkOASIS> ActivatedAsync()
    {
        var provider = NewProvider();
        var activated = await provider.ActivateProviderAsync();
        Assert.IsFalse(activated.IsError, activated.Message);
        Assert.IsTrue(provider.IsProviderActivated);
        return provider;
    }

    [TestMethod]
    public async Task Activate_ThenDeactivate()
    {
        var provider = await ActivatedAsync();
        var deactivated = await provider.DeActivateProviderAsync();
        Assert.IsFalse(deactivated.IsError);
        Assert.IsFalse(provider.IsProviderActivated);
    }

    [TestMethod]
    public async Task LoadAvatarByProviderKey_ReadsRealConversionRate()
    {
        var provider = await ActivatedAsync();
        var avatar = await provider.LoadAvatarByProviderKeyAsync("0x0000000000000000000000000000000000000000");
        Assert.IsFalse(avatar.IsError, avatar.Message);
        Assert.IsTrue(double.Parse(avatar.Result.MetaData["conversion_rate"].ToString(), System.Globalization.CultureInfo.InvariantCulture) > 0);
    }

    [TestMethod]
    public async Task LoadHolon_ReadsConfiguredTaskStatus()
    {
        var taskId = Environment.GetEnvironmentVariable("OASIS_GELATONETWORK_TASK_ID");
        if (string.IsNullOrWhiteSpace(taskId)) Assert.Fail("Set OASIS_GELATONETWORK_TASK_ID to an existing Gelato relay task ID.");
        var provider = await ActivatedAsync();
        var task = await provider.LoadHolonAsync(taskId);
        Assert.IsFalse(task.IsError, task.Message);
        Assert.IsFalse(string.IsNullOrEmpty(task.Result.MetaData["task_state"]?.ToString()));
    }
}
