using System;
using System.Text.Json;
using System.Threading.Tasks;
using NextGenSoftware.OGEngine.Shared;
using Xunit;

public sealed class ProfileTests
{
    [Fact]
    public async Task RequestsPreserveFieldsWithoutDefaultReflection()
    {
        Assert.False(JsonSerializer.IsReflectionEnabledByDefault);
        var client = new OGEngineWorldClient<string>((path, body, star, token) => Task.FromResult(body));
        var item = Guid.NewGuid();
        var operation = Guid.NewGuid();
        var destination = Guid.NewGuid();
        const string name = "Fern \"芽\"\n";
        foreach (var clan in new[] { false, true })
        {
            using var doc = JsonDocument.Parse(await client.SendInventory(" Oak ", name, item, 2, clan, operation, destination));
            var root = doc.RootElement;
            Assert.Equal("Oak", root.GetProperty("Target").GetString());
            Assert.Equal(name, root.GetProperty("ItemName").GetString());
            Assert.Equal(item, root.GetProperty("ItemId").GetGuid());
            Assert.Equal(2, root.GetProperty("Quantity").GetInt32());
            Assert.Equal(clan, root.TryGetProperty("OperationId", out var op));
            Assert.Equal(clan, root.TryGetProperty("DestinationInventoryItemId", out var dest));
            if (clan)
            {
                Assert.Equal(operation, op.GetGuid());
                Assert.Equal(destination, dest.GetGuid());
            }
        }
#if EXPECT_OUR_WORLD
        using var forecast = JsonDocument.Parse(await client.LocalForecast(12.34, -56.78));
        Assert.Equal(12.3, forecast.RootElement.GetProperty("latitude").GetDouble());
        Assert.Equal(-56.8, forecast.RootElement.GetProperty("longitude").GetDouble());
        using var lesson = JsonDocument.Parse(await client.LearnHabitat("park", name));
        Assert.Equal(name, lesson.RootElement.GetProperty("answer").GetString());
#endif
    }

    [Fact]
    public void SharedGamesKeepCampaignAndCompetitionWithoutOptionalWorldActions()
    {
        var client = typeof(OGEngineWorldClient<string>);
        foreach (var method in new[] { "SendInventory", "MyInventory", "PairRankedSeat",
            "PairLabSeat", "RescueCup", "JoinClanCup", "Adventures", "WeeklyCombatSprint", "WeeklyKarmaLeague" })
            Assert.True(client.GetMethod(method) != null, method);
        foreach (var method in new[] { "MyEggs", "DiscoverEgg", "IncubateEgg", "HatchEgg",
            "PetSpecies", "NatureJournal", "LearnHabitat", "LocalForecast", "NearbySpecies" })
        {
#if EXPECT_OUR_WORLD
            Assert.True(client.GetMethod(method) != null, method);
#else
            Assert.True(client.GetMethod(method) == null, method);
#endif
        }
    }
}
