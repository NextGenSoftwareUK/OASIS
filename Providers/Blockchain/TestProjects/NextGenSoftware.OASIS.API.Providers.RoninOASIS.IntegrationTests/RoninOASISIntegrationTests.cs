using Microsoft.VisualStudio.TestTools.UnitTesting;
using NextGenSoftware.OASIS.API.Core.Objects.Wallet.Requests;

namespace NextGenSoftware.OASIS.API.Providers.RoninOASIS.IntegrationTests;

/// <summary>Real Ronin mainnet calls through the public RPC. Keyless reads always run; storage activation needs
/// OASIS_RONIN_PRIVATE_KEY and OASIS_RONIN_CONTRACT_ADDRESS (optional OASIS_RONIN_RPC_URL) and fails when they are missing.</summary>
[TestClass]
public sealed class RoninOASISIntegrationTests
{
    private const string Rpc = "https://api.roninchain.com/rpc";
    private const string Wallet = "0xe514d9deb7966c8be0ca922de8a064264ea6bcd4"; // WRON contract

    private static string Required(string name)
    {
        var value = Environment.GetEnvironmentVariable(name);
        if (string.IsNullOrWhiteSpace(value)) Assert.Fail($"Set {name} to run this real Ronin test.");
        return value;
    }

    [TestMethod]
    public async Task PublicNativeBalance_ReadsMainnetWithoutActivation()
    {
        var provider = new RoninOASIS(Rpc);
        var result = await provider.GetBalanceAsync(new GetWeb3WalletBalanceRequest { WalletAddress = Wallet });
        Assert.IsFalse(result.IsError, result.Message);
        Assert.IsTrue(result.IsLoaded);
        Assert.IsTrue(result.Result >= 0d);
        Assert.IsFalse(provider.IsProviderActivated);
    }

    [TestMethod]
    public async Task PublicAccountMetadataSource_ActivatesAndReadsFinalizedBalance()
    {
        using var client = new HttpClient();
        using var source = new RoninPublicAccountMetadataSource(client, new Uri(Rpc + "/"), "0x7e4", new[] { Wallet }, Guid.NewGuid());
        var activated = await source.ActivateQuerySourceAsync(default);
        Assert.IsFalse(activated.IsError, activated.Message + " " + activated.Exception);
        var rows = await source.LoadAllHolonsAsync();
        Assert.IsFalse(rows.IsError, rows.Message);
        var row = rows.Result.Single();
        Assert.AreEqual(Wallet, row.MetaData[RoninPublicAccountMetadataSource.AddressMetadata]?.ToString());
    }

    [TestMethod]
    public async Task Activate_WithConfiguredKeyAndContract_ThenLoadsStorage()
    {
        var provider = new RoninOASIS(Environment.GetEnvironmentVariable("OASIS_RONIN_RPC_URL") is { Length: > 0 } rpc ? rpc : Rpc,
            Required("OASIS_RONIN_PRIVATE_KEY"), Required("OASIS_RONIN_CONTRACT_ADDRESS"));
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
