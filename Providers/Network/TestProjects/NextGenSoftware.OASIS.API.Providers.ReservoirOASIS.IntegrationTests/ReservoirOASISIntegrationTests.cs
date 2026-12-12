using System;
using System.Linq;
using System.Threading.Tasks;
using NextGenSoftware.OASIS.API.Core.Holons;
using NextGenSoftware.OASIS.API.Providers.ReservoirOASIS;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace NextGenSoftware.OASIS.API.Providers.ReservoirOASIS.IntegrationTests;

/// <summary>Calls the real ReservoirOASIS endpoint. Environment variables: OASIS_RESERVOIR_API_KEY.</summary>
[TestClass]
public class ReservoirOASISIntegrationTests
{
    private static string TestName(string name) => name switch { _ => name };
    private static string Env(string name) => Environment.GetEnvironmentVariable(TestName(name)) is { Length: > 0 } v ? v : throw new AssertFailedException(TestName(name) + " must be set: this integration test calls the real endpoint and is never skipped.");

    private static async Task<ReservoirOASIS> ActivateAsync()
    {
        var provider = new ReservoirOASIS(Environment.GetEnvironmentVariable("OASIS_RESERVOIR_API_KEY") ?? "");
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
    public async Task LoadHolonAsync_reads_BAYC_1()
    {
        var provider = await ActivateAsync();
        try
        {
            var r = await provider.LoadHolonAsync("0xbc4ca0eda7647a8ab7c2061c2e118a18a936f13d:1");
            Assert.IsTrue(!r.IsError && r.Result != null && !string.IsNullOrEmpty(r.Result.MetaData["collection"]?.ToString()), r.IsError ? r.Message : "collection=" + r.Result.MetaData["collection"]);
        }
        finally { await provider.DeActivateProviderAsync(); }
    }

    [TestMethod, TestCategory("Integration")]
    public async Task LoadAvatarByProviderKeyAsync_reads_a_wallet_portfolio()
    {
        var provider = await ActivateAsync();
        try
        {
            var r = await provider.LoadAvatarByProviderKeyAsync("0xd8dA6BF26964aF9D7eEd9e10c53e8b96a6E1DbbE");
            Assert.IsTrue(!r.IsError && r.Result != null, r.IsError ? r.Message : "token_count=" + r.Result.MetaData["token_count"]);
        }
        finally { await provider.DeActivateProviderAsync(); }
    }
}
