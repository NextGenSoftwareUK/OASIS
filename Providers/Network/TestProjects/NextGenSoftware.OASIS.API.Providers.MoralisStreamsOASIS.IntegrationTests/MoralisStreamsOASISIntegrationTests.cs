using System;
using System.Linq;
using System.Threading.Tasks;
using NextGenSoftware.OASIS.API.Core.Holons;
using NextGenSoftware.OASIS.API.Providers.MoralisStreamsOASIS;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace NextGenSoftware.OASIS.API.Providers.MoralisStreamsOASIS.IntegrationTests;

/// <summary>Calls the real MoralisStreamsOASIS endpoint. Environment variables: OASIS_MORALISSTREAMS_API_KEY (required).</summary>
[TestClass]
public class MoralisStreamsOASISIntegrationTests
{
    private static string TestName(string name) => name switch { _ => name };
    private static string Env(string name) => Environment.GetEnvironmentVariable(TestName(name)) is { Length: > 0 } v ? v : throw new AssertFailedException(TestName(name) + " must be set: this integration test calls the real endpoint and is never skipped.");

    private static async Task<MoralisStreamsOASIS> ActivateAsync()
    {
        var provider = new MoralisStreamsOASIS(Env("OASIS_MORALISSTREAMS_API_KEY"));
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
    public async Task LoadAvatarByProviderKeyAsync_lists_the_account_streams()
    {
        var provider = await ActivateAsync();
        try
        {
            var r = await provider.LoadAvatarByProviderKeyAsync("oasis-harness");
            Assert.IsTrue(!r.IsError && r.Result != null && r.Result.MetaData.ContainsKey("stream_count"), r.IsError ? r.Message : "stream_count=" + r.Result.MetaData["stream_count"]);
        }
        finally { await provider.DeActivateProviderAsync(); }
    }

    [TestMethod, TestCategory("Integration")]
    public async Task LoadAllHolonsAsync_lists_streams()
    {
        var provider = await ActivateAsync();
        try
        {
            var r = await provider.LoadAllHolonsAsync();
            Assert.IsTrue(!r.IsError && r.Result != null, r.IsError ? r.Message : "streams=" + r.Result.Count());
        }
        finally { await provider.DeActivateProviderAsync(); }
    }
}
