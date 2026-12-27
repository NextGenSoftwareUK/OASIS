using NextGenSoftware.OGEngine.Shared;
using Xunit;

public sealed class ProfileTests
{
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
