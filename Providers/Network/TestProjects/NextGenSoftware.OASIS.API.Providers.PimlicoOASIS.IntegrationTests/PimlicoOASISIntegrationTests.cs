using System;
using System.Linq;
using System.Threading.Tasks;
using NextGenSoftware.OASIS.API.Core.Holons;
using NextGenSoftware.OASIS.API.Providers.PimlicoOASIS;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace NextGenSoftware.OASIS.API.Providers.PimlicoOASIS.IntegrationTests;

/// <summary>Calls the real PimlicoOASIS endpoint. Environment variables: PIMLICO_API_KEY (required), OASIS_PIMLICO_URL, OASIS_PIMLICO_CHAIN_ID.</summary>
[TestClass]
public class PimlicoOASISIntegrationTests
{
    private static string TestName(string name) => name switch { "OASIS_PIMLICO_API_KEY" => "PIMLICO_API_KEY", _ => name };
    private static string Env(string name) => Environment.GetEnvironmentVariable(TestName(name)) is { Length: > 0 } v ? v : throw new AssertFailedException(TestName(name) + " must be set: this integration test calls the real endpoint and is never skipped.");

    private static async Task<PimlicoOASIS> ActivateAsync()
    {
        var provider = new PimlicoOASIS(Environment.GetEnvironmentVariable("OASIS_PIMLICO_URL") ?? "https://api.pimlico.io", Env("OASIS_PIMLICO_API_KEY"), long.Parse(Environment.GetEnvironmentVariable("OASIS_PIMLICO_CHAIN_ID") ?? "1"));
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
            Assert.IsTrue(r.IsError && r.ErrorCode == "PIMLICOOASIS_NO_RECORD_STORE", r.Message);
        }
        finally { await provider.DeActivateProviderAsync(); }
    }
}
