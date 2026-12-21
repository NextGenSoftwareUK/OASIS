using Microsoft.VisualStudio.TestTools.UnitTesting;
using NextGenSoftware.OASIS.API.Core.Objects.Wallet.Requests;

namespace NextGenSoftware.OASIS.API.Providers.FhenixOASIS.IntegrationTests;

/// <summary>Real Fhenix calls. Keyless reads always run: the provider's default network RPC and the public CoFHE Task Manager
/// source (Ethereum Sepolia and Base Sepolia public RPCs). Storage activation needs OASIS_FHENIX_PRIVATE_KEY and
/// OASIS_FHENIX_CONTRACT_ADDRESS (optional OASIS_FHENIX_RPC_URL) and fails when they are missing.</summary>
[TestClass]
public sealed class FhenixOASISIntegrationTests
{
    private const string Wallet = "0x0000000000000000000000000000000000000000";

    private static string Required(string name)
    {
        var value = Environment.GetEnvironmentVariable(name);
        if (string.IsNullOrWhiteSpace(value)) Assert.Fail($"Set {name} to run this real Fhenix test.");
        return value;
    }

    [TestMethod]
    public async Task PublicNativeBalance_ReadsDefaultNetworkWithoutActivation()
    {
        var provider = new FhenixOASIS();
        var result = await provider.GetBalanceAsync(new GetWeb3WalletBalanceRequest { WalletAddress = Wallet });
        Assert.IsFalse(result.IsError, result.Message);
        Assert.IsTrue(result.IsLoaded);
        Assert.IsTrue(result.Result >= 0d);
        Assert.IsFalse(provider.IsProviderActivated);
    }

    [TestMethod]
    public async Task PublicTaskManagerSource_ReadsCoFheDeploymentsOnTestnets()
    {
        using var source = new FhenixPublicTaskManagerSource(new[] { "11155111", "84532" }, Guid.NewGuid());
        var activated = await source.ActivateQuerySourceAsync(default);
        Assert.IsFalse(activated.IsError, activated.Message + " " + activated.Exception);
        var rows = await source.LoadAllHolonsAsync();
        Assert.IsFalse(rows.IsError, rows.Message);
        Assert.AreEqual(2, rows.Result.Count());
        foreach (var row in rows.Result)
            StringAssert.StartsWith(row.MetaData["FhenixTaskManagerAddress"]?.ToString(), "0x");
    }

    [TestMethod]
    public async Task Activate_WithConfiguredKeyAndContract_ThenLoadsStorage()
    {
        var provider = new FhenixOASIS(Environment.GetEnvironmentVariable("OASIS_FHENIX_RPC_URL") is { Length: > 0 } rpc ? rpc : "https://api.helium.fhenix.zone",
            Required("OASIS_FHENIX_PRIVATE_KEY"), Required("OASIS_FHENIX_CONTRACT_ADDRESS"));
        var activated = await provider.ActivateProviderAsync();
        Assert.IsFalse(activated.IsError, activated.Message);
        Assert.IsTrue(provider.IsProviderActivated);
        var holons = await provider.LoadAllHolonsAsync(loadChildren: false);
        Assert.IsFalse(holons.IsError, holons.Message);
        var deactivated = await provider.DeActivateProviderAsync();
        Assert.IsFalse(deactivated.IsError, deactivated.Message);
        Assert.IsFalse(provider.IsProviderActivated);
    }
}
