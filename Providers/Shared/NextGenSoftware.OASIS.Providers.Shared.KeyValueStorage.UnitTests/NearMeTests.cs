using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using NextGenSoftware.OASIS.API.Core.Enums;
using NextGenSoftware.OASIS.API.Core.Holons;

namespace NextGenSoftware.OASIS.Providers.Shared.KeyValueStorage.UnitTests;

[TestClass]
public class NearMeTests
{
    // London (51.5074, -0.1278) in micro-degrees, as IOASISNETProvider passes coordinates.
    const long Lat = 51_507_400, Lon = -127_800;

    static Dictionary<string, object> At(double lat, double lon) => new() { ["Latitude"] = lat, ["Longitude"] = lon };

    [TestMethod]
    public async Task HolonsNearMeFiltersByDistance()
    {
        var p = new TestProvider(new InMemoryBackend());
        var near = new Holon { Id = Guid.NewGuid(), Name = "near", MetaData = At(51.5080, -0.1280) };       // ~70 m
        var far = new Holon { Id = Guid.NewGuid(), Name = "far", MetaData = At(48.8566, 2.3522) };          // Paris
        var noGeo = new Holon { Id = Guid.NewGuid(), Name = "nogeo" };
        foreach (var h in new[] { near, far, noGeo }) Assert.IsFalse((await p.SaveHolonAsync(h)).IsError);

        var r = p.GetHolonsNearMe(Lat, Lon, 1000, HolonType.All);
        Assert.IsFalse(r.IsError, r.Message);
        CollectionAssert.AreEqual(new[] { near.Id }, r.Result.Select(h => h.Id).ToArray());
        Assert.AreEqual(2, p.GetHolonsNearMe(Lat, Lon, 400_000, HolonType.All).Result.Count());
    }

    [TestMethod]
    public async Task AvatarsNearMeFiltersByDistance()
    {
        var p = new TestProvider(new InMemoryBackend());
        var near = new Avatar { Id = Guid.NewGuid(), Username = "near", Email = "near@example.invalid", MetaData = At(51.5075, -0.1279) };
        var far = new Avatar { Id = Guid.NewGuid(), Username = "far", Email = "far@example.invalid", MetaData = At(40.7128, -74.0060) };
        Assert.IsFalse((await p.SaveAvatarAsync(near)).IsError);
        Assert.IsFalse((await p.SaveAvatarAsync(far)).IsError);

        var r = p.GetAvatarsNearMe(Lat, Lon, 500);
        Assert.IsFalse(r.IsError, r.Message);
        CollectionAssert.AreEqual(new[] { near.Id }, r.Result.Select(a => a.Id).ToArray());
    }

    [TestMethod]
    public async Task LoadFailureIsReturnedNotEmpty()
    {
        var backend = new InMemoryBackend();
        var p = new TestProvider(backend);
        Assert.IsFalse((await p.SaveHolonAsync(new Holon { Id = Guid.NewGuid(), Name = "h", MetaData = At(51.5, -0.12) })).IsError);
        Assert.IsFalse((await p.SaveAvatarAsync(new Avatar { Id = Guid.NewGuid(), Username = "a", Email = "a@example.invalid" })).IsError);
        backend.ThrowReads = true;
        Assert.IsTrue(p.GetHolonsNearMe(Lat, Lon, 1000, HolonType.All).IsError);
        Assert.IsTrue(p.GetAvatarsNearMe(Lat, Lon, 1000).IsError);
    }
}
