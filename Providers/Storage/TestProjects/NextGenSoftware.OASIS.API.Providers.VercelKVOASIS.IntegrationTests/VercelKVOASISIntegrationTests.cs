using Microsoft.VisualStudio.TestTools.UnitTesting;
using NextGenSoftware.OASIS.API.Core.Enums;
using NextGenSoftware.OASIS.API.Core.Holons;

namespace NextGenSoftware.OASIS.API.Providers.VercelKVOASIS.IntegrationTests;

/// <summary>Round-trips a holon through the real VercelKVOASIS backend. Required environment variables: OASIS_VERCELKV_REST_URL, OASIS_VERCELKV_REST_TOKEN.
/// Fails (never skips) when one is missing.</summary>
[TestClass]
public class VercelKVOASISIntegrationTests
{
    private static string E(string name) => Environment.GetEnvironmentVariable(name) is { Length: > 0 } v ? v : throw new AssertFailedException(name + " must be set: this integration test calls the real backend and is never skipped.");

    [TestMethod, TestCategory("Integration")]
    public async Task Holon_round_trip()
    {
        var provider = new VercelKVOASIS(E("OASIS_VERCELKV_REST_URL"), E("OASIS_VERCELKV_REST_TOKEN"));
        var activated = await provider.ActivateProviderAsync();
        Assert.IsFalse(activated.IsError, activated.Message);
        try
        {
            var holon = new Holon { Id = Guid.NewGuid(), Name = "oasis-it-" + Guid.NewGuid().ToString("N"), HolonType = HolonType.Holon };
            var saved = await provider.SaveHolonAsync(holon);
            Assert.IsFalse(saved.IsError, saved.Message);
            var loaded = await provider.LoadHolonAsync(holon.Id);
            Assert.IsFalse(loaded.IsError, loaded.Message);
            Assert.AreEqual(holon.Id, loaded.Result.Id);
            var deleted = await provider.DeleteHolonAsync(holon.Id);
            Assert.IsFalse(deleted.IsError, deleted.Message);
        }
        finally { await provider.DeActivateProviderAsync(); }
    }
}
