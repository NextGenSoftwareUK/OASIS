using System.Net.Http.Json;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Newtonsoft.Json.Linq;
using NextGenSoftware.OASIS.API.Core.Holons;

namespace NextGenSoftware.OASIS.API.Providers.DecentralandOASIS.IntegrationTests;

/// <summary>Signed deployments against a real Catalyst content server (Docker + Postgres in CI), with a throwaway key. Atlas (Claude).</summary>
[TestClass]
public class CatalystDeploymentTests
{
    // 1x1 PNG, used for both snapshots.
    private const string Png = "iVBORw0KGgoAAAANSUhEUgAAAAEAAAABCAYAAAAfFcSJAAAADUlEQVR42mNkYPhfDwAChwGA60e6kgAAAABJRU5ErkJggg==";

    private static (string Url, string Key) Environment_()
    {
        var url = Environment.GetEnvironmentVariable("DECENTRALAND_LOCAL_CONTENT_URL");
        var key = Environment.GetEnvironmentVariable("DECENTRALAND_TEST_PRIVATE_KEY");
        Assert.IsFalse(string.IsNullOrWhiteSpace(url), "DECENTRALAND_LOCAL_CONTENT_URL must point at the local Catalyst content server.");
        Assert.IsFalse(string.IsNullOrWhiteSpace(key), "DECENTRALAND_TEST_PRIVATE_KEY must hold the throwaway deployment key.");
        return (url!, key!);
    }

    [TestMethod]
    public async Task SignedProfileIsAcceptedByTheRealContentServerAndReadBack()
    {
        var (url, key) = Environment_();
        var provider = new DecentralandOASIS(url, url);
        provider.ConfigureDeployment(key);
        var avatar = new Avatar { Id = Guid.NewGuid(), Username = "atlas-ci" };
        avatar.MetaData["SnapshotsBase64"] = "{\"face256\":\"" + Png + "\",\"body\":\"" + Png + "\"}";
        var saved = await provider.SaveAvatarAsync(avatar);
        Assert.IsFalse(saved.IsError, saved.Message);
        var entityId = avatar.ProviderUniqueStorageKey[Core.Enums.ProviderType.DecentralandOASIS];

        using var http = new HttpClient { BaseAddress = new Uri(url.TrimEnd('/') + "/") };
        var address = new Nethereum.Signer.EthECKey(key).GetPublicAddress().ToLowerInvariant();
        var active = await http.PostAsJsonAsync("entities/active", new { pointers = new[] { address } });
        active.EnsureSuccessStatusCode();
        var entities = JArray.Parse(await active.Content.ReadAsStringAsync());
        Assert.AreEqual(1, entities.Count, "The deployed profile must be the active entity for the key's address.");
        Assert.AreEqual(entityId, (string?)entities[0]["id"]);
        Assert.AreEqual("atlas-ci", (string?)entities[0]["metadata"]?["avatars"]?[0]?["name"]);
    }

    [TestMethod]
    public async Task SceneForAParcelTheKeyDoesNotOwnIsRejectedByTheRealAccessCheck()
    {
        var (url, key) = Environment_();
        var provider = new DecentralandOASIS(url, url);
        provider.ConfigureDeployment(key);
        var scene = new Holon { Id = Guid.NewGuid() };
        scene.MetaData["Pointers"] = "0,0";
        scene.MetaData["SceneMetadata"] = "{\"main\":\"bin/game.js\",\"scene\":{\"base\":\"0,0\",\"parcels\":[\"0,0\"]}}";
        var saved = await provider.SaveHolonAsync(scene);
        Assert.IsTrue(saved.IsError, "A throwaway key owns no parcel, so the real server must refuse the scene.");
        StringAssert.Contains(saved.Message, "rejected the deployment");
    }
}
