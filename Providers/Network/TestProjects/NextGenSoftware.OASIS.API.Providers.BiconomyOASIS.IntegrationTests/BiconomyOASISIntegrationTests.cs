using System;
using System.Linq;
using System.Threading.Tasks;
using NextGenSoftware.OASIS.API.Core.Holons;
using NextGenSoftware.OASIS.API.Providers.BiconomyOASIS;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace NextGenSoftware.OASIS.API.Providers.BiconomyOASIS.IntegrationTests;

/// <summary>Calls the real BiconomyOASIS endpoint. Environment variables: OASIS_BICONOMY_URL.</summary>
[TestClass]
public class BiconomyOASISIntegrationTests
{
    private static string TestName(string name) => name switch { _ => name };
    private static string Env(string name) => Environment.GetEnvironmentVariable(TestName(name)) is { Length: > 0 } v ? v : throw new AssertFailedException(TestName(name) + " must be set: this integration test calls the real endpoint and is never skipped.");

    private static async Task<BiconomyOASIS> ActivateAsync()
    {
        var provider = new BiconomyOASIS(Environment.GetEnvironmentVariable("OASIS_BICONOMY_URL") ?? "https://bundler.biconomy.io");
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
    public async Task LoadHolonAsync_Guid_reports_no_record_store()
    {
        var provider = await ActivateAsync();
        try
        {
            var r = await provider.LoadHolonAsync(Guid.NewGuid());
            Assert.IsTrue(r.IsError && r.ErrorCode == "BICONOMYOASIS_NO_RECORD_STORE", r.Message);
        }
        finally { await provider.DeActivateProviderAsync(); }
    }
}
