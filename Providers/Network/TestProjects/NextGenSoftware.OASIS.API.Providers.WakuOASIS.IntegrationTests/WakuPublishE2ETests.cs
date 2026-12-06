using Microsoft.VisualStudio.TestTools.UnitTesting;
using NextGenSoftware.OASIS.API.Core.Holons;
using NextGenSoftware.OASIS.API.Core.Enums;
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

    [TestMethod]
    public async Task PublishedHolonIsFoundByMetaDataCreatorExportAndLocation()
    {
        var provider = new WakuOASIS(Node());
        Assert.IsFalse((await provider.ActivateProviderAsync()).IsError);
        var avatarId = Guid.NewGuid();
        var marker = Guid.NewGuid().ToString("N");
        var holon = new Holon { Id = Guid.NewGuid(), Name = "waku-query-" + marker, CreatedByAvatarId = avatarId };
        holon.MetaData["marker"] = marker;
        holon.MetaData["Latitude"] = "51.5";
        holon.MetaData["Longitude"] = "-0.12";
        Assert.IsFalse((await provider.SaveHolonAsync(holon)).IsError);

        IHolon? Find(IEnumerable<IHolon>? list) => list?.FirstOrDefault(h => h.Id == holon.Id);
        // The store archives asynchronously; retry the reads for a few seconds.
        for (var attempt = 0; attempt < 20; attempt++)
        {
            var byMeta = await provider.LoadHolonsByMetaDataAsync("marker", marker);
            if (!byMeta.IsError && Find(byMeta.Result) != null) break;
            await Task.Delay(500);
        }
        var meta = await provider.LoadHolonsByMetaDataAsync("marker", marker);
        Assert.IsFalse(meta.IsError, meta.Message);
        Assert.IsNotNull(Find(meta.Result), "metadata search must find the saved holon");
        Assert.AreEqual(marker, Find(meta.Result)!.MetaData["marker"]?.ToString());

        var byAvatar = await provider.ExportAllDataForAvatarByIdAsync(avatarId);
        Assert.IsFalse(byAvatar.IsError, byAvatar.Message);
        Assert.IsNotNull(Find(byAvatar.Result), "export by avatar id must find the saved holon");

        var all = await provider.ExportAllAsync();
        Assert.IsFalse(all.IsError, all.Message);
        Assert.IsNotNull(Find(all.Result));

        var near = provider.GetHolonsNearMe(51_500_000, -120_000, 1000, HolonType.All);
        Assert.IsFalse(near.IsError, near.Message);
        Assert.IsNotNull(Find(near.Result), "near-me must find the holon at the same location");
    }
}
