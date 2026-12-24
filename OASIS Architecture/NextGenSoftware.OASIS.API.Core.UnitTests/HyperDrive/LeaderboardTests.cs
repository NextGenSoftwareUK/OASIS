using FluentAssertions;
using Moq;
using NextGenSoftware.OASIS.API.Core.Enums;
using NextGenSoftware.OASIS.API.Core.Holons;
using NextGenSoftware.OASIS.API.Core.Interfaces;
using NextGenSoftware.OASIS.API.Core.Managers;
using NextGenSoftware.OASIS.API.DNA;
using NextGenSoftware.OASIS.Common;
using Xunit;

namespace NextGenSoftware.OASIS.API.Core.UnitTests.HyperDrive;

/// <summary>One holon per board, season and avatar, read sorted by a typed query or, without one, sorted by Core.</summary>
public sealed class LeaderboardTests
{
    private static (CompetitionManager Boards, HolonManager Holons) Instance(ConditionalHolonStore store, bool typedQueries)
    {
        var dna = new OASISDNA { OASIS = new NextGenSoftware.OASIS.API.DNA.OASIS {
            HyperDriveMode = HyperDriveModes.Legacy,
            StorageProviders = new StorageProviderSettings { LogSwitchingProviders = false } } };
        var provider = store.NewProvider(ProviderType.SQLLiteDBOASIS, "leaderboard", typedQueries: typedQueries);
        provider.Setup(p => p.LoadHolonsByMetaDataAsync(It.IsAny<string>(), It.IsAny<string>(), It.IsAny<HolonType>(),
                It.IsAny<bool>(), It.IsAny<bool>(), It.IsAny<int>(), It.IsAny<int>(), It.IsAny<bool>(), It.IsAny<bool>(), It.IsAny<int>()))
            .ReturnsAsync((string key, string value, HolonType _, bool _, bool _, int _, int _, bool _, bool _, int _) =>
                new OASISResult<IEnumerable<IHolon>>(store.Records()
                    .Where(h => h.MetaData != null && h.MetaData.TryGetValue(key, out var v) && v?.ToString() == value).ToList()));
        if (typedQueries) MessagingQueryProviderDouble.Attach(provider, store.Records);
        var providers = new ProviderManager(null, dna) { IsAutoFailOverEnabled = false, IsAutoReplicationEnabled = false, IsAutoLoadBalanceEnabled = false };
        providers.RegisterProvider(provider.Object);
        providers.SetAndActivateCurrentStorageProvider(provider.Object).IsError.Should().BeFalse();
        return (new CompetitionManager(null, dna, providers), new HolonManager(null, dna, providers));
    }

    private static Task<OASISResult<bool>> Score(CompetitionManager boards, Guid avatar, long points)
        => boards.UpdateAvatarScoreAsync(avatar, CompetitionType.ChatSessions, SeasonType.Daily, points);

    private static async Task<List<Objects.LeaderboardEntry>> Page(CompetitionManager boards, int limit = 100, int offset = 0)
    {
        var page = await boards.GetLeaderboardAsync(CompetitionType.ChatSessions, SeasonType.Daily, limit, offset);
        page.IsError.Should().BeFalse(page.Message);
        return page.Result;
    }

    private static Task<OASISResult<Objects.LeaderboardEntry>> Rank(CompetitionManager boards, Guid avatar)
        => boards.GetAvatarRankAsync(avatar, CompetitionType.ChatSessions, SeasonType.Daily);

    [Theory]
    [InlineData(true)] [InlineData(false)]
    public async Task TiesKeepOneOrderAcrossPagesAndRanksMatchThem(bool typedQueries)
    {
        var boards = Instance(new ConditionalHolonStore(), typedQueries).Boards;
        var scores = new long[] { 30, 20, 20, 20, 20, 20, 10 };
        foreach (var points in scores)
            (await Score(boards, Guid.NewGuid(), points)).IsError.Should().BeFalse();

        var whole = await Page(boards);
        var paged = new List<Objects.LeaderboardEntry>();
        for (var offset = 0; offset < scores.Length; offset += 3)
            paged.AddRange(await Page(boards, 3, offset));

        whole.Select(e => e.Score).Should().Equal(scores);
        paged.Select(e => e.AvatarId).Should().Equal(whole.Select(e => e.AvatarId));
        paged.Select(e => e.Rank).Should().Equal(Enumerable.Range(1, scores.Length));
        foreach (var entry in whole)
            (await Rank(boards, entry.AvatarId)).Result.Rank.Should().Be(entry.Rank);
        (await Rank(boards, Guid.NewGuid())).ErrorCode.Should().Be(OASISResultErrorCodes.RecordNotFound);
    }

    [Fact]
    public async Task BothKindsOfProviderGiveTheSameBoard()
    {
        var store = new ConditionalHolonStore();
        var typed = Instance(store, true).Boards;
        foreach (var points in new long[] { 5, 9, 9, 1 })
            await Score(typed, Guid.NewGuid(), points);

        var sortedInCore = await Page(Instance(store, false).Boards);

        sortedInCore.Select(e => e.AvatarId).Should().Equal((await Page(typed)).Select(e => e.AvatarId));
    }

    [Theory]
    [InlineData(0, 0)] [InlineData(10, -1)] [InlineData(100, 9901)]
    public async Task APageOutsideTheLimitsIsRefused(int limit, int offset)
    {
        var boards = Instance(new ConditionalHolonStore(), true).Boards;

        (await boards.GetLeaderboardAsync(CompetitionType.ChatSessions, SeasonType.Daily, limit, offset)).IsError.Should().BeTrue();
    }

    [Fact]
    public async Task APageNeverHoldsMoreThanTheMaximum()
    {
        var boards = Instance(new ConditionalHolonStore(), true).Boards;
        for (var i = 0; i < CompetitionManager.MaxLeaderboardPageSize + 1; i++)
            await Score(boards, Guid.NewGuid(), 1);

        (await Page(boards, 5000)).Should().HaveCount(CompetitionManager.MaxLeaderboardPageSize);
    }

    [Fact]
    public async Task ABoardTooLargeToSortInCoreIsAnErrorNotAShortBoard()
    {
        var store = new ConditionalHolonStore();
        var instance = Instance(store, false);
        await Score(instance.Boards, Guid.NewGuid(), 1);
        var entry = store.Records().Single(h => h.MetaData.ContainsKey("leaderboardBoard"));
        var dna = new OASISDNA { OASIS = new NextGenSoftware.OASIS.API.DNA.OASIS {
            HyperDriveMode = HyperDriveModes.Legacy,
            StorageProviders = new StorageProviderSettings { LogSwitchingProviders = false } } };
        var provider = store.NewProvider(ProviderType.SQLLiteDBOASIS, "leaderboard-large");
        provider.Setup(p => p.LoadHolonsByMetaDataAsync(It.IsAny<string>(), It.IsAny<string>(), It.IsAny<HolonType>(),
                It.IsAny<bool>(), It.IsAny<bool>(), It.IsAny<int>(), It.IsAny<int>(), It.IsAny<bool>(), It.IsAny<bool>(), It.IsAny<int>()))
            .ReturnsAsync(new OASISResult<IEnumerable<IHolon>>(Enumerable.Range(0, CompetitionManager.MaxBoardWindow + 1)
                .Select(_ => (IHolon)new Holon { Id = Guid.NewGuid(), MetaData = new Dictionary<string, object>(entry.MetaData) }).ToList()));
        var providers = new ProviderManager(null, dna) { IsAutoFailOverEnabled = false, IsAutoReplicationEnabled = false, IsAutoLoadBalanceEnabled = false };
        providers.RegisterProvider(provider.Object);
        providers.SetAndActivateCurrentStorageProvider(provider.Object);

        var page = await new CompetitionManager(null, dna, providers).GetLeaderboardAsync(CompetitionType.ChatSessions, SeasonType.Daily);

        page.ErrorCode.Should().Be(CompetitionManager.LeaderboardTooLargeErrorCode);
    }

    [Theory]
    [InlineData(true)] [InlineData(false)]
    public async Task TwoInstancesScoringOnePlayerAtOnceKeepBothScoresInOneEntry(bool typedQueries)
    {
        var store = new ConditionalHolonStore();
        var one = Instance(store, typedQueries).Boards;
        var two = Instance(store, typedQueries).Boards;
        var avatar = Guid.NewGuid();
        await Score(one, avatar, 1);

        store.RaceTheNextReads(2);
        await Task.WhenAll(Score(one, avatar, 10), Score(two, avatar, 100));

        (await Page(one)).Should().ContainSingle().Which.Score.Should().Be(111);
    }

    [Theory]
    [InlineData(true)] [InlineData(false)]
    public async Task ANewSeasonStartsAnEmptyBoardAndKeepsTheOldEntries(bool typedQueries)
    {
        var store = new ConditionalHolonStore();
        var boards = Instance(store, typedQueries).Boards;
        var avatar = Guid.NewGuid();
        var day = new DateTime(2027, 3, 1, 23, 0, 0, DateTimeKind.Utc);
        boards.UtcNow = () => day;
        await Score(boards, avatar, 40);

        boards.UtcNow = () => day.AddHours(2);
        (await Page(boards)).Should().BeEmpty();
        await Score(boards, avatar, 3);

        (await Page(boards)).Should().ContainSingle().Which.Score.Should().Be(3);
        boards.UtcNow = () => day;
        (await Page(boards)).Should().ContainSingle().Which.Score.Should().Be(40);
    }

    [Theory]
    [InlineData(false)] [InlineData(true)]
    public async Task APlayerCannotChangeTheirOwnEntry(bool replaceContent)
    {
        var store = new ConditionalHolonStore();
        var instance = Instance(store, true);
        var avatar = Guid.NewGuid();
        await Score(instance.Boards, avatar, 5);
        var entry = store.Records().Single(h => h.MetaData.ContainsKey("leaderboardBoard"));
        if (replaceContent) entry.MetaData = new Dictionary<string, object>();
        else entry.MetaData["leaderboardScore"] = 999999L;

        var saved = await instance.Holons.SaveHolonForCallerAsync(entry, avatar, callerIsWizard: false);

        saved.IsError.Should().BeTrue();
        (await Page(instance.Boards)).Should().ContainSingle().Which.Score.Should().Be(5);
    }

    [Fact]
    public async Task TheStoredPrivateFieldsAreNotInTheSerialisedEntry()
    {
        var boards = Instance(new ConditionalHolonStore(), true).Boards;
        await boards.UpdateAvatarScoreAsync(Guid.NewGuid(), CompetitionType.ChatSessions, SeasonType.Daily, 2,
            new Dictionary<string, object> { ["note"] = "internal" });

        var entry = (await Page(boards)).Single();
        entry.RankChange.Should().BeNull();
        entry.PreviousRank.Should().BeNull();
        var json = System.Text.Json.JsonSerializer.Serialize(entry);

        json.Should().NotContain("internal").And.NotContain("GainToday").And.NotContain("GainDay")
            .And.NotContain("Stats").And.NotContain("Metadata");
    }
}
