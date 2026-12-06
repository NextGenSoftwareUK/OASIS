using Microsoft.VisualStudio.TestTools.UnitTesting;
using NextGenSoftware.OASIS.API.Core.Holons;
using NextGenSoftware.OASIS.API.Core.Interfaces;

namespace NextGenSoftware.OASIS.API.Providers.WakuOASIS.IntegrationTests;

/// <summary>Publishes holons to a real nwaku node started by the CI job (OASIS_WAKU_REST, loopback).</summary>
[TestClass, DoNotParallelize]
public sealed class WakuPublishE2ETests
{
    private static string Node()
    {
        var url = Environment.GetEnvironmentVariable("OASIS_WAKU_REST");
        if (string.IsNullOrWhiteSpace(url))
        {
            Assert.AreNotEqual("true", Environment.GetEnvironmentVariable("GITHUB_ACTIONS"), "The CI job must start the nwaku fixture.");
            Assert.Inconclusive("Requires the nwaku CI fixture.");
        }
        Assert.IsTrue(new Uri(url!).IsLoopback);
        return url!;
    }

    [TestMethod]
    public async Task SaveHolonsPublishesEveryHolonToTheNode()
    {
        var provider = new WakuOASIS(Node());
        Assert.IsFalse((await provider.ActivateProviderAsync()).IsError);
        var holons = new List<IHolon> { new Holon { Name = "waku-e2e-1" }, new Holon { Name = "waku-e2e-2" } };
        var result = await provider.SaveHolonsAsync(holons);
        Assert.IsFalse(result.IsError, result.Message);
        Assert.AreEqual(2, result.Result.Count());
    }
}
