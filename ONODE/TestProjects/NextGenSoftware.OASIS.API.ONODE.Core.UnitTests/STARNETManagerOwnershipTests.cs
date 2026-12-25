using FluentAssertions;
using Moq;
using Newtonsoft.Json;
using NextGenSoftware.OASIS.API.Core;
using NextGenSoftware.OASIS.API.Core.Enums;
using NextGenSoftware.OASIS.API.Core.Holons;
using NextGenSoftware.OASIS.API.Core.Interfaces;
using NextGenSoftware.OASIS.API.Core.Managers;
using NextGenSoftware.OASIS.API.Core.Objects;
using NextGenSoftware.OASIS.API.DNA;
using NextGenSoftware.OASIS.API.ONODE.Core.Holons;
using NextGenSoftware.OASIS.API.ONODE.Core.Managers;
using NextGenSoftware.OASIS.API.ONODE.Core.Managers.Base;
using NextGenSoftware.OASIS.Common;
using NextGenSoftware.OASIS.STAR.DNA;
using NextGenSoftware.Utilities;

namespace NextGenSoftware.OASIS.API.ONODE.Core.UnitTests;

[CollectionDefinition("ProviderManagerSingleton", DisableParallelization = true)]
public sealed class ProviderManagerSingletonCollection { }

/// <summary>
/// STARNET update and delete may only touch an existing record of the manager's own STARNET type that the caller owns.
/// Runs the real STARHolonManager and HolonManager against a throwaway in-memory storage provider.
/// </summary>
[Collection("ProviderManagerSingleton")]
public sealed class STARNETManagerOwnershipTests
{
    private static readonly Guid AvatarA = Guid.NewGuid();
    private static readonly Guid AvatarB = Guid.NewGuid();

    // ---- update ----------------------------------------------------------------------------------------------

    [Fact]
    public async Task OtherAvatarCannotOverwriteAnOrdinaryHolonThroughUpdate()
    {
        using var world = new World();
        var victim = world.SeedOrdinaryHolon(AvatarA, "A private note");
        var before = world.Snapshot(victim.Id);

        var attack = new STARHolon { Id = victim.Id, Name = "overwritten by B", CreatedByAvatarId = AvatarB };
        var result = await world.ManagerFor(AvatarB).UpdateAsync(AvatarB, attack);

        result.IsError.Should().BeTrue();
        result.ErrorCode.Should().Be(OASISResultErrorCodes.RecordNotFound);
        world.Snapshot(victim.Id).Should().Be(before);
    }

    [Fact]
    public void OtherAvatarCannotOverwriteAnOrdinaryHolonThroughSynchronousUpdate()
    {
        using var world = new World();
        var victim = world.SeedOrdinaryHolon(AvatarA, "A private note");
        var before = world.Snapshot(victim.Id);

        var attack = new STARHolon { Id = victim.Id, Name = "overwritten by B", CreatedByAvatarId = AvatarB };
        var result = world.ManagerFor(AvatarB).Update(AvatarB, attack);

        result.IsError.Should().BeTrue();
        world.Snapshot(victim.Id).Should().Be(before);
    }

    [Fact]
    public async Task UpdateRefusesAStarnetRecordOfADifferentType()
    {
        using var world = new World();
        var plugin = world.SeedPlugin(AvatarA, "A plugin");
        var before = world.Snapshot(plugin.Id);

        var attack = new STARHolon { Id = plugin.Id, Name = "now a holon", CreatedByAvatarId = AvatarA };
        var result = await world.ManagerFor(AvatarA).UpdateAsync(AvatarA, attack);

        result.IsError.Should().BeTrue();
        result.ErrorCode.Should().Be(OASISResultErrorCodes.RecordNotFound);
        world.Snapshot(plugin.Id).Should().Be(before);
    }

    [Fact]
    public async Task UpdateNeverCreatesARecordForAnUnknownId()
    {
        using var world = new World();
        var attack = new STARHolon { Id = Guid.NewGuid(), Name = "brand new", CreatedByAvatarId = AvatarB };

        var result = await world.ManagerFor(AvatarB).UpdateAsync(AvatarB, attack);

        result.IsError.Should().BeTrue();
        result.ErrorCode.Should().Be(OASISResultErrorCodes.RecordNotFound);
        world.Contains(attack.Id).Should().BeFalse();
    }

    [Fact]
    public async Task OtherAvatarCannotUpdateAStarnetRecordOwnedBySomeoneElse()
    {
        using var world = new World();
        var record = world.SeedStarHolon(AvatarA, "A holon", published: true);
        var before = world.Snapshot(record.Id);

        var attack = new STARHolon { Id = record.Id, Name = "overwritten by B", CreatedByAvatarId = AvatarB };
        var result = await world.ManagerFor(AvatarB).UpdateAsync(AvatarB, attack);

        result.IsError.Should().BeTrue();
        result.ErrorCode.Should().Be(STARHolonManager.PermissionDeniedErrorCode);
        world.Snapshot(record.Id).Should().Be(before);
    }

    [Fact]
    public async Task OwnerCanStillUpdateTheirOwnRecord()
    {
        using var world = new World();
        var record = world.SeedStarHolon(AvatarA, "Original name");

        var edit = new STARHolon { Id = record.Id, Name = "Renamed by A", Description = "edited", CreatedByAvatarId = AvatarA };
        var result = await world.ManagerFor(AvatarA).UpdateAsync(AvatarA, edit);

        result.IsError.Should().BeFalse(result.Message + " :: " + string.Join(" | ", result.InnerMessages));
        world.Load(record.Id).Name.Should().Be("Renamed by A");
    }

    // ---- delete ----------------------------------------------------------------------------------------------

    [Fact]
    public async Task DeleteDoesNotRemoveAHolonNamedByAnInstalledRecordThatAnotherAvatarPlanted()
    {
        using var world = new World();
        var victim = world.SeedOrdinaryHolon(AvatarA, "A private note");
        var attackersOwn = world.SeedStarHolon(AvatarB, "B holon");
        world.SeedInstalledRecord(AvatarB, attackersOwn.Id, downloadedHolonId: victim.Id);
        var before = world.Snapshot(victim.Id);

        var result = await world.ManagerFor(AvatarB).DeleteAsync(AvatarB, attackersOwn.Id, 0);

        world.Snapshot(victim.Id).Should().Be(before);
        world.Load(victim.Id).DeletedByAvatarId.Should().Be(Guid.Empty);
        result.InnerMessages.Concat(new[] { result.Message ?? string.Empty }).Should().Contain(m => m.Contains(victim.Id.ToString()));
    }

    [Fact]
    public async Task DeleteIgnoresAnotherAvatarsInstalledRecordForTheSameItem()
    {
        using var world = new World();
        var mine = world.SeedStarHolon(AvatarA, "A holon");
        var othersDownload = world.SeedDownloadedRecord(AvatarB);
        world.SeedInstalledRecord(AvatarB, mine.Id, othersDownload.Id);

        var result = await world.ManagerFor(AvatarA).DeleteAsync(AvatarA, mine.Id, 0);

        result.IsError.Should().BeFalse(result.Message + " :: " + string.Join(" | ", result.InnerMessages));
        world.Load(othersDownload.Id).DeletedByAvatarId.Should().Be(Guid.Empty);
    }

    [Fact]
    public async Task DeleteRefusesAStarnetRecordOwnedBySomeoneElse()
    {
        using var world = new World();
        var record = world.SeedStarHolon(AvatarA, "A holon", published: true);
        var before = world.Snapshot(record.Id);

        var result = await world.ManagerFor(AvatarB).DeleteAsync(AvatarB, record.Id, 0);

        result.IsError.Should().BeTrue();
        world.Snapshot(record.Id).Should().Be(before);
    }

    [Fact]
    public async Task DeleteWithASuppliedHolonObjectUsesTheStoredRecordNotTheClaimedOwner()
    {
        using var world = new World();
        var victim = world.SeedOrdinaryHolon(AvatarA, "A private note");
        var before = world.Snapshot(victim.Id);

        var forged = new STARHolon { Id = victim.Id, Name = "forged", CreatedByAvatarId = AvatarB };
        forged.STARNETDNA = new STARNETDNA { Id = victim.Id, CreatedByAvatarId = AvatarB };
        var result = await world.ManagerFor(AvatarB).DeleteAsync(AvatarB, forged, 0);

        result.IsError.Should().BeTrue();
        world.Snapshot(victim.Id).Should().Be(before);
    }

    [Fact]
    public void SynchronousDeleteWithASuppliedHolonObjectUsesTheStoredRecordNotTheClaimedOwner()
    {
        using var world = new World();
        var victim = world.SeedOrdinaryHolon(AvatarA, "A private note");
        var before = world.Snapshot(victim.Id);

        var forged = new STARHolon { Id = victim.Id, Name = "forged", CreatedByAvatarId = AvatarB };
        forged.STARNETDNA = new STARNETDNA { Id = victim.Id, CreatedByAvatarId = AvatarB };
        var result = world.ManagerFor(AvatarB).Delete(AvatarB, forged, 0);

        result.IsError.Should().BeTrue();
        world.Snapshot(victim.Id).Should().Be(before);
    }

    [Fact]
    public async Task OwnerCanStillDeleteTheirOwnRecord()
    {
        using var world = new World();
        var record = world.SeedStarHolon(AvatarA, "A holon");

        var result = await world.ManagerFor(AvatarA).DeleteAsync(AvatarA, record.Id, 0);

        result.IsError.Should().BeFalse(result.Message + " :: " + string.Join(" | ", result.InnerMessages));
        world.Load(record.Id).DeletedByAvatarId.Should().Be(AvatarA);
    }

    [Fact]
    public void OwnerCanStillDeleteTheirOwnRecordSynchronously()
    {
        using var world = new World();
        var record = world.SeedStarHolon(AvatarA, "A holon");

        var result = world.ManagerFor(AvatarA).Delete(AvatarA, record.Id, 0);

        result.IsError.Should().BeFalse(result.Message + " :: " + string.Join(" | ", result.InnerMessages));
        world.Load(record.Id).DeletedByAvatarId.Should().Be(AvatarA);
    }

    [Fact]
    public async Task OwnerCanDeleteTheirOwnInstalledAndDownloadedRecords()
    {
        using var world = new World();
        var record = world.SeedStarHolon(AvatarA, "A holon");
        var download = world.SeedDownloadedRecord(AvatarA);
        var installed = world.SeedInstalledRecord(AvatarA, record.Id, download.Id);

        var result = await world.ManagerFor(AvatarA).DeleteAsync(AvatarA, record.Id, 0);

        result.IsError.Should().BeFalse(result.Message + " :: " + string.Join(" | ", result.InnerMessages));
        world.Load(record.Id).DeletedByAvatarId.Should().Be(AvatarA);
        world.Load(installed.Id).DeletedByAvatarId.Should().Be(AvatarA);
        world.Load(download.Id).DeletedByAvatarId.Should().Be(AvatarA);
    }

    // ---- create ----------------------------------------------------------------------------------------------

    [Fact]
    public async Task CreateWithACallerChosenIdNeverOverwritesAnExistingHolon()
    {
        using var world = new World();
        var victim = world.SeedOrdinaryHolon(AvatarA, "A private note");
        var before = world.Snapshot(victim.Id);

        var options = new NextGenSoftware.OASIS.API.ONODE.Core.Objects.STARNETCreateOptions<STARHolon, STARNETDNA>
        {
            STARNETHolon = new STARHolon { Id = victim.Id, Name = "overwritten by B" },
            CheckIfSourcePathExists = false
        };
        var result = await world.ManagerFor(AvatarB).CreateAsync(AvatarB, "overwritten by B", "", STARHolonType.DataObject, string.Empty, options);

        result.IsError.Should().BeTrue();
        world.Snapshot(victim.Id).Should().Be(before);
    }

    // ---- throwaway in-memory world ------------------------------------------------------------------------------

    // ---- a chain the node does not name ----------------------------------------------------------------------

    private const string ChainRefusal = "only a Wizard can write to it";

    [Theory]
    [InlineData(ProviderType.SolanaOASIS, ProviderCategory.Blockchain, false, true)]
    [InlineData(ProviderType.SolanaOASIS, ProviderCategory.Blockchain, true, false)]
    [InlineData(ProviderType.IPFSOASIS, ProviderCategory.StorageAndNetwork, false, false)]
    [InlineData(ProviderType.MongoDBOASIS, ProviderCategory.Storage, false, false)]
    public async Task OnlyAWizardMayCreateEditCloneOrSaveOnAChainTheNodeDoesNotName(
        ProviderType store, ProviderCategory category, bool wizard, bool refused)
    {
        using var world = new World(hyperDriveV2: true);
        world.AddStore(store, category);
        world.SignIn(AvatarA, wizard ? AvatarType.Wizard : AvatarType.User);
        var seeded = world.SeedStarHolon(AvatarA, "A holon");
        var manager = world.ManagerFor(AvatarA);

        var outcomes = new Dictionary<string, (bool Error, string Message)>();
        void Record<T>(string route, OASISResult<T> result) => outcomes[route] = (result.IsError, result.Message ?? "");

        Record("create", await manager.CreateAsync(AvatarA, "New", "New holon", HolonType.Holon, "", providerType: store));
        Record("edit", await manager.EditAsync(AvatarA, seeded,
            new STARNETDNA { Id = seeded.Id, Name = "A holon", CreatedByAvatarId = AvatarA, VersionSequence = 1 }, store));
        Record("clone", await manager.CloneAsync(AvatarA, seeded.Id, "Copy", store));
        Record("COSMIC save", await new CosmicSaves(world.Store, AvatarA, world.Dna)
            .Save(new Holon { Name = "A record", HolonType = HolonType.Holon }, AvatarA, store));

        foreach (var (route, outcome) in outcomes)
            outcome.Message.Contains(ChainRefusal).Should().Be(refused, $"{route}: {outcome.Message}");
        if (refused)
        {
            outcomes.Values.Should().OnlyContain(outcome => outcome.Error);
            world.WritesTo(store).Should().Be(0);
        }
        else
        {
            string.Join(" | ", outcomes.Where(o => o.Value.Error).Select(o => o.Key + ": " + o.Value.Message)).Should().BeEmpty();
            world.WritesTo(store).Should().BeGreaterThan(0);
        }
    }

    private sealed class CosmicSaves : COSMICManagerBase
    {
        public CosmicSaves(IOASISStorageProvider store, Guid avatarId, OASISDNA dna) : base(store, avatarId, dna) { }

        public Task<OASISResult<Holon>> Save(Holon holon, Guid avatarId, ProviderType providerType) =>
            SaveHolonAsync<Holon>(holon, avatarId, providerType);
    }

    private sealed class World : IDisposable
    {
        private readonly Dictionary<Guid, (Type Type, string Json)> _store = new();
        private readonly Mock<IOASISStorageProvider> _provider = new();
        private static readonly JsonSerializerSettings Json = new() { ReferenceLoopHandling = ReferenceLoopHandling.Ignore };

        private readonly Dictionary<ProviderType, Mock<IOASISStorageProvider>> _stores = new();
        private readonly IAvatar? _previousAvatar = OASISRequestContext.CurrentAvatar;
        private readonly Guid? _previousAvatarId = OASISRequestContext.CurrentAvatarId;
        private readonly bool _v2;
        private readonly OASISDNA? _holonDna, _avatarDna;

        public World(bool hyperDriveV2 = false)
        {
            var dna = new OASISDNA
            {
                OASIS = new NextGenSoftware.OASIS.API.DNA.OASIS
                {
                    StorageProviders = new StorageProviderSettings { LogSwitchingProviders = false, ActivateProviderTimeOutSeconds = 5, ProviderMethodCallTimeOutSeconds = 10 }
                }
            };
            ProviderManager.Instance.OASISDNA = dna;
            // The manager registers providers process-wide by type; drop any earlier test's instance so this world's store is the one used.
            ProviderManager.Instance.UnRegisterProvider(ProviderType.MongoDBOASIS);
            ProviderManager.Instance.DefaultGlobalStorageProvider = null;
            ProviderManager.Instance.OverrideProviderType = false;
            Dna = dna;

            _stores[ProviderType.MongoDBOASIS] = _provider;
            Configure(_provider, ProviderType.MongoDBOASIS, ProviderCategory.Storage);
            if (hyperDriveV2)
            {
                dna.OASIS.HyperDriveMode = HyperDriveModes.V2;
                ProviderManager.Instance.RegisterProvider(_provider.Object);
                ProviderManager.Instance.SetAndActivateCurrentStorageProvider(ProviderType.MongoDBOASIS);
                _v2 = true;
                (_holonDna, _avatarDna) = (HolonManager.Instance.OASISDNA, AvatarManager.Instance.OASISDNA);
                HolonManager.Instance.OASISDNA = dna;
                AvatarManager.Instance.OASISDNA = dna;
            }
        }

        private void Configure(Mock<IOASISStorageProvider> provider, ProviderType type, ProviderCategory category)
        {
            provider.SetupAllProperties();
            provider.Object.ProviderType = new EnumValue<ProviderType>(type);
            provider.Object.ProviderCategory = new EnumValue<ProviderCategory>(category);
            provider.Object.ProviderName = "starnet-ownership-test";
            provider.Object.IsProviderActivated = true;
            provider.Setup(x => x.ActivateProvider()).Returns(new OASISResult<bool>(true));
            provider.Setup(x => x.ActivateProviderAsync()).ReturnsAsync(new OASISResult<bool>(true));

            provider.Setup(x => x.SaveHolon(It.IsAny<IHolon>(), It.IsAny<bool>(), It.IsAny<bool>(), It.IsAny<int>(), It.IsAny<bool>(), It.IsAny<bool>()))
                .Returns((IHolon h, bool a, bool b, int c, bool d, bool e) => new OASISResult<IHolon>(Put(h)));
            provider.Setup(x => x.SaveHolonAsync(It.IsAny<IHolon>(), It.IsAny<bool>(), It.IsAny<bool>(), It.IsAny<int>(), It.IsAny<bool>(), It.IsAny<bool>()))
                .ReturnsAsync((IHolon h, bool a, bool b, int c, bool d, bool e) => new OASISResult<IHolon>(Put(h)));
            provider.Setup(x => x.LoadHolon(It.IsAny<Guid>(), It.IsAny<bool>(), It.IsAny<bool>(), It.IsAny<int>(), It.IsAny<bool>(), It.IsAny<bool>(), It.IsAny<int>()))
                .Returns((Guid id, bool a, bool b, int c, bool d, bool e, int v) => LoadById(id));
            provider.Setup(x => x.LoadHolonAsync(It.IsAny<Guid>(), It.IsAny<bool>(), It.IsAny<bool>(), It.IsAny<int>(), It.IsAny<bool>(), It.IsAny<bool>(), It.IsAny<int>()))
                .ReturnsAsync((Guid id, bool a, bool b, int c, bool d, bool e, int v) => LoadById(id));
            // Test holons have no stored children.
            provider.Setup(x => x.LoadHolonsForParent(It.IsAny<Guid>(), It.IsAny<HolonType>(), It.IsAny<bool>(), It.IsAny<bool>(), It.IsAny<int>(), It.IsAny<int>(), It.IsAny<bool>(), It.IsAny<bool>(), It.IsAny<int>()))
                .Returns(() => new OASISResult<IEnumerable<IHolon>>(new List<IHolon>()));
            provider.Setup(x => x.LoadHolonsForParentAsync(It.IsAny<Guid>(), It.IsAny<HolonType>(), It.IsAny<bool>(), It.IsAny<bool>(), It.IsAny<int>(), It.IsAny<int>(), It.IsAny<bool>(), It.IsAny<bool>(), It.IsAny<int>()))
                .ReturnsAsync(() => new OASISResult<IEnumerable<IHolon>>(new List<IHolon>()));
            provider.Setup(x => x.LoadHolonsByMetaData(It.IsAny<string>(), It.IsAny<string>(), It.IsAny<HolonType>(), It.IsAny<bool>(), It.IsAny<bool>(), It.IsAny<int>(), It.IsAny<int>(), It.IsAny<bool>(), It.IsAny<bool>(), It.IsAny<int>()))
                .Returns((string k, string v, HolonType t, bool a, bool b, int c, int d, bool e, bool f, int g) => Query(t, new Dictionary<string, string> { [k] = v }));
            provider.Setup(x => x.LoadHolonsByMetaDataAsync(It.IsAny<string>(), It.IsAny<string>(), It.IsAny<HolonType>(), It.IsAny<bool>(), It.IsAny<bool>(), It.IsAny<int>(), It.IsAny<int>(), It.IsAny<bool>(), It.IsAny<bool>(), It.IsAny<int>()))
                .ReturnsAsync((string k, string v, HolonType t, bool a, bool b, int c, int d, bool e, bool f, int g) => Query(t, new Dictionary<string, string> { [k] = v }));
            provider.Setup(x => x.LoadHolonsByMetaData(It.IsAny<Dictionary<string, string>>(), It.IsAny<MetaKeyValuePairMatchMode>(), It.IsAny<HolonType>(), It.IsAny<bool>(), It.IsAny<bool>(), It.IsAny<int>(), It.IsAny<int>(), It.IsAny<bool>(), It.IsAny<bool>(), It.IsAny<int>()))
                .Returns((Dictionary<string, string> m, MetaKeyValuePairMatchMode mode, HolonType t, bool a, bool b, int c, int d, bool e, bool f, int g) => Query(t, m));
            provider.Setup(x => x.LoadHolonsByMetaDataAsync(It.IsAny<Dictionary<string, string>>(), It.IsAny<MetaKeyValuePairMatchMode>(), It.IsAny<HolonType>(), It.IsAny<bool>(), It.IsAny<bool>(), It.IsAny<int>(), It.IsAny<int>(), It.IsAny<bool>(), It.IsAny<bool>(), It.IsAny<int>()))
                .ReturnsAsync((Dictionary<string, string> m, MetaKeyValuePairMatchMode mode, HolonType t, bool a, bool b, int c, int d, bool e, bool f, int g) => Query(t, m));

            OASISResult<IAvatar> Caller(Guid id) => new(new Avatar { Id = id, Username = "owner" });
            provider.Setup(x => x.LoadAvatar(It.IsAny<Guid>(), It.IsAny<int>())).Returns((Guid id, int v) => Caller(id));
            provider.Setup(x => x.LoadAvatarAsync(It.IsAny<Guid>(), It.IsAny<int>())).ReturnsAsync((Guid id, int v) => Caller(id));
        }

        public IOASISStorageProvider Store => _provider.Object;

        /// <summary>Registers another store over the same records; the Mongo store is already there.</summary>
        public void AddStore(ProviderType type, ProviderCategory category)
        {
            if (_stores.ContainsKey(type)) return;
            var added = _stores[type] = new Mock<IOASISStorageProvider>();
            Configure(added, type, category);
            ProviderManager.Instance.UnRegisterProvider(type);
            ProviderManager.Instance.RegisterProvider(added.Object);
        }

        public int WritesTo(ProviderType type) => _stores[type].Invocations.Count(call => call.Method.Name.StartsWith("SaveHolon"));

        public void SignIn(Guid avatarId, AvatarType type)
        {
            OASISRequestContext.CurrentAvatarId = avatarId;
            OASISRequestContext.CurrentAvatar = new Avatar { Id = avatarId, AvatarType = new EnumValue<AvatarType>(type) };
        }

        public OASISDNA Dna { get; }

        public STARHolonManager ManagerFor(Guid avatarId) => new(_provider.Object, avatarId, new STARDNA(), Dna);

        public bool Contains(Guid id) => _store.ContainsKey(id);
        public string Snapshot(Guid id) => _store[id].Json;
        public Holon Load(Guid id) => (Holon)JsonConvert.DeserializeObject(_store[id].Json, _store[id].Type, Json)!;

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

        private OASISResult<IEnumerable<IHolon>> Query(HolonType type, Dictionary<string, string> meta)
        {
            var hits = new List<IHolon>();
            foreach (var e in _store.Values)
            {
                var h = (IHolon)JsonConvert.DeserializeObject(e.Json, e.Type, Json)!;
                if (type != HolonType.All && h.HolonType != type) continue;
                if (meta.All(kv => h.MetaData != null && h.MetaData.TryGetValue(kv.Key, out var v) && v?.ToString() == kv.Value))
                    hits.Add(h);
            }
            return new OASISResult<IEnumerable<IHolon>>(hits);
        }

        public Holon SeedOrdinaryHolon(Guid owner, string name) =>
            Seed(new Holon { Id = Guid.NewGuid(), Name = name, HolonType = HolonType.Holon, CreatedByAvatarId = owner });

        public STARHolon SeedStarHolon(Guid owner, string name, bool published = false)
        {
            var holon = new STARHolon { Id = Guid.NewGuid(), Name = name, CreatedByAvatarId = owner };
            holon.MetaData["STARNETHolonId"] = holon.Id.ToString();
            holon.MetaData["VersionSequence"] = 1;
            holon.STARNETDNA = new STARNETDNA { Id = holon.Id, Name = name, CreatedByAvatarId = owner, PublishedOnSTARNET = published, PublishedOn = published ? DateTime.UtcNow : DateTime.MinValue, VersionSequence = 1 };
            return Seed(holon);
        }

        public Plugin SeedPlugin(Guid owner, string name)
        {
            var plugin = new Plugin { Id = Guid.NewGuid(), Name = name, CreatedByAvatarId = owner };
            plugin.MetaData["STARNETHolonId"] = plugin.Id.ToString();
            plugin.STARNETDNA = new STARNETDNA { Id = plugin.Id, Name = name, CreatedByAvatarId = owner };
            return Seed(plugin);
        }

        public DownloadedHolon SeedDownloadedRecord(Guid downloadedBy) =>
            Seed(WithMeta(new DownloadedHolon { Id = Guid.NewGuid(), Name = "downloaded", DownloadedBy = downloadedBy, CreatedByAvatarId = downloadedBy }, "DownloadedBy", downloadedBy.ToString()));

        private static T WithMeta<T>(T holon, string key, string value) where T : IHolon { holon.MetaData[key] = value; return holon; }

        public InstalledHolon SeedInstalledRecord(Guid installedBy, Guid starnetHolonId, Guid downloadedHolonId)
        {
            var installed = new InstalledHolon { Id = Guid.NewGuid(), Name = "installed", InstalledBy = installedBy, CreatedByAvatarId = installedBy, DownloadedSTARNETHolonId = downloadedHolonId };
            // [CustomOASISProperty] values are persisted in MetaData, which is what a real provider hands back.
            installed.MetaData["InstalledBy"] = installedBy.ToString();
            installed.MetaData["DownloadedSTARNETHolonId"] = downloadedHolonId.ToString();
            installed.MetaData["STARNETHolonId"] = starnetHolonId.ToString();
            installed.MetaData["VersionSequence"] = 0;
            return Seed(installed);
        }

        private T Seed<T>(T holon) where T : IHolon { Put(holon); return holon; }

        public void Dispose()
        {
            OASISRequestContext.CurrentAvatar = _previousAvatar;
            OASISRequestContext.CurrentAvatarId = _previousAvatarId;
            foreach (var type in _stores.Keys.Where(type => type != ProviderType.MongoDBOASIS))
                ProviderManager.Instance.UnRegisterProvider(type);
            if (_v2)
                (HolonManager.Instance.OASISDNA, AvatarManager.Instance.OASISDNA) = (_holonDna!, _avatarDna!);
        }
    }
}
