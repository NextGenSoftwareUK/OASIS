using System;
using System.Linq;
using System.Threading.Tasks;
using NextGenSoftware.OASIS.API.Core.Holons;
using NextGenSoftware.OASIS.API.Providers.TenderlyOASIS;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace NextGenSoftware.OASIS.API.Providers.TenderlyOASIS.IntegrationTests;

/// <summary>Calls the real TenderlyOASIS endpoint. Environment variables: OASIS_TENDERLY_ACCESS_KEY (required), OASIS_TENDERLY_ACCOUNT, OASIS_TENDERLY_PROJECT.</summary>
[TestClass]
public class TenderlyOASISIntegrationTests
{
    private static string TestName(string name) => name switch { _ => name };
    private static string Env(string name) => Environment.GetEnvironmentVariable(TestName(name)) is { Length: > 0 } v ? v : throw new AssertFailedException(TestName(name) + " must be set: this integration test calls the real endpoint and is never skipped.");

    private static async Task<TenderlyOASIS> ActivateAsync()
    {
        var provider = new TenderlyOASIS(Env("OASIS_TENDERLY_ACCESS_KEY"), Environment.GetEnvironmentVariable("OASIS_TENDERLY_ACCOUNT") ?? "", Environment.GetEnvironmentVariable("OASIS_TENDERLY_PROJECT") ?? "");
        var activated = await provider.ActivateProviderAsync();
        Assert.IsFalse(activated.IsError, activated.Message);
        Assert.IsTrue(activated.Result, activated.Message);
        return provider;
    }

    [TestMethod, TestCategory("Integration")]
    public async Task ActivateAndDeactivate()
    {
        var provider = await ActivateAsync();
        var deactivated = await provider.DeActivateProviderAsync();
        Assert.IsFalse(deactivated.IsError, deactivated.Message);
        Assert.IsTrue(deactivated.Result);
    }

    [TestMethod, TestCategory("Integration")]
    public async Task LoadAvatarByProviderKeyAsync_lists_contracts_for_an_address()
    {
        var provider = await ActivateAsync();
        try
        {
            var r = await provider.LoadAvatarByProviderKeyAsync("0xd8dA6BF26964aF9D7eEd9e10c53e8b96a6E1DbbE");
            Assert.IsTrue(!r.IsError && r.Result != null, r.IsError ? r.Message : "contract_count=" + r.Result.MetaData["contract_count"]);
        }
        finally { await provider.DeActivateProviderAsync(); }
    }

    [TestMethod, TestCategory("Integration")]
    public async Task LoadHolonAsync_Guid_is_honestly_unsupported()
    {
        var provider = await ActivateAsync();
        try
        {
            var r = await provider.LoadHolonAsync(Guid.NewGuid());
            Assert.IsTrue(r.IsError, r.Message);
        }
        finally { await provider.DeActivateProviderAsync(); }
    }
}
