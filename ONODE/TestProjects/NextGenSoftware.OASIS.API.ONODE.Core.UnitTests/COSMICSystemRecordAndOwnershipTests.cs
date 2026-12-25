using FluentAssertions;
using Moq;
using Newtonsoft.Json;
using NextGenSoftware.OASIS.API.Core.Enums;
using NextGenSoftware.OASIS.API.Core.Holons;
using NextGenSoftware.OASIS.API.Core.Interfaces;
using NextGenSoftware.OASIS.API.Core.Interfaces.Search;
using NextGenSoftware.OASIS.API.Core.Interfaces.STAR;
using NextGenSoftware.OASIS.API.Core.Managers;
using NextGenSoftware.OASIS.API.Core.Objects;
using NextGenSoftware.OASIS.API.Core.Objects.Search;
using NextGenSoftware.OASIS.API.DNA;
using NextGenSoftware.OASIS.API.ONODE.Core.Managers;
using NextGenSoftware.OASIS.API.ONODE.Core.Managers.Base;
using NextGenSoftware.OASIS.Common;
using NextGenSoftware.Utilities;

namespace NextGenSoftware.OASIS.API.ONODE.Core.UnitTests;

/// <summary>
/// The COSMIC system objects (the Omniverse, MagicVerse, The Grand Simulation) are the system's own records, never a
/// holon some avatar planted with the same type or name; and a COSMIC save or delete changes only the caller's own
/// holons and never takes the author from the body. Runs the real COSMICManager and HolonManager against a throwaway
/// in-memory storage provider.
/// </summary>
[Collection("ProviderManagerSingleton")]
public sealed class COSMICSystemRecordAndOwnershipTests
{
    private static readonly Guid AvatarA = Guid.NewGuid();
    private static readonly Guid AvatarB = Guid.NewGuid();
    private static readonly Guid WizardW = Guid.NewGuid();

    // ---- system objects ----------------------------------------------------------------------------------------

    [Fact]
    public async Task Omniverse_PlantedByAnOrdinaryAvatar_IsNeverReturned()
    {
        using var world = new CosmicWorld(WizardW);
        world.Seed(new Holon { Id = Guid.NewGuid(), Name = "Omniverse", HolonType = HolonType.Omniverse, CreatedByAvatarId = AvatarB });

        var result = await world.Cosmic(AvatarA).GetOmniverseAsync();

        result.IsError.Should().BeTrue("a holon of type Omniverse that an ordinary avatar saved is not the system's Omniverse");
        result.Message.Should().Contain("not found");
        result.Result.Should().BeNull();
    }

    [Theory]
    [InlineData("MagicVerse")]
    [InlineData("The Grand Simulation")]
    public async Task SystemMultiverse_PlantedByAnOrdinaryAvatar_IsNeverReturned(string name)
    {
        using var world = new CosmicWorld(WizardW);
        world.Seed(new Holon { Id = Guid.NewGuid(), Name = name, HolonType = HolonType.Multiverse, CreatedByAvatarId = AvatarB });

        var result = await LoadSystemMultiverse(world.Cosmic(AvatarA), name);

        result.IsError.Should().BeTrue($"a multiverse named {name} that an ordinary avatar saved is not the system's");
        result.Message.Should().Contain("not found");
    }

    [Fact]
    public async Task SystemMultiverse_TwoSystemCopies_IsAnErrorAndNeitherIsChosen()
    {
        using var world = new CosmicWorld(WizardW);
        world.Seed(new Holon { Id = Guid.NewGuid(), Name = "MagicVerse", HolonType = HolonType.Multiverse, CreatedByAvatarId = WizardW });
        world.Seed(new Holon { Id = Guid.NewGuid(), Name = "MagicVerse", HolonType = HolonType.Multiverse, CreatedByAvatarId = WizardW });

        var result = await world.Cosmic(AvatarA).GetMagicVerseAsync();

        result.IsError.Should().BeTrue();
        result.ErrorCode.Should().Be(SystemRecordLookup.AmbiguousErrorCode);
        result.Result.Should().BeNull();
    }

    [Fact]
    public async Task SystemMultiverse_SeededByAWizard_IsFoundBesideAPlantedCopy()
    {
        using var world = new CosmicWorld(WizardW);
        world.Seed(new Holon { Id = Guid.NewGuid(), Name = "MagicVerse", HolonType = HolonType.Multiverse, CreatedByAvatarId = AvatarB });
        world.Seed(new Holon { Id = Guid.NewGuid(), Name = "MagicVerse", HolonType = HolonType.Multiverse, CreatedByAvatarId = WizardW });

        var result = await world.Cosmic(AvatarA).GetMagicVerseAsync();

        result.IsError.Should().BeFalse(result.Message);
    }

    [Fact]
    public async Task SystemMultiverse_CreatedByTheSystemAccount_WinsOverAWizardsTestCopy()
    {
        var systemAccount = Guid.NewGuid();
        using var world = new CosmicWorld(WizardW);
        world.Dna.OASIS.OASISSystemAccountId = systemAccount.ToString();
        world.Seed(new Holon { Id = Guid.NewGuid(), Name = "MagicVerse", HolonType = HolonType.Multiverse, CreatedByAvatarId = systemAccount });
        world.Seed(new Holon { Id = Guid.NewGuid(), Name = "MagicVerse", HolonType = HolonType.Multiverse, CreatedByAvatarId = WizardW });

        var result = await world.Cosmic(AvatarA).GetMagicVerseAsync();

        result.IsError.Should().BeFalse("a Wizard's test record must not break the lookup for everyone: " + result.Message);
        result.ErrorCode.Should().NotBe(SystemRecordLookup.AmbiguousErrorCode);
    }

    [Fact]
    public void IsSystemMultiverse_ANameAloneIsNotEnough()
    {
        using var world = new CosmicWorld(WizardW);
        var planted = world.Seed(new Holon { Id = Guid.NewGuid(), Name = "MagicVerse", HolonType = HolonType.Multiverse, CreatedByAvatarId = AvatarB });
        var seeded = world.Seed(new Holon { Id = Guid.NewGuid(), Name = "MagicVerse", HolonType = HolonType.Multiverse, CreatedByAvatarId = WizardW });
        var cosmic = world.Cosmic(AvatarA);

        cosmic.IsSystemMultiverse(MultiverseLike(planted)).Should().BeFalse("the name is the same, but an ordinary avatar saved it");
        cosmic.IsSystemMultiverse(MultiverseLike(seeded)).Should().BeTrue();
    }

    // ---- saves -------------------------------------------------------------------------------------------------

    [Fact]
    public async Task Save_OfAnotherAvatarsHolon_IsRefusedAndTheRecordIsUnchanged()
    {
        using var world = new CosmicWorld(WizardW);
        var victim = world.Seed(new Holon { Id = Guid.NewGuid(), Name = "A's planet", HolonType = HolonType.Planet, CreatedByAvatarId = AvatarA });
        var before = world.Snapshot(victim.Id);

        var result = await world.Base(AvatarB).SaveAsCallerAsync(new Holon { Id = victim.Id, Name = "renamed by B", HolonType = HolonType.Planet, CreatedByAvatarId = AvatarB });

        result.IsError.Should().BeTrue();
        result.ErrorCode.Should().Be(CallerHolonWrites.ForbiddenCode);
        world.Snapshot(victim.Id).Should().Be(before);
    }

    [Fact]
    public void SynchronousSave_OfAnotherAvatarsHolon_IsRefusedAndTheRecordIsUnchanged()
    {
        using var world = new CosmicWorld(WizardW);
        var victim = world.Seed(new Holon { Id = Guid.NewGuid(), Name = "A's planet", HolonType = HolonType.Planet, CreatedByAvatarId = AvatarA });
        var before = world.Snapshot(victim.Id);

        var result = world.Base(AvatarB).SaveAsCaller(new Holon { Id = victim.Id, Name = "renamed by B", HolonType = HolonType.Planet, CreatedByAvatarId = AvatarB });

        result.IsError.Should().BeTrue();
        world.Snapshot(victim.Id).Should().Be(before);
    }

    [Fact]
    public async Task Save_ByTheOwner_KeepsTheOwnerAsAuthorWhateverTheBodySays()
    {
        using var world = new CosmicWorld(WizardW);
        var mine = world.Seed(new Holon { Id = Guid.NewGuid(), Name = "A's planet", HolonType = HolonType.Planet, CreatedByAvatarId = AvatarA });

        var result = await world.Base(AvatarA).SaveAsCallerAsync(new Holon { Id = mine.Id, Name = "renamed by A", HolonType = HolonType.Planet, CreatedByAvatarId = AvatarB });

        result.IsError.Should().BeFalse(result.Message);
        world.Load(mine.Id).Name.Should().Be("renamed by A");
        world.Load(mine.Id).CreatedByAvatarId.Should().Be(AvatarA, "an update cannot change who created a holon");
    }

    [Fact]
    public async Task Save_OfANewHolon_RecordsTheCallerAsAuthor()
    {
        using var world = new CosmicWorld(WizardW);

        var result = await world.Base(AvatarA).SaveAsCallerAsync(new Holon { Name = "new planet", HolonType = HolonType.Planet, CreatedByAvatarId = AvatarB });

        result.IsError.Should().BeFalse(result.Message);
        result.Result.Should().NotBeNull();
        world.Load(result.Result!.Id).CreatedByAvatarId.Should().Be(AvatarA, "a new holon belongs to the avatar that saved it, never to the body's author and never to nobody");
    }

    // ---- deletes -----------------------------------------------------------------------------------------------

    [Fact]
    public async Task Delete_OfAnotherAvatarsHolon_IsRefusedAndTheRecordIsUnchanged()
    {
        using var world = new CosmicWorld(WizardW);
        var victim = world.Seed(new Holon { Id = Guid.NewGuid(), Name = "A's omniverse", HolonType = HolonType.Omniverse, CreatedByAvatarId = AvatarA });
        var before = world.Snapshot(victim.Id);

        var result = await world.Cosmic(AvatarB).DeleteOmniverseAsync(OmniverseLike(victim));

        result.IsError.Should().BeTrue();
        result.ErrorCode.Should().Be(CallerHolonWrites.ForbiddenCode);
        world.Snapshot(victim.Id).Should().Be(before);
    }

    [Fact]
    public async Task Delete_ByTheOwner_SoftDeletesTheRecord()
    {
        using var world = new CosmicWorld(WizardW);
        var mine = world.Seed(new Holon { Id = Guid.NewGuid(), Name = "A's omniverse", HolonType = HolonType.Omniverse, CreatedByAvatarId = AvatarA });

        var result = await world.Cosmic(AvatarA).DeleteOmniverseAsync(OmniverseLike(mine));

        result.IsError.Should().BeFalse(result.Message);
        world.Load(mine.Id).DeletedDate.Should().NotBe(DateTime.MinValue);
        world.Load(mine.Id).DeletedByAvatarId.Should().Be(AvatarA);
    }

    // ---- adds through the STAR save path -----------------------------------------------------------------------

    [Fact]
    public async Task AddMultiverse_CarryingTheIdOfAnotherAvatarsMultiverse_IsRefusedBeforeAnySave()
    {
        using var world = new CosmicWorld(WizardW);
        var victim = world.Seed(new Holon { Id = Guid.NewGuid(), Name = "A's multiverse", HolonType = HolonType.Multiverse, CreatedByAvatarId = AvatarA });
        var before = world.Snapshot(victim.Id);
        var body = CelestialSpaceBody<IMultiverse>(victim.Id, "taken over by B", AvatarB);

        var result = await world.Cosmic(AvatarB).AddMultiverseAsync(OmniverseLike(new Holon { Id = Guid.NewGuid(), HolonType = HolonType.Omniverse }), body.Object);

        result.IsError.Should().BeTrue();
        result.ErrorCode.Should().Be(CallerHolonWrites.ForbiddenCode);
        body.Invocations.Should().NotContain(i => i.Method.Name.StartsWith("Save"), "nothing may be written for a caller who does not own the record");
        world.Snapshot(victim.Id).Should().Be(before);
    }

    [Fact]
    public async Task AddMultiverse_ANewOne_IsSavedThroughItsOwnSavePathAsTheCallers()
    {
        using var world = new CosmicWorld(WizardW);
        var body = CelestialSpaceBody<IMultiverse>(Guid.Empty, "B's multiverse", AvatarA);

        var result = await world.Cosmic(AvatarB).AddMultiverseAsync(OmniverseLike(new Holon { Id = Guid.NewGuid(), HolonType = HolonType.Omniverse }), body.Object);

        result.IsError.Should().BeFalse(result.Message);
        body.Invocations.Count(i => i.Method.Name == "SaveAsync").Should().Be(1);
        body.Object.CreatedByAvatarId.Should().Be(AvatarB, "the body cannot name another avatar as the author");
    }

    // ---- helpers -----------------------------------------------------------------------------------------------

    // A STAR celestial object as the COSMIC manager receives it; its own save path answers with itself.
    private static Mock<T> CelestialSpaceBody<T>(Guid id, string name, Guid claimedCreator) where T : class, ICelestialSpace
    {
        var body = new Mock<T>();
        body.SetupAllProperties();
        body.Object.Id = id;
        body.Object.Name = name;
        body.Object.CreatedByAvatarId = claimedCreator;
        body.Setup(b => b.SaveAsync(It.IsAny<bool>(), It.IsAny<bool>(), It.IsAny<int>(), It.IsAny<bool>(), It.IsAny<bool>(), It.IsAny<ProviderType>()))
            .ReturnsAsync(() => new OASISResult<ICelestialSpace>(body.Object));
        return body;
    }

    private static Task<OASISResult<IMultiverse>> LoadSystemMultiverse(COSMICManager cosmic, string name) =>
        name == "MagicVerse" ? cosmic.GetMagicVerseAsync() : cosmic.GetGrandSimulationAsync();

    // The COSMIC interfaces have no concrete type in ONODE Core, so a caller's object is stood in for by its id and name.
    private static IMultiverse MultiverseLike(IHolon holon)
    {
        var multiverse = new Mock<IMultiverse>();
        multiverse.SetupGet(m => m.Id).Returns(holon.Id);
        multiverse.SetupGet(m => m.Name).Returns(holon.Name);
        return multiverse.Object;
    }

    private static IOmiverse OmniverseLike(IHolon holon)
    {
        var omniverse = new Mock<IOmiverse>();
        omniverse.SetupGet(m => m.Id).Returns(holon.Id);
        omniverse.SetupGet(m => m.Name).Returns(holon.Name);
        omniverse.SetupGet(m => m.HolonType).Returns(holon.HolonType);
        return omniverse.Object;
    }

    /// <summary>Exposes the protected COSMICManagerBase save paths every COSMIC and STARNET manager uses.</summary>
    private sealed class CosmicBaseManager : COSMICManagerBase
    {
        public CosmicBaseManager(IOASISStorageProvider provider, Guid avatarId, OASISDNA dna) : base(provider, avatarId, dna) { }

        public Task<OASISResult<Holon>> SaveAsCallerAsync(IHolon holon) => SaveHolonAsync<Holon>(holon, AvatarId);

        public OASISResult<Holon> SaveAsCaller(IHolon holon) => SaveHolon<Holon>(holon, AvatarId);
    }

    private sealed class CosmicWorld : IDisposable
    {
        private readonly Dictionary<Guid, (Type Type, string Json)> _store = new();
        private readonly Mock<IOASISStorageProvider> _provider = new();
        private readonly HashSet<Guid> _wizards;
        private static readonly JsonSerializerSettings Json = new() { ReferenceLoopHandling = ReferenceLoopHandling.Ignore };

        public CosmicWorld(params Guid[] wizards)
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
            // Providers are registered process-wide by type; drop an earlier test's instance so this world's store is used.
            ProviderManager.Instance.UnRegisterProvider(ProviderType.MongoDBOASIS);
            ProviderManager.Instance.DefaultGlobalStorageProvider = null;
            ProviderManager.Instance.OverrideProviderType = false;
            Dna = dna;

            _provider.SetupAllProperties();
            _provider.Object.ProviderType = new EnumValue<ProviderType>(ProviderType.MongoDBOASIS);
            _provider.Object.ProviderCategory = new EnumValue<ProviderCategory>(ProviderCategory.Storage);
            _provider.Object.ProviderName = "cosmic-ownership-test";
            _provider.Object.IsProviderActivated = true;
            _provider.Setup(x => x.ActivateProvider()).Returns(new OASISResult<bool>(true));
            _provider.Setup(x => x.ActivateProviderAsync()).ReturnsAsync(new OASISResult<bool>(true));
            _provider.Setup(x => x.LoadAvatar(It.IsAny<Guid>(), It.IsAny<int>())).Returns((Guid id, int v) => AvatarResult(id));
            _provider.Setup(x => x.LoadAvatarAsync(It.IsAny<Guid>(), It.IsAny<int>())).ReturnsAsync((Guid id, int v) => AvatarResult(id));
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
            // A text search returns every stored holon of the searched type, as a provider's full-text search over an
            // empty or matching term does; the managers must decide which of them to trust.
            _provider.Setup(x => x.SearchAsync(It.IsAny<ISearchParams>(), It.IsAny<bool>(), It.IsAny<bool>(), It.IsAny<int>(), It.IsAny<bool>(), It.IsAny<int>()))
                .ReturnsAsync((ISearchParams p, bool a, bool b, int c, bool d, int v) => Search(p));
        }

        public OASISDNA Dna { get; }

        public COSMICManager Cosmic(Guid avatarId) => new(_provider.Object, avatarId, Dna);

        public CosmicBaseManager Base(Guid avatarId) => new(_provider.Object, avatarId, Dna);

        public string Snapshot(Guid id) => _store[id].Json;

        public Holon Load(Guid id) => (Holon)JsonConvert.DeserializeObject(_store[id].Json, _store[id].Type, Json)!;

        // A seeded record is one a provider has already stored: version 1 and no longer new.
        public T Seed<T>(T holon) where T : IHolon { holon.Version = 1; holon.VersionId = Guid.NewGuid(); holon.IsNewHolon = false; Put(holon); return holon; }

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

        private OASISResult<IHolon> LoadById(Guid id) =>
            _store.TryGetValue(id, out var e)
                ? new OASISResult<IHolon>((IHolon)JsonConvert.DeserializeObject(e.Json, e.Type, Json)!)
                : new OASISResult<IHolon> { IsError = true, Message = "No Holon Found.", ErrorCode = OASISResultErrorCodes.RecordNotFound };

        private OASISResult<ISearchResults> Search(ISearchParams searchParams)
        {
            var type = searchParams?.SearchGroups?.FirstOrDefault()?.HolonType ?? HolonType.All;
            var hits = new List<IHolon>();
            foreach (var e in _store.Values)
            {
                var holon = (IHolon)JsonConvert.DeserializeObject(e.Json, e.Type, Json)!;
                if (type == HolonType.All || holon.HolonType == type)
                    hits.Add(holon);
            }
            return new OASISResult<ISearchResults>(new SearchResults { SearchResultHolons = hits, NumberOfResults = hits.Count });
        }

        public void Dispose() { }
    }
}
