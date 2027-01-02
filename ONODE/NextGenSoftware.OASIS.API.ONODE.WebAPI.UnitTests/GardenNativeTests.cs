using System.Collections.Concurrent;
using NextGenSoftware.OASIS.API.Core.Holons;
using NextGenSoftware.OASIS.API.Core.Queries;
using NextGenSoftware.OASIS.API.ONODE.WebAPI.Services.Gardens;
using NextGenSoftware.OASIS.API.ONODE.WebAPI.Services.OurWorld;
using NextGenSoftware.OASIS.API.ONODE.WebAPI.Services.Places;
using NextGenSoftware.OASIS.Common;

namespace NextGenSoftware.OASIS.API.ONODE.WebAPI.UnitTests;

/// <summary>Gardens as holons on a real MongoDB replica set: concurrent replicas share one gardener, plant, care and reward aggregate.</summary>
public sealed class GardenNativeTests
{
    private static readonly Guid Actor = Guid.Parse("9d1ba4cc-a701-4167-aec5-128503c72cd8"), Helper = Guid.Parse("d3b92720-643f-4681-aa2e-055c6dd73e43");

    private static GardenLocation Location(double lat = 21, double lon = -86) => new() { Latitude = lat, Longitude = lon, ObservedUtc = DateTime.UtcNow };
    private static GardenActionRequest Action(string action, double lat = 21) => new() { Action = action, Latitude = lat, Longitude = -86, ObservedUtc = DateTime.UtcNow };
    private static Task<WorldscapePlace> Park(string id, double lat, double lon, CancellationToken token) => Task.FromResult(new WorldscapePlace
        { Id = id, Name = "Owned garden control", Category = id == "control:river" ? "River" : "Park", Latitude = 21, Longitude = -86 });

    private static async Task<IReadOnlyList<Holon>> Of(OurWorldHolonStore store, string kind, string avatar)
    {
        using var unit = store.Begin();
        return await unit.Query(row => CosmicQueryMetadata.Value<string>(row, OurWorldHolonStore.KindKey) == kind && CosmicQueryMetadata.Value<string>(row, "avatar") == avatar);
    }
    private static async Task<Holon> One(OurWorldHolonStore store, string kind, Guid id)
    {
        using var unit = store.Begin();
        return await unit.Find(id, kind) ?? throw new InvalidOperationException(kind + " " + id + " is missing.");
    }
    private static Task Edit(OurWorldHolonStore store, string kind, Guid id, Action<Holon> change) => store.Run(async unit =>
    {
        var holon = await unit.Find(id, kind) ?? throw new InvalidOperationException(kind + " is missing.");
        change(holon); unit.Update(holon); await unit.Commit(); return true;
    }, default);

    [OurWorldNativeFact]
    public async Task SharedUnitsOfWorkDeduplicatePlantingCareWaterAndMatureRewards()
    {
        await using var fixture = await OurWorldNativeFixture.Create("gardens");
        var store = fixture.Store;
        var plantId = Guid.Parse("da2a5684-2646-43eb-a057-a563295247fd");
        string a = Actor.ToString("D"), b = Helper.ToString("D"), p = plantId.ToString("D");
        var credited = new ConcurrentDictionary<Guid, int>(); bool creditAvailable = false;
        Task<OASISResult<long>> Credit(Guid avatar, Guid operation, Guid plant, int amount, string description, DateTime time)
        {
            Assert.Contains(avatar, new[] { Actor, Helper }); Assert.Equal(plantId, plant);
            if (!creditAvailable) return Task.FromResult(new OASISResult<long> { IsError = true, Message = "Owned credit outage" });
            credited.TryAdd(operation, amount); return Task.FromResult(new OASISResult<long> { Result = credited.Values.Sum() });
        }
        var service = new GardenService(store, Park, Credit);
        string day = GardenRules.Day(DateTime.UtcNow);

        await service.Wallet(Actor, default);
        var request = new PlantSeedRequest { OperationId = plantId, SpeciesId = "wildflower", ParkId = "control:park", Latitude = 21, Longitude = -86, ObservedUtc = DateTime.UtcNow };
        await Task.WhenAll(Enumerable.Range(0, 6).Select(_ => service.Plant(Actor, request, default)));
        Assert.Equal(plantId, (await One(store, "garden.plant", plantId)).Id);
        Assert.Equal(0, (await One(store, "garden.gardener", OurWorldHolonStore.IdFor("garden.gardener", a))).Int("seed_wildflower"));
        await service.History(Actor, 0, default); // Pending Karma must not hide the saved plant/history.
        Assert.Empty(credited);
        Assert.Single(await Of(store, "garden.reward", a), r => r.Str("state") == "pending");
        creditAvailable = true; await service.Settle(Actor, default);

        await Task.WhenAll(Enumerable.Range(0, 6).Select(_ => service.BeginVisit(Actor, p, Location(), default)));
        await Task.WhenAll(Enumerable.Range(0, 6).Select(_ => service.CareFor(Actor, p, Action("water"), default)));
        var gardener = OurWorldHolonStore.IdFor("garden.gardener", a);
        Assert.Equal(4, (await One(store, "garden.gardener", gardener)).Int("water"));
        Assert.Equal(1, (await One(store, "garden.plant", plantId)).Int("water"));
        await service.CareFor(Actor, p, Action("love"), default);
        await service.CloseVisit(Actor, p, default); await service.BeginVisit(Actor, p, Location(), default);
        Assert.True((await One(store, "garden.care", OurWorldHolonStore.IdFor("garden.care", a + ":" + p + ":" + day))).Bool("closed"));
        await Assert.ThrowsAsync<ArgumentException>(() => service.CareFor(Actor, p, Action("water", 22), default));
        await service.Refill(Actor, "control:river", Location(), default);
        Assert.Equal(5, (await One(store, "garden.gardener", gardener)).Int("water"));
        await service.BeginVisit(Helper, p, Location(), default);
        foreach (string action in new[] { "water", "love" }) await service.CareFor(Helper, p, Action(action), default);
        Assert.Equal(4, (await One(store, "garden.gardener", OurWorldHolonStore.IdFor("garden.gardener", b))).Int("water"));
        Assert.Equal(5, (await One(store, "garden.gardener", gardener)).Int("water"));
        var helperHistory = await service.History(Helper, 0, default);
        Assert.Equal(1L, helperHistory.GetType().GetProperty("Total")!.GetValue(helperHistory));

        // The plant has grown: age it through the same holon the service owns.
        await Edit(store, "garden.plant", plantId, plant => { plant.Set("plantedUtc", DateTime.UtcNow.AddDays(-30)); plant.Set("water", 10); plant.Set("love", 10); });
        await Task.WhenAll(Enumerable.Range(0, 6).Select(_ => service.MatureReward(Actor, p, Location(), default)));
        await service.MatureReward(Actor, p, Location(), default); await service.Settle(Actor, default);
        await service.MatureReward(Helper, p, Location(), default); await service.MatureReward(Helper, p, Location(), default); await service.Settle(Helper, default);
        Assert.Equal(1, (await One(store, "garden.gardener", gardener)).Int("seed_wildflower"));
        Assert.Equal(7, credited.Count); Assert.Equal(900, credited.Values.Sum());
        var rewards = await Of(store, "garden.reward", a);
        Assert.Equal(4, rewards.Count); Assert.DoesNotContain(rewards, r => r.Str("state") != "credited");
    }

    [OurWorldNativeFact]
    public async Task ConcurrentFirstUseCreatesOneGardenerWithOneStarterPacketPerSpecies()
    {
        await using var fixture = await OurWorldNativeFixture.Create("gardener");
        var service = new GardenService(fixture.Store, Park, (_, _, _, _, _, _) => Task.FromResult(new OASISResult<long>()));
        await Task.WhenAll(Enumerable.Range(0, 8).Select(_ => service.Wallet(Actor, default)));
        var gardener = await One(fixture.Store, "garden.gardener", OurWorldHolonStore.IdFor("garden.gardener", Actor.ToString("D")));
        foreach (var species in GardenRules.Species) Assert.Equal(1, gardener.Int("seed_" + species.Id));
        Assert.Equal(GardenRules.WaterCapacity, gardener.Int("water"));
    }

    [OurWorldNativeFact]
    public async Task NearbyPlantsUseTheNativeGeoPredicateAndComeBackNearestFirst()
    {
        await using var fixture = await OurWorldNativeFixture.Create("nearby");
        var store = fixture.Store;
        var service = new GardenService(store, Park, (_, _, _, _, _, _) => Task.FromResult(new OASISResult<long>()));
        var plant = new PlantSeedRequest { OperationId = Guid.NewGuid(), SpeciesId = "oak", ParkId = "control:park", Latitude = 21, Longitude = -86, ObservedUtc = DateTime.UtcNow };
        await service.Plant(Actor, plant, default);
        // A second plant about 1.1 km north of the first, planted straight into the holon store.
        await store.Run(async unit =>
        {
            var far = unit.New("garden.plant", Guid.NewGuid());
            far.Set("owner", Helper.ToString("D")); far.Set("species", "oak"); far.Set("speciesName", "Oak tree"); far.Set("growthDays", 30); far.Set("careRequired", 40);
            far.Set("matureKarma", 100); far.Set("questId", ""); far.Set("park", "control:park"); far.Set("parkName", "Elsewhere"); far.Set("latitude", 21.01); far.Set("longitude", -86.0);
            far.Set("plantedUtc", DateTime.UtcNow); far.Set("water", 0); far.Set("love", 0);
            unit.Add(far); await unit.Commit(); return true;
        }, default);
        var near = (object[])await service.Nearby(21, -86, default);
        Assert.Equal(2, near.Length);
        Assert.Equal(plant.OperationId.ToString("D"), near[0].GetType().GetProperty("Id")!.GetValue(near[0]));
        Assert.Empty((object[])await service.Nearby(40, 0, default));
    }

    [OurWorldNativeFact]
    public async Task OutageKeepsRewardsPendingUntilKarmaDeliveryAcknowledges()
    {
        await using var fixture = await OurWorldNativeFixture.Create("outbox");
        bool up = false; var seen = new ConcurrentDictionary<Guid, int>();
        var service = new GardenService(fixture.Store, Park, (a, o, p, n, d, t) =>
        { if (!up) return Task.FromResult(new OASISResult<long> { IsError = true, Message = "down" }); seen.TryAdd(o, n); return Task.FromResult(new OASISResult<long>()); });
        var plant = new PlantSeedRequest { OperationId = Guid.NewGuid(), SpeciesId = "rose", ParkId = "control:park", Latitude = 21, Longitude = -86, ObservedUtc = DateTime.UtcNow };
        await service.Plant(Actor, plant, default);
        Assert.Equal(1, await service.RetryPending(default));
        Assert.Empty(seen);
        up = true;
        Assert.Equal(0, await service.RetryPending(default));
        Assert.Equal(GardenRules.PlantKarma, seen.Values.Sum());
        Assert.Equal(0, (await service.Settle(Actor, default)).Pending);
    }

    [OurWorldNativeFact]
    public async Task ARepeatedRefillCannotReplaceWaterSpentSinceAndOnlyOneServerHoldsTheCreditLease()
    {
        await using var fixture = await OurWorldNativeFixture.Create("refill");
        var service = new GardenService(fixture.Store, Park, (_, _, _, _, _, _) => Task.FromResult(new OASISResult<long>()));
        var other = new GardenService(fixture.AnotherServer(), Park, (_, _, _, _, _, _) => Task.FromResult(new OASISResult<long>()));
        var plant = new PlantSeedRequest { OperationId = Guid.NewGuid(), SpeciesId = "wildflower", ParkId = "control:park", Latitude = 21, Longitude = -86, ObservedUtc = DateTime.UtcNow };
        await service.Plant(Actor, plant, default);
        string p = plant.OperationId.ToString("D"), gardener = Actor.ToString("D");
        var observation = Location();
        await service.Refill(Actor, "control:river", observation, default);
        await service.BeginVisit(Actor, p, Location(), default);
        await service.CareFor(Actor, p, Action("water"), default);
        await other.Refill(Actor, "control:river", observation, default);
        Assert.Equal(GardenRules.WaterCapacity - 1, (await One(fixture.Store, "garden.gardener", OurWorldHolonStore.IdFor("garden.gardener", gardener))).Int("water"));

        var inside = new TaskCompletionSource(); var release = new TaskCompletionSource();
        var first = service.WithOutdoorCreditLease(Actor, default, () => "busy", async () => { inside.SetResult(); await release.Task; return "credited"; });
        await inside.Task;
        Assert.Equal("busy", await other.WithOutdoorCreditLease(Actor, default, () => "busy", () => Task.FromResult("credited")));
        release.SetResult();
        Assert.Equal("credited", await first);
        Assert.Equal("credited", await other.WithOutdoorCreditLease(Actor, default, () => "busy", () => Task.FromResult("credited")));
    }
}
