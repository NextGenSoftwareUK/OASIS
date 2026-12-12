using NextGenSoftware.OASIS.API.Core.Managers;
using NextGenSoftware.OASIS.API.DNA;
using NextGenSoftware.OASIS.Common;

namespace NextGenSoftware.OASIS.API.Core.UnitTests;

// StatsManager keeps static cache and hook settings, so these tests must not run beside other tests that touch them.
[Collection("StatsManagerStatics")]
public class StatsManagerTests : IDisposable
{
    public StatsManagerTests()
    {
        StatsManager.EnableCaching = false;
        StatsManager.ResolveQuestStatsAsync = null;
    }

    public void Dispose()
    {
        StatsManager.EnableCaching = false;
        StatsManager.CacheTtl = TimeSpan.FromSeconds(45);
        StatsManager.ResolveQuestStatsAsync = null;
    }

    private static StatsManager NewManager(OASISDNA dna = null)
    {
        dna ??= new OASISDNA();
        return new StatsManager(null, dna, new ProviderManager(null, dna));
    }

    [Fact]
    public void Constructor_AppliesCacheSettingsFromDna()
    {
        var dna = new OASISDNA();
        dna.OASIS.StatsCacheEnabled = true;
        dna.OASIS.StatsCacheTtlSeconds = 120;

        NewManager(dna);

        Assert.True(StatsManager.EnableCaching);
        Assert.Equal(TimeSpan.FromSeconds(120), StatsManager.CacheTtl);
    }

    [Fact]
    public void GetAchievementStats_ReturnsEmptyTotals()
    {
        var result = NewManager().GetAchievementStats(null);

        Assert.False(result.IsError);
        Assert.Equal(0, result.Result["totalAchievements"]);
        Assert.Equal(0, result.Result["totalKarmaFromAchievements"]);
    }

    [Fact]
    public async Task QuestStats_WithoutHook_IsAnErrorNotFabricatedTotals()
    {
        var result = await NewManager().GetQuestStatsAsync(Guid.NewGuid());

        Assert.True(result.IsError);
        Assert.Contains("ResolveQuestStatsAsync", result.Message);
        Assert.Null(result.Result);
    }

    [Fact]
    public async Task QuestStats_HookFailure_IsReportedAsError()
    {
        StatsManager.ResolveQuestStatsAsync = _ => Task.FromResult(new OASISResult<Dictionary<string, object>> { IsError = true, Message = "quest holons unavailable" });

        var result = await NewManager().GetQuestStatsAsync(Guid.NewGuid());

        Assert.True(result.IsError);
        Assert.Contains("quest holons unavailable", result.Message);
    }

    [Fact]
    public async Task QuestStats_HookResult_IsReturnedAndCachedUntilInvalidated()
    {
        var calls = 0;
        StatsManager.ResolveQuestStatsAsync = _ =>
        {
            calls++;
            return Task.FromResult(new OASISResult<Dictionary<string, object>> { Result = new() { ["totalQuests"] = calls } });
        };
        StatsManager.EnableCaching = true;
        var manager = NewManager();
        StatsManager.EnableCaching = true;
        var avatarId = Guid.NewGuid();

        var first = await manager.GetQuestStatsAsync(avatarId);
        var second = await manager.GetQuestStatsAsync(avatarId);

        Assert.False(first.IsError);
        Assert.Equal(1, first.Result["totalQuests"]);
        Assert.Equal(1, calls);
        Assert.Contains("cache", second.Message);

        manager.InvalidateCache(avatarId, "quests");
        var third = await manager.GetQuestStatsAsync(avatarId);

        Assert.Equal(2, calls);
        Assert.Equal(2, third.Result["totalQuests"]);
    }
}
