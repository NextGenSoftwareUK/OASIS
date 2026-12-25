using FluentAssertions;
using Moq;
using Newtonsoft.Json;
using NextGenSoftware.OASIS.API.Core.Enums;
using NextGenSoftware.OASIS.API.Core.Holons;
using NextGenSoftware.OASIS.API.Core.Interfaces;
using NextGenSoftware.OASIS.API.Core.Managers;
using NextGenSoftware.OASIS.API.Core.Objects;
using NextGenSoftware.OASIS.API.DNA;
using NextGenSoftware.OASIS.API.ONODE.Core.Holons;
using NextGenSoftware.OASIS.API.ONODE.Core.Managers;
using NextGenSoftware.OASIS.Common;
using NextGenSoftware.OASIS.STAR.DNA;
using NextGenSoftware.Utilities;

namespace NextGenSoftware.OASIS.API.ONODE.Core.UnitTests;

/// <summary>
/// A mission is complete when its quests are, as the server has them stored, and its leaderboard shows only the
/// completions the server recorded. Runs the real MissionManager and HolonManager against a throwaway in-memory provider.
/// </summary>
[Collection("ProviderManagerSingleton")]
public sealed class MissionCompletionTests
{
    private static readonly Guid Author = Guid.NewGuid();
    private static readonly Guid Other = Guid.NewGuid();

    [Fact]
    public async Task CompleteMission_WithAQuestStillOpen_IsRefusedAndNothingIsRecorded()
    {
        using var world = new MissionWorld();
        var mission = world.SeedMission(Author, rewardXP: 100, rewardKarma: 5);
        world.SeedQuest(Author, mission.Id, QuestStatus.Completed);
        world.SeedQuest(Author, mission.Id, QuestStatus.InProgress);

        var result = await world.Missions(Author).CompleteMissionAsync(Author, mission.Id);

        result.IsError.Should().BeTrue("one of the mission's quests is still in progress");
        result.ErrorCode.Should().Be(MissionManager.NotCompleteErrorCode);
        result.Message.Should().Contain("1/2");
        world.StoredMissionStatus(mission.Id).Should().NotBe(QuestStatus.Completed);
        (await world.Missions(Author).GetMissionLeaderboardAsync(mission.Id)).Result.Should().BeEmpty();
    }

    [Fact]
    public async Task CompleteMission_ByAnAvatarThatDoesNotOwnIt_IsRefusedAndNothingIsRecorded()
    {
        using var world = new MissionWorld();
        var mission = world.SeedMission(Author, rewardXP: 100, rewardKarma: 5);
        world.SeedQuest(Author, mission.Id, QuestStatus.Completed);

        var result = await world.Missions(Other).CompleteMissionAsync(Other, mission.Id);

        result.IsError.Should().BeTrue("the quest progress belongs to the mission's owner, not to the caller");
        world.CompletionRecordCount(mission.Id).Should().Be(0);
        (await world.Missions(Other).GetMissionLeaderboardAsync(mission.Id)).Result.Should().BeEmpty();
    }

    [Fact]
    public async Task CompleteMission_WithNoQuests_IsRefused()
    {
        using var world = new MissionWorld();
        var mission = world.SeedMission(Author, rewardXP: 100, rewardKarma: 5);

        var result = await world.Missions(Author).CompleteMissionAsync(Author, mission.Id);

        result.IsError.Should().BeTrue("a mission with nothing to do has nothing to complete");
        result.ErrorCode.Should().Be(MissionManager.NotCompleteErrorCode);
    }

    [Fact]
    public async Task CompleteMission_WhenEveryQuestIsComplete_IsRecordedOnceWithTheStoredRewardsAsScore()
    {
        using var world = new MissionWorld();
        var mission = world.SeedMission(Author, rewardXP: 100, rewardKarma: 5);
        world.SeedQuest(Author, mission.Id, QuestStatus.Completed);
        world.SeedQuest(Author, mission.Id, QuestStatus.Completed);

        var first = await world.Missions(Author).CompleteMissionAsync(Author, mission.Id);
        var again = await world.Missions(Author).CompleteMissionAsync(Author, mission.Id);
        var board = await world.Missions(Guid.Empty).GetMissionLeaderboardAsync(mission.Id);

        first.IsError.Should().BeFalse(first.Message);
        again.IsError.Should().BeFalse(again.Message);
        world.StoredMissionStatus(mission.Id).Should().Be(QuestStatus.Completed);
        world.CompletionRecordCount(mission.Id).Should().Be(1, "completing again records nothing new");
        board.IsError.Should().BeFalse(board.Message);
        board.Result.Should().ContainSingle();
        board.Result![0].AvatarId.Should().Be(Author);
        board.Result[0].Score.Should().Be(105);
        board.Result[0].Rank.Should().Be(1);
    }

    [Fact]
    public async Task CompleteMission_QuestsAnotherAvatarLinksToIt_NeitherBlockNorComplete()
    {
        using var world = new MissionWorld();
        var blocked = world.SeedMission(Author, rewardXP: 10, rewardKarma: 0);
        world.SeedQuest(Author, blocked.Id, QuestStatus.Completed);
        world.SeedQuest(Other, blocked.Id, QuestStatus.InProgress);
        var empty = world.SeedMission(Author, rewardXP: 10, rewardKarma: 0);
        world.SeedQuest(Other, empty.Id, QuestStatus.Completed);

        var completes = await world.Missions(Author).CompleteMissionAsync(Author, blocked.Id);
        var refused = await world.Missions(Author).CompleteMissionAsync(Author, empty.Id);

        completes.IsError.Should().BeFalse("an open quest someone else linked to the mission is not one of its quests");
        refused.IsError.Should().BeTrue("a completed quest someone else linked to the mission is not one of its quests either");
        refused.ErrorCode.Should().Be(MissionManager.NotCompleteErrorCode);
    }

    [Fact]
    public async Task Leaderboard_IgnoresACompletedMissionPlantedUnderTheMission()
    {
        using var world = new MissionWorld();
        var mission = world.SeedMission(Author, rewardXP: 100, rewardKarma: 5);
        var planted = world.SeedMission(Other, rewardXP: 1_000_000, rewardKarma: 1_000_000, status: QuestStatus.Completed);
        world.Reparent(planted.Id, mission.Id);

        var board = await world.Missions(Guid.Empty).GetMissionLeaderboardAsync(mission.Id);

        board.IsError.Should().BeFalse(board.Message);
        board.Result.Should().BeEmpty("only completions the server recorded count");
    }

    [Fact]
    public async Task Leaderboard_IgnoresACompletionRecordNotWrittenByTheAvatarItNames()
    {
        using var world = new MissionWorld();
        var mission = world.SeedMission(Author, rewardXP: 100, rewardKarma: 5);
        world.SeedCompletionRecord(mission.Id, namedAvatar: Author, writtenBy: Other, score: 999_999);

        var board = await world.Missions(Guid.Empty).GetMissionLeaderboardAsync(mission.Id);

        board.Result.Should().BeEmpty();
    }

    [Fact]
    public async Task AnOrdinarySave_CannotWriteAMissionCompletionRecord()
    {
        using var world = new MissionWorld();
        var mission = world.SeedMission(Author, rewardXP: 100, rewardKarma: 5);
        var forged = new Holon { Name = "forged completion" };
        forged.MetaData[MissionManager.CompletionEntityTypeKey] = MissionManager.CompletionEntityType;
        forged.MetaData[MissionManager.CompletionMissionIdKey] = mission.Id.ToString();
        forged.MetaData[MissionManager.CompletionAvatarIdKey] = Other.ToString();
        forged.MetaData[MissionManager.CompletionScoreKey] = "999999";
        forged.MetaData[MissionManager.CompletionCompletedOnKey] = DateTime.UtcNow.ToString("O");

        var saved = await world.Holons().SaveHolonAsync(forged, Other);

        saved.IsError.Should().BeTrue("only the mission manager writes completion records");
        world.CompletionRecordCount(mission.Id).Should().Be(0);
    }

    private sealed class MissionWorld : IDisposable
    {
        private readonly Dictionary<Guid, (Type Type, string Json)> _store = new();
        private readonly Mock<IOASISStorageProvider> _provider = new();
        private static readonly JsonSerializerSettings Json = new() { ReferenceLoopHandling = ReferenceLoopHandling.Ignore };

        public MissionWorld()
        {
            var dna = new OASISDNA
            {
                OASIS = new NextGenSoftware.OASIS.API.DNA.OASIS
                {
                    StorageProviders = new StorageProviderSettings { LogSwitchingProviders = false, ActivateProviderTimeOutSeconds = 5, ProviderMethodCallTimeOutSeconds = 10 }
                }
            };
            ProviderManager.Instance.OASISDNA = dna;
            ProviderManager.Instance.UnRegisterProvider(ProviderType.MongoDBOASIS);
            ProviderManager.Instance.DefaultGlobalStorageProvider = null;
            ProviderManager.Instance.OverrideProviderType = false;
            Dna = dna;

            _provider.As<NextGenSoftware.OASIS.API.Core.Interfaces.IPrivateAccountStore>(); // as the real database providers are
            _provider.SetupAllProperties();
            _provider.Object.ProviderType = new EnumValue<ProviderType>(ProviderType.MongoDBOASIS);
            _provider.Object.ProviderCategory = new EnumValue<ProviderCategory>(ProviderCategory.Storage);
            _provider.Object.ProviderName = "mission-completion-test";
            _provider.Object.IsProviderActivated = true;
            _provider.Setup(x => x.ActivateProvider()).Returns(new OASISResult<bool>(true));
            _provider.Setup(x => x.ActivateProviderAsync()).ReturnsAsync(new OASISResult<bool>(true));
            _provider.Setup(x => x.LoadAvatar(It.IsAny<Guid>(), It.IsAny<int>()))
                .Returns((Guid id, int v) => new OASISResult<IAvatar>(new Avatar { Id = id, Username = "player", Email = "player@example.org", AvatarType = new EnumValue<AvatarType>(AvatarType.User) }) { IsLoaded = true });
            _provider.Setup(x => x.LoadAvatarAsync(It.IsAny<Guid>(), It.IsAny<int>()))
                .ReturnsAsync((Guid id, int v) => new OASISResult<IAvatar>(new Avatar { Id = id, Username = "player", Email = "player@example.org", AvatarType = new EnumValue<AvatarType>(AvatarType.User) }) { IsLoaded = true });
            ProviderManager.Instance.IsAutoFailOverEnabled = ProviderManager.Instance.IsAutoReplicationEnabled = ProviderManager.Instance.IsAutoLoadBalanceEnabled = false;
            ProviderManager.Instance.RegisterProvider(_provider.Object);
            ProviderManager.Instance.SetAndActivateCurrentStorageProvider(_provider.Object);
            typeof(AvatarManager).GetField("_instance", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Static)!.SetValue(null, null);

            _provider.Setup(x => x.SaveHolon(It.IsAny<IHolon>(), It.IsAny<bool>(), It.IsAny<bool>(), It.IsAny<int>(), It.IsAny<bool>(), It.IsAny<bool>()))
                .Returns((IHolon h, bool a, bool b, int c, bool d, bool e) => new OASISResult<IHolon>(Put(h)));
            _provider.Setup(x => x.SaveHolonAsync(It.IsAny<IHolon>(), It.IsAny<bool>(), It.IsAny<bool>(), It.IsAny<int>(), It.IsAny<bool>(), It.IsAny<bool>()))
                .ReturnsAsync((IHolon h, bool a, bool b, int c, bool d, bool e) => new OASISResult<IHolon>(Put(h)));
            _provider.Setup(x => x.LoadHolon(It.IsAny<Guid>(), It.IsAny<bool>(), It.IsAny<bool>(), It.IsAny<int>(), It.IsAny<bool>(), It.IsAny<bool>(), It.IsAny<int>()))
                .Returns((Guid id, bool a, bool b, int c, bool d, bool e, int v) => LoadById(id));
            _provider.Setup(x => x.LoadHolonAsync(It.IsAny<Guid>(), It.IsAny<bool>(), It.IsAny<bool>(), It.IsAny<int>(), It.IsAny<bool>(), It.IsAny<bool>(), It.IsAny<int>()))
                .ReturnsAsync((Guid id, bool a, bool b, int c, bool d, bool e, int v) => LoadById(id));
            _provider.Setup(x => x.LoadHolonsForParent(It.IsAny<Guid>(), It.IsAny<HolonType>(), It.IsAny<bool>(), It.IsAny<bool>(), It.IsAny<int>(), It.IsAny<int>(), It.IsAny<bool>(), It.IsAny<bool>(), It.IsAny<int>()))
                .Returns(() => new OASISResult<IEnumerable<IHolon>>(new List<IHolon>()));
            _provider.Setup(x => x.LoadHolonsForParentAsync(It.IsAny<Guid>(), It.IsAny<HolonType>(), It.IsAny<bool>(), It.IsAny<bool>(), It.IsAny<int>(), It.IsAny<int>(), It.IsAny<bool>(), It.IsAny<bool>(), It.IsAny<int>()))
                .ReturnsAsync(() => new OASISResult<IEnumerable<IHolon>>(new List<IHolon>()));
            _provider.Setup(x => x.LoadHolonsByMetaData(It.IsAny<string>(), It.IsAny<string>(), It.IsAny<HolonType>(), It.IsAny<bool>(), It.IsAny<bool>(), It.IsAny<int>(), It.IsAny<int>(), It.IsAny<bool>(), It.IsAny<bool>(), It.IsAny<int>()))
                .Returns((string k, string v, HolonType t, bool a, bool b, int c, int d, bool e, bool f, int g) => Query(t, k, v));
            _provider.Setup(x => x.LoadHolonsByMetaDataAsync(It.IsAny<string>(), It.IsAny<string>(), It.IsAny<HolonType>(), It.IsAny<bool>(), It.IsAny<bool>(), It.IsAny<int>(), It.IsAny<int>(), It.IsAny<bool>(), It.IsAny<bool>(), It.IsAny<int>()))
                .ReturnsAsync((string k, string v, HolonType t, bool a, bool b, int c, int d, bool e, bool f, int g) => Query(t, k, v));
            // The old leaderboard read every mission in the store.
            _provider.Setup(x => x.LoadAllHolons(It.IsAny<HolonType>(), It.IsAny<bool>(), It.IsAny<bool>(), It.IsAny<int>(), It.IsAny<int>(), It.IsAny<bool>(), It.IsAny<bool>(), It.IsAny<int>()))
                .Returns((HolonType t, bool a, bool b, int c, int d, bool e, bool f, int g) => Query(t, null, null));
            _provider.Setup(x => x.LoadAllHolonsAsync(It.IsAny<HolonType>(), It.IsAny<bool>(), It.IsAny<bool>(), It.IsAny<int>(), It.IsAny<int>(), It.IsAny<bool>(), It.IsAny<bool>(), It.IsAny<int>()))
                .ReturnsAsync((HolonType t, bool a, bool b, int c, int d, bool e, bool f, int g) => Query(t, null, null));
        }

        public OASISDNA Dna { get; }

        public MissionManager Missions(Guid avatarId) => new(_provider.Object, avatarId, new STARDNA(), Dna);

        public HolonManager Holons() => new(_provider.Object, Dna);

        public Mission SeedMission(Guid owner, long rewardXP, long rewardKarma, QuestStatus status = QuestStatus.NotStarted)
        {
            var mission = new Mission { Id = Guid.NewGuid(), Name = "mission", CreatedByAvatarId = owner, RewardXP = rewardXP, RewardKarma = rewardKarma, Status = status };
            mission.MetaData["STARNETHolonId"] = mission.Id.ToString();
            mission.MetaData["VersionSequence"] = 1;
            mission.MetaData["RewardXP"] = rewardXP;
            mission.MetaData["RewardKarma"] = rewardKarma;
            mission.MetaData["Status"] = status.ToString();
            mission.STARNETDNA = new STARNETDNA { Id = mission.Id, Name = "mission", CreatedByAvatarId = owner, VersionSequence = 1 };
            return Seed(mission);
        }

        public Quest SeedQuest(Guid owner, Guid missionId, QuestStatus status)
        {
            var quest = new Quest { Id = Guid.NewGuid(), Name = "quest", CreatedByAvatarId = owner, ParentMissionId = missionId, Status = status };
            quest.MetaData["ParentMissionId"] = missionId.ToString();
            quest.MetaData["Status"] = status.ToString();
            return Seed(quest);
        }

        public void SeedCompletionRecord(Guid missionId, Guid namedAvatar, Guid writtenBy, long score)
        {
            var record = new Holon { Id = Guid.NewGuid(), Name = "completion", CreatedByAvatarId = writtenBy };
            record.MetaData[MissionManager.CompletionEntityTypeKey] = MissionManager.CompletionEntityType;
            record.MetaData[MissionManager.CompletionMissionIdKey] = missionId.ToString();
            record.MetaData[MissionManager.CompletionAvatarIdKey] = namedAvatar.ToString();
            record.MetaData[MissionManager.CompletionScoreKey] = score.ToString();
            record.MetaData[MissionManager.CompletionCompletedOnKey] = DateTime.UtcNow.ToString("O");
            Seed(record);
        }

        public void Reparent(Guid id, Guid parentId)
        {
            var holon = Load(id);
            holon.ParentHolonId = parentId;
            Put(holon);
        }

        public QuestStatus StoredMissionStatus(Guid id) => ((Mission)Load(id)).Status;

        public int CompletionRecordCount(Guid missionId) =>
            _store.Values.Select(e => (IHolon)JsonConvert.DeserializeObject(e.Json, e.Type, Json)!)
                .Count(h => h.MetaData != null
                    && h.MetaData.TryGetValue(MissionManager.CompletionEntityTypeKey, out var type) && type?.ToString() == MissionManager.CompletionEntityType
                    && h.MetaData.TryGetValue(MissionManager.CompletionMissionIdKey, out var mission) && mission?.ToString() == missionId.ToString());

        private Holon Load(Guid id) => (Holon)JsonConvert.DeserializeObject(_store[id].Json, _store[id].Type, Json)!;

        private T Seed<T>(T holon) where T : IHolon { holon.Version = 1; holon.VersionId = Guid.NewGuid(); holon.IsNewHolon = false; Put(holon); return holon; }

        private IHolon Put(IHolon holon)
        {
            if (holon.Id == Guid.Empty) holon.Id = Guid.NewGuid();
            _store[holon.Id] = (holon.GetType(), JsonConvert.SerializeObject(holon, Json));
            return holon;
        }

        private OASISResult<IHolon> LoadById(Guid id) =>
            _store.TryGetValue(id, out var e)
                ? new OASISResult<IHolon>((IHolon)JsonConvert.DeserializeObject(e.Json, e.Type, Json)!)
                : new OASISResult<IHolon> { IsError = true, Message = "No Holon Found.", ErrorCode = OASISResultErrorCodes.RecordNotFound };

        private OASISResult<IEnumerable<IHolon>> Query(HolonType type, string? key, string? value)
        {
            var hits = new List<IHolon>();
            foreach (var e in _store.Values)
            {
                var h = (IHolon)JsonConvert.DeserializeObject(e.Json, e.Type, Json)!;
                if (type != HolonType.All && h.HolonType != type) continue;
                if (key != null && !(h.MetaData != null && h.MetaData.TryGetValue(key, out var v) && v?.ToString() == value)) continue;
                hits.Add(h);
            }
            return new OASISResult<IEnumerable<IHolon>>(hits);
        }

        public void Dispose() { }
    }
}
