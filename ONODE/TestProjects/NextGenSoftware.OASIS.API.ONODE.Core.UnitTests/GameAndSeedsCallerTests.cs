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
/// The game and seeds managers act for their own avatar (a Wizard's manager may act for others), keep game state per
/// avatar, bound it, and store what they save as the avatar's. Runs the real managers against a throwaway in-memory provider.
/// </summary>
[Collection("ProviderManagerSingleton")]
public sealed class GameAndSeedsCallerTests
{
    // ---- seeds -------------------------------------------------------------------------------------------------

    [Fact]
    public async Task Seeds_SavingForAnotherAvatar_IsRefusedAndNothingIsStored()
    {
        Guid a = Guid.NewGuid(), b = Guid.NewGuid();
        using var world = new CallerWorld();

        var async = await world.Seeds(a).SaveSeedTransactionAsync(b, "b", 1000, "not mine");
        var sync = world.Seeds(a).SaveSeedTransaction(b, "b", 1000, "not mine");

        async.IsError.Should().BeTrue();
        async.ErrorCode.Should().Be(SeedsManager.RecordRequiresWizardErrorCode);
        sync.IsError.Should().BeTrue();
        world.CountWithParent(b).Should().Be(0);
    }

    [Fact]
    public async Task Seeds_ReadingAnotherAvatarsTransactions_IsRefused()
    {
        Guid a = Guid.NewGuid(), b = Guid.NewGuid(), wizard = Guid.NewGuid();
        using var world = new CallerWorld(wizard);
        (await world.Seeds(wizard).SaveSeedTransactionAsync(b, "avatar", 5, "granted")).IsError.Should().BeFalse();

        var async = await world.Seeds(a).LoadSeedTransactionsForAvatarAsync(b);
        var sync = world.Seeds(a).LoadSeedTransactionsForAvatar(b);

        async.IsError.Should().BeTrue();
        async.ErrorCode.Should().Be(CallerHolonWrites.ForbiddenCode);
        async.Result.Should().BeNull();
        sync.IsError.Should().BeTrue();
    }

    [Fact]
    public async Task Seeds_AWizardRecords_AndTheOwnerReadsButCannotRecord()
    {
        Guid a = Guid.NewGuid(), b = Guid.NewGuid(), wizard = Guid.NewGuid();
        using var world = new CallerWorld(wizard);

        var own = await world.Seeds(a).SaveSeedTransactionAsync(a, "avatar", 5, "mine");
        var byWizard = await world.Seeds(wizard).SaveSeedTransactionAsync(a, "avatar", 7, "granted");
        var read = await world.Seeds(a).LoadSeedTransactionsForAvatarAsync(a);

        own.ErrorCode.Should().Be(SeedsManager.RecordRequiresWizardErrorCode);
        byWizard.IsError.Should().BeFalse(byWizard.Message);
        read.IsError.Should().BeFalse(read.Message);
        read.Result.Should().ContainSingle();
    }

    // ---- games -------------------------------------------------------------------------------------------------

    [Fact]
    public async Task Game_AManagerRefusesToActForAnotherAvatar()
    {
        Guid a = Guid.NewGuid(), b = Guid.NewGuid(), game = Guid.NewGuid();
        using var world = new CallerWorld();
        world.AddGame(game);
        var manager = world.Games(a);

        var level = await manager.LoadLevelAsync(game, "E1M1", b);
        var area = await manager.LoadAreaAsync(game, 1, 2, 3, 10, b);
        var volume = await manager.SetMasterVolumeAsync(game, b, 0.1);
        var karma = await manager.GetAvatarKarmaAsync(b);

        foreach (var (isError, errorCode) in new[] { (level.IsError, level.ErrorCode), (area.IsError, area.ErrorCode),
                     (volume.IsError, volume.ErrorCode), (karma.IsError, karma.ErrorCode) })
        {
            isError.Should().BeTrue();
            errorCode.Should().Be(CallerHolonWrites.ForbiddenCode);
        }
        world.CountOfType(HolonType.GameArea).Should().Be(0);
    }

    [Fact]
    public async Task Game_AWizardsManagerMayActForAnotherAvatar()
    {
        Guid b = Guid.NewGuid(), wizard = Guid.NewGuid(), game = Guid.NewGuid();
        using var world = new CallerWorld(wizard);
        world.AddGame(game);

        var level = await world.Games(wizard).LoadLevelAsync(game, "E1M1", b);

        level.IsError.Should().BeFalse(level.Message);
    }

    [Fact]
    public async Task Game_AnAreaIsStoredAsItsAvatarsAndOnlyThatAvatarCanUnloadIt()
    {
        Guid a = Guid.NewGuid(), b = Guid.NewGuid(), game = Guid.NewGuid();
        using var world = new CallerWorld();
        world.AddGame(game);

        var loaded = await world.Games(a).LoadAreaAsync(game, 1, 2, 3, 10, a);
        loaded.IsError.Should().BeFalse(loaded.Message);
        var stored = world.Load(loaded.Result);
        stored.CreatedByAvatarId.Should().Be(a, "a game area belongs to the avatar that loaded it");
        stored.HolonType.Should().Be(HolonType.GameArea);

        var byOther = await world.Games(b).UnloadAreaAsync(game, loaded.Result);
        var byOwner = await world.Games(a).UnloadAreaAsync(game, loaded.Result);

        byOther.IsError.Should().BeTrue("one avatar cannot unload another avatar's area");
        byOwner.IsError.Should().BeFalse(byOwner.Message);
    }

    [Fact]
    public async Task Game_LevelsAreKeptPerAvatarAndBounded()
    {
        Guid a = Guid.NewGuid(), b = Guid.NewGuid(), game = Guid.NewGuid();
        using var world = new CallerWorld();
        world.AddGame(game);
        var mine = world.Games(a);
        for (int i = 0; i < GameManager.MaxLoadedLevelsPerGame; i++)
            (await mine.LoadLevelAsync(game, $"L{i}", a)).IsError.Should().BeFalse();

        var overLimit = await mine.LoadLevelAsync(game, "one too many", a);
        var otherAvatar = await world.Games(b).LoadLevelAsync(game, "L0", b);
        await world.Games(b).UnloadLevelAsync(game, "L0");
        var stillFull = await mine.LoadLevelAsync(game, "one too many", a);

        overLimit.IsError.Should().BeTrue();
        overLimit.ErrorCode.Should().Be(GameManager.StateLimitErrorCode);
        otherAvatar.IsError.Should().BeFalse("another avatar's levels are its own");
        stillFull.ErrorCode.Should().Be(GameManager.StateLimitErrorCode, "another avatar unloading L0 unloads its own L0, not this avatar's");
    }

    [Fact]
    public async Task Game_AreasAreBoundedPerAvatar()
    {
        Guid a = Guid.NewGuid(), b = Guid.NewGuid(), game = Guid.NewGuid();
        using var world = new CallerWorld();
        world.AddGame(game);
        var mine = world.Games(a);
        for (int i = 0; i < GameManager.MaxLoadedAreasPerAvatar; i++)
            (await mine.LoadAreaAsync(game, i, 0, 0, 1, a)).IsError.Should().BeFalse();

        var overLimit = await mine.LoadAreaAsync(game, -1, 0, 0, 1, a);
        var otherAvatar = await world.Games(b).LoadAreaAsync(game, -1, 0, 0, 1, b);

        overLimit.IsError.Should().BeTrue();
        overLimit.ErrorCode.Should().Be(GameManager.StateLimitErrorCode);
        otherAvatar.IsError.Should().BeFalse(otherAvatar.Message);
    }

    [Fact]
    public async Task Game_AnUnpublishedGameOfAnotherAvatar_CannotHaveAreasOrLevelsLoaded()
    {
        Guid a = Guid.NewGuid(), author = Guid.NewGuid(), game = Guid.NewGuid();
        using var world = new CallerWorld();
        world.AddGame(game, createdBy: author, published: false);

        (await world.Games(a).LoadAreaAsync(game, 1, 2, 3, 10, a)).IsError.Should().BeTrue();
        (await world.Games(a).LoadLevelAsync(game, "E1M1", a)).IsError.Should().BeTrue();
        (await world.Games(author).LoadLevelAsync(game, "E1M1", author)).IsError.Should().BeFalse("its author may use it");
    }

    [Fact]
    public async Task Game_LoadingAndUnloadingAreasInALoop_DoesNotStoreAnAreaHolonForEachCall()
    {
        Guid a = Guid.NewGuid(), game = Guid.NewGuid();
        using var world = new CallerWorld();
        world.AddGame(game);
        var mine = world.Games(a);

        for (int i = 0; i < 300; i++)
        {
            var loaded = await mine.LoadAreaAsync(game, i, 0, 0, 1, a);
            loaded.IsError.Should().BeFalse(loaded.Message);
            (await mine.UnloadAreaAsync(game, loaded.Result)).IsError.Should().BeFalse();
        }

        world.CountOfType(HolonType.GameArea).Should().Be(0, "unloading an area removes its record");
    }

    [Fact]
    public async Task Game_AreaAndLevelState_IsNotKeptForAGameThatDoesNotExist()
    {
        Guid a = Guid.NewGuid();
        using var world = new CallerWorld();
        var mine = world.Games(a);

        var area = await mine.LoadAreaAsync(Guid.NewGuid(), 1, 2, 3, 10, a);
        var level = await mine.LoadLevelAsync(Guid.NewGuid(), "E1M1", a);

        area.IsError.Should().BeTrue();
        level.IsError.Should().BeTrue();
        world.CountOfType(HolonType.GameArea).Should().Be(0);
    }

    [Fact]
    public async Task Game_LevelsAreBoundedAcrossAllOfAnAvatarsGames()
    {
        Guid a = Guid.NewGuid();
        using var world = new CallerWorld();
        var mine = world.Games(a);
        for (int i = 0; i < GameManager.MaxLoadedLevelsPerAvatar; i++)
        {
            var game = Guid.NewGuid();
            world.AddGame(game);
            (await mine.LoadLevelAsync(game, "L", a)).IsError.Should().BeFalse();
        }

        var another = Guid.NewGuid();
        world.AddGame(another);
        var over = await mine.LoadLevelAsync(another, "L", a);

        over.ErrorCode.Should().Be(GameManager.StateLimitErrorCode);
    }

    [Fact]
    public async Task Game_ConcurrentAreaLoads_NeverPassTheCap()
    {
        Guid a = Guid.NewGuid(), game = Guid.NewGuid();
        using var world = new CallerWorld();
        world.AddGame(game);
        var mine = world.Games(a);

        var results = await Task.WhenAll(Enumerable.Range(0, GameManager.MaxLoadedAreasPerAvatar + 40)
            .Select(i => mine.LoadAreaAsync(game, i, 0, 0, 1, a)));

        results.Count(r => !r.IsError).Should().Be(GameManager.MaxLoadedAreasPerAvatar);
    }

    private sealed class CallerWorld : IDisposable
    {
        private readonly Dictionary<Guid, (Type Type, string Json)> _store = new();
        private readonly Mock<IOASISStorageProvider> _provider = new();
        private readonly HashSet<Guid> _wizards;
        private static readonly JsonSerializerSettings Json = new() { ReferenceLoopHandling = ReferenceLoopHandling.Ignore };

        public CallerWorld(params Guid[] wizards)
        {
            _wizards = new HashSet<Guid>(wizards);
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
            _provider.Object.ProviderName = "caller-test";
            _provider.Object.IsProviderActivated = true;
            _provider.Setup(x => x.ActivateProvider()).Returns(new OASISResult<bool>(true));
            _provider.Setup(x => x.ActivateProviderAsync()).ReturnsAsync(new OASISResult<bool>(true));
            _provider.Setup(x => x.LoadAvatar(It.IsAny<Guid>(), It.IsAny<int>())).Returns((Guid id, int v) => AvatarResult(id));
            _provider.Setup(x => x.LoadAvatarAsync(It.IsAny<Guid>(), It.IsAny<int>())).ReturnsAsync((Guid id, int v) => AvatarResult(id));
            ProviderManager.Instance.IsAutoFailOverEnabled = ProviderManager.Instance.IsAutoReplicationEnabled = ProviderManager.Instance.IsAutoLoadBalanceEnabled = false;
            ProviderManager.Instance.RegisterProvider(_provider.Object);
            ProviderManager.Instance.SetAndActivateCurrentStorageProvider(_provider.Object);
            typeof(AvatarManager).GetField("_instance", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Static)!.SetValue(null, null);

            _provider.Setup(x => x.LoadHolonsByMetaDataAsync(It.IsAny<string>(), It.IsAny<string>(), It.IsAny<HolonType>(), It.IsAny<bool>(), It.IsAny<bool>(), It.IsAny<int>(), It.IsAny<int>(), It.IsAny<bool>(), It.IsAny<bool>(), It.IsAny<int>()))
                .ReturnsAsync((string key, string value, HolonType type, bool a, bool b, int c, int d, bool e, bool f, int g) => ByMeta(key, value, type));
            _provider.Setup(x => x.LoadHolonsByMetaData(It.IsAny<string>(), It.IsAny<string>(), It.IsAny<HolonType>(), It.IsAny<bool>(), It.IsAny<bool>(), It.IsAny<int>(), It.IsAny<int>(), It.IsAny<bool>(), It.IsAny<bool>(), It.IsAny<int>()))
                .Returns((string key, string value, HolonType type, bool a, bool b, int c, int d, bool e, bool f, int g) => ByMeta(key, value, type));
            _provider.Setup(x => x.LoadHolonsByMetaDataAsync(It.IsAny<Dictionary<string, string>>(), It.IsAny<MetaKeyValuePairMatchMode>(), It.IsAny<HolonType>(), It.IsAny<bool>(), It.IsAny<bool>(), It.IsAny<int>(), It.IsAny<int>(), It.IsAny<bool>(), It.IsAny<bool>(), It.IsAny<int>()))
                .ReturnsAsync((Dictionary<string, string> pairs, MetaKeyValuePairMatchMode m, HolonType type, bool a, bool b, int c, int d, bool e, bool f, int g) => ByMeta(pairs, type));
            _provider.Setup(x => x.LoadHolonsByMetaData(It.IsAny<Dictionary<string, string>>(), It.IsAny<MetaKeyValuePairMatchMode>(), It.IsAny<HolonType>(), It.IsAny<bool>(), It.IsAny<bool>(), It.IsAny<int>(), It.IsAny<int>(), It.IsAny<bool>(), It.IsAny<bool>(), It.IsAny<int>()))
                .Returns((Dictionary<string, string> pairs, MetaKeyValuePairMatchMode m, HolonType type, bool a, bool b, int c, int d, bool e, bool f, int g) => ByMeta(pairs, type));
            _provider.Setup(x => x.DeleteHolon(It.IsAny<Guid>())).Returns((Guid id) => Remove(id));
            _provider.Setup(x => x.DeleteHolonAsync(It.IsAny<Guid>())).ReturnsAsync((Guid id) => Remove(id));
            _provider.Setup(x => x.SaveHolon(It.IsAny<IHolon>(), It.IsAny<bool>(), It.IsAny<bool>(), It.IsAny<int>(), It.IsAny<bool>(), It.IsAny<bool>()))
                .Returns((IHolon h, bool a, bool b, int c, bool d, bool e) => new OASISResult<IHolon>(Put(h)));
            _provider.Setup(x => x.SaveHolonAsync(It.IsAny<IHolon>(), It.IsAny<bool>(), It.IsAny<bool>(), It.IsAny<int>(), It.IsAny<bool>(), It.IsAny<bool>()))
                .ReturnsAsync((IHolon h, bool a, bool b, int c, bool d, bool e) => new OASISResult<IHolon>(Put(h)));
            _provider.Setup(x => x.LoadHolon(It.IsAny<Guid>(), It.IsAny<bool>(), It.IsAny<bool>(), It.IsAny<int>(), It.IsAny<bool>(), It.IsAny<bool>(), It.IsAny<int>()))
                .Returns((Guid id, bool a, bool b, int c, bool d, bool e, int v) => LoadById(id));
            _provider.Setup(x => x.LoadHolonAsync(It.IsAny<Guid>(), It.IsAny<bool>(), It.IsAny<bool>(), It.IsAny<int>(), It.IsAny<bool>(), It.IsAny<bool>(), It.IsAny<int>()))
                .ReturnsAsync((Guid id, bool a, bool b, int c, bool d, bool e, int v) => LoadById(id));
            _provider.Setup(x => x.LoadHolonsForParent(It.IsAny<Guid>(), It.IsAny<HolonType>(), It.IsAny<bool>(), It.IsAny<bool>(), It.IsAny<int>(), It.IsAny<int>(), It.IsAny<bool>(), It.IsAny<bool>(), It.IsAny<int>()))
                .Returns((Guid id, HolonType t, bool a, bool b, int c, int d, bool e, bool f, int g) => Children(id));
            _provider.Setup(x => x.LoadHolonsForParentAsync(It.IsAny<Guid>(), It.IsAny<HolonType>(), It.IsAny<bool>(), It.IsAny<bool>(), It.IsAny<int>(), It.IsAny<int>(), It.IsAny<bool>(), It.IsAny<bool>(), It.IsAny<int>()))
                .ReturnsAsync((Guid id, HolonType t, bool a, bool b, int c, int d, bool e, bool f, int g) => Children(id));
        }

        public OASISDNA Dna { get; }

        /// <summary>Stores a game with this id, so game calls naming it find a game.</summary>
        public void AddGame(Guid id, Guid? createdBy = null, bool published = true)
        {
            var dna = new STARNETDNA { Id = id, Name = "test game", Version = "1.0.0", CreatedByAvatarId = createdBy ?? Guid.NewGuid(), PublishedOnSTARNET = published, PublishedOn = published ? DateTime.UtcNow : DateTime.MinValue };
            Put(new Game
            {
                Id = id, Name = "test game", HolonType = HolonType.Game, CreatedByAvatarId = dna.CreatedByAvatarId,
                MetaData = new Dictionary<string, object> { ["STARNETHolonId"] = id.ToString(), ["GameDNAJSON"] = JsonConvert.SerializeObject(dna) }
            });
        }

        public SeedsManager Seeds(Guid avatarId) => new(_provider.Object, avatarId, Dna);

        public GameManager Games(Guid avatarId) => new(_provider.Object, avatarId, new STARDNA(), Dna);

        public Holon Load(Guid id) => (Holon)JsonConvert.DeserializeObject(_store[id].Json, _store[id].Type, Json)!;

        public int CountWithParent(Guid parentId) => All().Count(h => h.ParentHolonId == parentId);

        public int CountOfType(HolonType type) => All().Count(h => h.HolonType == type);

        private IEnumerable<IHolon> All() => _store.Values.Select(e => (IHolon)JsonConvert.DeserializeObject(e.Json, e.Type, Json)!).ToList();

        private OASISResult<IAvatar> AvatarResult(Guid id) =>
            new(new Avatar
            {
                Id = id, Username = "avatar", Email = "avatar@example.org",
                AvatarType = new EnumValue<AvatarType>(_wizards.Contains(id) ? AvatarType.Wizard : AvatarType.User)
            }) { IsLoaded = true };

        private IHolon Put(IHolon holon)
        {
            if (holon.Id == Guid.Empty) holon.Id = Guid.NewGuid();
            _store[holon.Id] = (holon.GetType(), JsonConvert.SerializeObject(holon, Json));
            return holon;
        }

        private OASISResult<IEnumerable<IHolon>> ByMeta(string key, string value, HolonType type) =>
            new(All().Where(h => (type == HolonType.All || h.HolonType == type) && h.MetaData != null &&
                                 h.MetaData.TryGetValue(key, out var v) && string.Equals(v?.ToString(), value, StringComparison.Ordinal)).ToList());

        private OASISResult<IEnumerable<IHolon>> ByMeta(Dictionary<string, string> pairs, HolonType type) =>
            new(All().Where(h => (type == HolonType.All || h.HolonType == type) && h.MetaData != null &&
                                 pairs.All(p => h.MetaData.TryGetValue(p.Key, out var v) && string.Equals(v?.ToString(), p.Value, StringComparison.Ordinal))).ToList());

        private OASISResult<IHolon> Remove(Guid id)
        {
            var found = LoadById(id);
            _store.Remove(id);
            return found;
        }

        private OASISResult<IHolon> LoadById(Guid id) =>
            _store.TryGetValue(id, out var e)
                ? new OASISResult<IHolon>((IHolon)JsonConvert.DeserializeObject(e.Json, e.Type, Json)!)
                : new OASISResult<IHolon> { IsError = true, Message = "No Holon Found.", ErrorCode = OASISResultErrorCodes.RecordNotFound };

        private OASISResult<IEnumerable<IHolon>> Children(Guid parentId) =>
            new(All().Where(h => h.ParentHolonId == parentId).ToList());

        public void Dispose() { }
    }
}
