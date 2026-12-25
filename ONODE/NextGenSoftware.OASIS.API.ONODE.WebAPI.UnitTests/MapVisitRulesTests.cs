using NextGenSoftware.OASIS.API.Core.Enums;
using NextGenSoftware.OASIS.API.Core.Interfaces;
using NextGenSoftware.OASIS.API.Core.Managers;
using NextGenSoftware.OASIS.API.DNA;
using NextGenSoftware.OASIS.API.ONODE.Core.Managers;
using NextGenSoftware.OASIS.API.Providers.SQLLiteDBOASIS;

namespace NextGenSoftware.OASIS.API.ONODE.WebAPI.UnitTests;

/// <summary>
/// Map visits against a real SQLite store: a location scores once per avatar per season, a visit purpose has a size limit,
/// catalogue rows are written only by the map manager, one bad catalogue row does not break the catalogue for everyone, and
/// an avatar's history and stats are only ever the manager's own avatar's.
/// </summary>
[Collection("COSMIC hosted global state")]
public sealed class MapVisitRulesTests : IAsyncLifetime
{
    private readonly DirectoryInfo _folder = Directory.CreateTempSubdirectory("oasis-map-rules-");
    private SQLLiteDBOASIS _provider = null!;
    private ProviderManager _providers = null!;
    private readonly OASISDNA _dna = new()
    {
        OASIS = new NextGenSoftware.OASIS.API.DNA.OASIS { HyperDriveMode = HyperDriveModes.V2, StorageProviders = new StorageProviderSettings(), Security = new SecuritySettings { SecretKey = "map-rules-test-secret-key-0123456789", RecordIdKey = "map-rules-record-id-key-0123456789" } }
    };
    private readonly Guid _avatar = Guid.NewGuid();

    public async Task InitializeAsync()
    {
        // Another test may have left its own SQLite provider in the shared registry; this collection runs alone, so clear the slot.
        NextGenSoftware.OASIS.API.Core.Managers.ProviderManager.Instance.UnRegisterProvider(NextGenSoftware.OASIS.API.Core.Enums.ProviderType.SQLLiteDBOASIS);
        _provider = new SQLLiteDBOASIS($"Data Source={Path.Combine(_folder.FullName, "map.db")};Pooling=False");
        var activation = await _provider.ActivateProviderAsync();
        Assert.False(activation.IsError, activation.Message);
        _providers = new ProviderManager(null, _dna) { IsAutoFailOverEnabled = false, IsAutoLoadBalanceEnabled = false, IsAutoReplicationEnabled = false };
        _providers.RegisterProvider(_provider);
    }

    public Task DisposeAsync()
    {
        var shared = ProviderManager.Instance;
        if (ReferenceEquals(shared.GetStorageProvider(ProviderType.SQLLiteDBOASIS), _provider))
            shared.UnRegisterProvider(_provider);
        _provider.Dispose();
        _folder.Delete(recursive: true);
        return Task.CompletedTask;
    }

    private HolonManager Data() => new(_provider, _dna, _providers);
    // The catalogue is seeded under the test's own authority; the default (Wizard only) is covered by its own test below.
    private MapManager For(Guid avatar) => new(_provider, avatar, _dna) { Data = Data(), CatalogueWriterCheck = _ => Task.FromResult(true) };

    [Fact]
    public async Task OnlyAWizardMayChangeTheCatalogueAndAnotherAvatarsLocationIsKept()
    {
        var location = await SeedLocationAsync("Plaza");
        // An avatar whose stored record is not a Wizard (here: no stored record at all) is refused by the default check.
        var plain = new MapManager(_provider, Guid.NewGuid(), _dna) { Data = Data(), Avatars = new AvatarManager(_provider, _dna, _providers) };

        var replaced = await plain.SaveLocationAsync(new MapLocation { Id = location, Name = "Taken over", Latitude = 51.5, Longitude = -0.12, Type = LocationType.Hub, IsActive = true });

        Assert.True(replaced.IsError);
        var found = await For(_avatar).SearchLocationsAsync("Plaza", null, 51.5, -0.12, 5);
        Assert.Contains(found.Result, l => l.Id == location && l.Name == "Plaza");
        Assert.DoesNotContain(found.Result, l => l.Name == "Taken over");
    }

    private async Task<Guid> SeedLocationAsync(string name = "Plaza")
    {
        var location = new MapLocation { Id = Guid.NewGuid(), Name = name, Latitude = 51.5, Longitude = -0.12, Type = LocationType.Hub, IsActive = true };
        var saved = await For(_avatar).SaveLocationAsync(location);
        Assert.False(saved.IsError, saved.Message);
        return location.Id;
    }

    private async Task<long> DailySocialScoreAsync(Guid avatar)
    {
        var board = await CompetitionManager.ForData(Data()).GetLeaderboardAsync(CompetitionType.SocialActivity, SeasonType.Daily);
        Assert.False(board.IsError, board.Message);
        return board.Result.Where(e => e.AvatarId == avatar).Sum(e => e.Score);
    }

    [Fact]
    public async Task Two_visits_to_one_location_on_one_day_score_once()
    {
        var location = await SeedLocationAsync();
        var manager = For(_avatar);

        Assert.False((await manager.VisitLocationAsync(_avatar, location, "first")).IsError);
        Assert.False((await manager.VisitLocationAsync(_avatar, location, "second")).IsError);

        Assert.Equal(5, await DailySocialScoreAsync(_avatar));
    }

    // The score record's id used to be a plain hash of the avatar and location ids, which are public, so anyone could save
    // a record there first (here: the old derivation, holding today's periods) and the victim's visits then scored nothing.
    [Fact]
    public async Task A_record_planted_at_the_old_predictable_id_does_not_stop_the_victim_scoring()
    {
        var location = await SeedLocationAsync();
        var attacker = Guid.NewGuid();
        var oldId = new Guid(System.Security.Cryptography.SHA256.HashData(
            System.Text.Encoding.UTF8.GetBytes($"oasis:map-visit-score:{_avatar:D}:{location:D}")).AsSpan(0, 16));
        var today = DateTime.UtcNow.Date;
        var planted = new NextGenSoftware.OASIS.API.Core.Holons.Holon
        {
            Id = oldId, Name = "Planted", HolonType = HolonType.Custom, CustomHolonType = "Planted",
            MetaData = new Dictionary<string, object>
            {
                ["mapVisitScoredDaily"] = today.ToString("yyyy-MM-dd"),
                ["mapVisitScoredWeekly"] = today.AddDays(-(int)today.DayOfWeek).ToString("yyyy-MM-dd"),
                ["mapVisitScoredMonthly"] = new DateTime(today.Year, today.Month, 1).ToString("yyyy-MM-dd")
            }
        };
        Assert.False((await Data().SaveHolonAsync(planted, attacker, saveChildren: false)).IsError);

        Assert.False((await For(_avatar).VisitLocationAsync(_avatar, location, "first")).IsError);

        Assert.Equal(5, await DailySocialScoreAsync(_avatar));
    }

    [Fact]
    public async Task A_one_megabyte_purpose_is_refused()
    {
        var location = await SeedLocationAsync();

        var visit = await For(_avatar).VisitLocationAsync(_avatar, location, new string('p', 1024 * 1024));

        Assert.True(visit.IsError);
        var history = await For(_avatar).GetVisitHistoryAsync(_avatar);
        Assert.Empty(history.Result);
    }

    [Fact]
    public async Task An_ordinary_save_cannot_add_a_catalogue_location()
    {
        var planted = new MapLocation { Id = Guid.NewGuid(), Name = "Planted", Latitude = 1, Longitude = 1, Type = LocationType.Hub, IsActive = true }.ToHolon();
        planted.IsPublic = true;

        var saved = await Data().SaveHolonAsync(planted, Guid.NewGuid(), saveChildren: false);

        Assert.True(saved.IsError);
        var search = await For(_avatar).SearchLocationsAsync(null);
        Assert.DoesNotContain(search.Result ?? new List<MapLocation>(), l => l.Id == planted.Id);
    }

    [Fact]
    public async Task One_malformed_catalogue_row_is_skipped_and_reported_and_the_rest_still_load()
    {
        var good = await SeedLocationAsync("Good");
        var broken = new NextGenSoftware.OASIS.API.Core.Holons.Holon
        {
            Id = Guid.NewGuid(), Name = "Broken", HolonType = HolonType.Custom, CustomHolonType = MapLocation.StorageType,
            ParentHolonId = MapLocation.CatalogueId, IsPublic = true,
            MetaData = new Dictionary<string, object> { [MapLocation.PayloadKey] = "{\"Latitude\":999}" }
        };
        var stored = await Data().SaveSystemRecordAsync(broken, _avatar, saveChildren: false);
        Assert.False(stored.IsError, stored.Message);

        var search = await For(_avatar).SearchLocationsAsync(null);
        Assert.False(search.IsError, search.Message);
        Assert.True(search.IsWarning);
        Assert.Contains(broken.Id.ToString(), search.Message);
        Assert.Contains(search.Result, l => l.Id == good);

        Assert.False((await For(_avatar).VisitLocationAsync(_avatar, good, "still works")).IsError);
    }

    [Fact]
    public async Task A_board_adds_at_most_the_daily_cap_for_one_avatar_and_karma_boards_are_not_capped()
    {
        var boards = CompetitionManager.ForData(Data());
        var first = await boards.UpdateAvatarScoreAsync(_avatar, CompetitionType.EggCollection, SeasonType.Weekly, 400);
        var second = await boards.UpdateAvatarScoreAsync(_avatar, CompetitionType.EggCollection, SeasonType.Weekly, 400);
        await boards.UpdateAvatarScoreAsync(_avatar, CompetitionType.Karma, SeasonType.Weekly, 400);
        await boards.UpdateAvatarScoreAsync(_avatar, CompetitionType.Karma, SeasonType.Weekly, 400);

        Assert.False(first.IsError, first.Message);
        Assert.False(second.IsError, second.Message);
        Assert.True(second.IsWarning);
        var eggs = await CompetitionManager.ForData(Data()).GetLeaderboardAsync(CompetitionType.EggCollection, SeasonType.Weekly);
        var karma = await CompetitionManager.ForData(Data()).GetLeaderboardAsync(CompetitionType.Karma, SeasonType.Weekly);
        Assert.Equal(500, eggs.Result.Single(e => e.AvatarId == _avatar).Score);
        Assert.Equal(800, karma.Result.Single(e => e.AvatarId == _avatar).Score);
    }

    [Fact]
    public async Task Visit_history_and_stats_are_only_for_the_managers_own_avatar()
    {
        var location = await SeedLocationAsync();
        var other = Guid.NewGuid();
        Assert.False((await For(other).VisitLocationAsync(other, location, "private")).IsError);

        var history = await For(_avatar).GetVisitHistoryAsync(other);
        var stats = await For(_avatar).GetMapStatsAsync(other);

        Assert.True(history.IsError);
        Assert.Null(history.Result);
        Assert.True(stats.IsError);
        Assert.Null(stats.Result);
    }
}
