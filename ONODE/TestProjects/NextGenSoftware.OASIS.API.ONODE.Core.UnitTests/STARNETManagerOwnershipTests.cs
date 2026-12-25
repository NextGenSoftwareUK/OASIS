using FluentAssertions;
using Moq;
using Newtonsoft.Json;
using NextGenSoftware.OASIS.API.Core.Enums;
using NextGenSoftware.OASIS.API.Core.Holons;
using NextGenSoftware.OASIS.API.Core.Interfaces;
using NextGenSoftware.OASIS.API.Core.Interfaces.STAR;
using NextGenSoftware.OASIS.API.Core.Managers;
using NextGenSoftware.OASIS.API.Core.Objects;
using NextGenSoftware.OASIS.API.DNA;
using NextGenSoftware.OASIS.API.ONODE.Core.Holons;
using NextGenSoftware.OASIS.API.ONODE.Core.Managers;
using NextGenSoftware.OASIS.Common;
using NextGenSoftware.OASIS.STAR.DNA;
using NextGenSoftware.Utilities;
using Newtonsoft.Json.Converters;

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

    [Fact]
    public async Task CreateRefusesANestedHolonOfAnotherAvatar()
    {
        using var world = new World();
        var other = world.SeedOrdinaryHolon(AvatarA, "A private note");
        var before = world.Snapshot(other.Id);

        var body = new STARHolon { Name = "mine" };
        body.Children.Add(new Holon { Id = other.Id, Name = "replaced" });
        var options = new NextGenSoftware.OASIS.API.ONODE.Core.Objects.STARNETCreateOptions<STARHolon, STARNETDNA>
        {
            STARNETHolon = body,
            CheckIfSourcePathExists = false
        };
        var result = await world.ManagerFor(AvatarB).CreateAsync(AvatarB, "mine", "", STARHolonType.DataObject, string.Empty, options);

        result.IsError.Should().BeTrue();
        result.ErrorCode.Should().Be(CallerHolonWrites.ForbiddenCode);
        world.Snapshot(other.Id).Should().Be(before);
    }

    [Fact]
    public async Task UpdateRefusesANestedHolonOfAnotherAvatar()
    {
        using var world = new World();
        var other = world.SeedOrdinaryHolon(AvatarA, "A private note");
        var mine = world.SeedStarHolon(AvatarB, "My holon");
        var before = world.Snapshot(other.Id);
        var mineBefore = world.Snapshot(mine.Id);

        var body = (STARHolon)world.Load(mine.Id);
        body.Children.Add(new Holon { Id = other.Id, Name = "replaced" });
        var result = await world.ManagerFor(AvatarB).UpdateAsync(AvatarB, body);

        result.IsError.Should().BeTrue();
        result.ErrorCode.Should().Be(CallerHolonWrites.ForbiddenCode);
        world.Snapshot(other.Id).Should().Be(before);
        world.Snapshot(mine.Id).Should().Be(mineBefore);
    }

    [Fact]
    public async Task AddingASubQuestWithAnotherAvatarsIdIsRefused()
    {
        using var world = new World();
        var other = world.SeedOrdinaryHolon(AvatarA, "A private note");
        var parent = world.SeedQuest(AvatarB, "My quest");
        var before = world.Snapshot(other.Id);
        var parentBefore = world.Snapshot(parent.Id);

        var result = await world.QuestsFor(AvatarB).AddQuestAsync(AvatarB, parent.Id, new Quest { Id = other.Id, Name = "replaced" });

        result.IsError.Should().BeTrue();
        result.ErrorCode.Should().Be(CallerHolonWrites.ForbiddenCode);
        world.Snapshot(other.Id).Should().Be(before);
        world.Snapshot(parent.Id).Should().Be(parentBefore);
    }

    [Fact]
    public async Task RemovingAListedSubQuestThatIsAnotherAvatarsHolonIsRefused()
    {
        using var world = new World();
        var other = world.SeedOrdinaryHolon(AvatarA, "A private note");
        var parent = world.SeedQuest(AvatarB, "My quest", new Quest { Id = other.Id, Name = "replaced" });
        var before = world.Snapshot(other.Id);
        var parentBefore = world.Snapshot(parent.Id);

        var result = await world.QuestsFor(AvatarB).RemoveQuestAsync(AvatarB, parent.Id, other.Id);

        result.IsError.Should().BeTrue();
        result.ErrorCode.Should().Be(CallerHolonWrites.ForbiddenCode);
        world.Snapshot(other.Id).Should().Be(before);
        world.Snapshot(parent.Id).Should().Be(parentBefore);
    }

    [Fact]
    public async Task RemovingYourOwnSubQuestStillWorks()
    {
        using var world = new World();
        var child = world.SeedQuest(AvatarB, "My step");
        var parent = world.SeedQuest(AvatarB, "My quest", child);

        var result = await world.QuestsFor(AvatarB).RemoveQuestAsync(AvatarB, parent.Id, child.Id);

        result.IsError.Should().BeFalse(result.Message);
    }

    [Fact]
    public async Task CreateIsRefusedWhileTheIdLookupFails()
    {
        using var world = new World();
        var id = Guid.NewGuid();
        world.FailingIds.Add(id);
        var options = new NextGenSoftware.OASIS.API.ONODE.Core.Objects.STARNETCreateOptions<STARHolon, STARNETDNA>
        {
            STARNETHolon = new STARHolon { Id = id, Name = "mine" },
            CheckIfSourcePathExists = false
        };

        var result = await world.ManagerFor(AvatarB).CreateAsync(AvatarB, "mine", "", STARHolonType.DataObject, string.Empty, options);

        result.IsError.Should().BeTrue();
        world.Contains(id).Should().BeFalse();
    }

    [Fact]
    public async Task ANewNestedHolonIsRecordedAsTheCallers()
    {
        using var world = new World();
        var body = new STARHolon { Name = "mine" };
        body.Children.Add(new Holon { Id = Guid.NewGuid(), Name = "new child", CreatedByAvatarId = AvatarA });
        var options = new NextGenSoftware.OASIS.API.ONODE.Core.Objects.STARNETCreateOptions<STARHolon, STARNETDNA>
        {
            STARNETHolon = body,
            CheckIfSourcePathExists = false
        };

        await world.ManagerFor(AvatarB).CreateAsync(AvatarB, "mine", "", STARHolonType.DataObject, string.Empty, options);

        body.Children[0].CreatedByAvatarId.Should().Be(AvatarB);
    }

    [Fact]
    public async Task AnOwnerCanStillUpdateARecordWithTheirOwnChild()
    {
        using var world = new World();
        var child = world.SeedOrdinaryHolon(AvatarB, "My child");
        var mine = world.SeedStarHolon(AvatarB, "My holon");
        var body = (STARHolon)world.Load(mine.Id);
        body.Children.Add(world.Load(child.Id));

        var result = await world.ManagerFor(AvatarB).UpdateAsync(AvatarB, body);

        result.IsError.Should().BeFalse(result.Message);
    }

    [Fact]
    public void SynchronousCreateAndUpdateRefuseAnotherAvatarsNestedHolon()
    {
        using var world = new World();
        var other = world.SeedOrdinaryHolon(AvatarA, "A private note");
        var mine = world.SeedStarHolon(AvatarB, "My holon");
        var before = world.Snapshot(other.Id);

        var created = new STARHolon { Name = "mine" };
        created.Children.Add(new Holon { Id = other.Id, Name = "replaced" });
        var createResult = world.ManagerFor(AvatarB).Create(AvatarB, "mine", "", STARHolonType.DataObject, string.Empty,
            newHolon: created, checkIfSourcePathExists: false);
        var updated = (STARHolon)world.Load(mine.Id);
        updated.Children.Add(new Holon { Id = other.Id, Name = "replaced" });
        var updateResult = world.ManagerFor(AvatarB).Update(AvatarB, updated);

        createResult.ErrorCode.Should().Be(CallerHolonWrites.ForbiddenCode);
        updateResult.ErrorCode.Should().Be(CallerHolonWrites.ForbiddenCode);
        world.Snapshot(other.Id).Should().Be(before);
    }

    [Fact]
    public async Task CreateSavesANestedHolonWithNoId()
    {
        using var world = new World();
        var child = new Holon { Id = Guid.Empty, Name = "child" };
        var body = new STARHolon { Name = "mine" };
        body.Children.Add(child);
        var options = new NextGenSoftware.OASIS.API.ONODE.Core.Objects.STARNETCreateOptions<STARHolon, STARNETDNA>
        {
            STARNETHolon = body,
            CheckIfSourcePathExists = false
        };

        var result = await world.ManagerFor(AvatarB).CreateAsync(AvatarB, "mine", "", STARHolonType.DataObject, string.Empty, options);

        result.IsError.Should().BeFalse(result.Message);
        child.Id.Should().NotBeEmpty();
        var stored = world.Load(child.Id);
        stored.CreatedByAvatarId.Should().Be(AvatarB);
        stored.ParentHolonId.Should().Be(result.Result.Id);
    }

    [Fact]
    public async Task UpdateSavesANestedHolonWithNoId()
    {
        using var world = new World();
        var mine = world.SeedStarHolon(AvatarB, "My holon");
        var child = new Holon { Id = Guid.Empty, Name = "child" };
        var manager = world.ManagerFor(AvatarB);
        var loaded = await manager.LoadAsync(AvatarB, mine.Id);
        loaded.IsError.Should().BeFalse(loaded.Message);
        loaded.Result.Children.Add(child);

        var result = await manager.UpdateAsync(AvatarB, loaded.Result);

        result.IsError.Should().BeFalse(result.Message);
        child.Id.Should().NotBeEmpty();
        var stored = world.Load(child.Id);
        stored.CreatedByAvatarId.Should().Be(AvatarB);
        stored.ParentHolonId.Should().Be(mine.Id);
    }

    [Fact]
    public async Task CreateSavesANestedHolonWithAnUnusedId()
    {
        using var world = new World();
        var child = new Holon { Id = Guid.NewGuid(), Name = "child" };
        var body = new STARHolon { Name = "mine" };
        body.Children.Add(child);
        var options = new NextGenSoftware.OASIS.API.ONODE.Core.Objects.STARNETCreateOptions<STARHolon, STARNETDNA>
        {
            STARNETHolon = body,
            CheckIfSourcePathExists = false
        };

        var result = await world.ManagerFor(AvatarB).CreateAsync(AvatarB, "mine", "", STARHolonType.DataObject, string.Empty, options);

        result.IsError.Should().BeFalse(result.Message);
        child.Id.Should().NotBeEmpty();
        var stored = world.Load(child.Id);
        stored.CreatedByAvatarId.Should().Be(AvatarB);
        stored.ParentHolonId.Should().Be(result.Result.Id);
    }

    [Fact]
    public async Task UpdateSavesANestedHolonWithAnUnusedId()
    {
        using var world = new World();
        var mine = world.SeedStarHolon(AvatarB, "My holon");
        var child = new Holon { Id = Guid.NewGuid(), Name = "child" };
        var manager = world.ManagerFor(AvatarB);
        var loaded = await manager.LoadAsync(AvatarB, mine.Id);
        loaded.IsError.Should().BeFalse(loaded.Message);
        loaded.Result.Children.Add(child);

        var result = await manager.UpdateAsync(AvatarB, loaded.Result);

        result.IsError.Should().BeFalse(result.Message);
        child.Id.Should().NotBeEmpty();
        var stored = world.Load(child.Id);
        stored.CreatedByAvatarId.Should().Be(AvatarB);
        stored.ParentHolonId.Should().Be(mine.Id);
    }

    [Fact]
    public async Task CreateSavesANestedHolonThatIsAlreadyTheirs()
    {
        using var world = new World();
        var child = new Holon { Id = world.SeedOrdinaryHolon(AvatarB, "My child").Id, Name = "child" };
        var body = new STARHolon { Name = "mine" };
        body.Children.Add(child);
        var options = new NextGenSoftware.OASIS.API.ONODE.Core.Objects.STARNETCreateOptions<STARHolon, STARNETDNA>
        {
            STARNETHolon = body,
            CheckIfSourcePathExists = false
        };

        var result = await world.ManagerFor(AvatarB).CreateAsync(AvatarB, "mine", "", STARHolonType.DataObject, string.Empty, options);

        result.IsError.Should().BeFalse(result.Message);
        child.Id.Should().NotBeEmpty();
        var stored = world.Load(child.Id);
        stored.CreatedByAvatarId.Should().Be(AvatarB);
        stored.ParentHolonId.Should().Be(result.Result.Id);
    }

    [Fact]
    public async Task UpdateSavesANestedHolonThatIsAlreadyTheirs()
    {
        using var world = new World();
        var mine = world.SeedStarHolon(AvatarB, "My holon");
        var child = new Holon { Id = world.SeedOrdinaryHolon(AvatarB, "My child").Id, Name = "child" };
        var manager = world.ManagerFor(AvatarB);
        var loaded = await manager.LoadAsync(AvatarB, mine.Id);
        loaded.IsError.Should().BeFalse(loaded.Message);
        loaded.Result.Children.Add(child);

        var result = await manager.UpdateAsync(AvatarB, loaded.Result);

        result.IsError.Should().BeFalse(result.Message);
        child.Id.Should().NotBeEmpty();
        var stored = world.Load(child.Id);
        stored.CreatedByAvatarId.Should().Be(AvatarB);
        stored.ParentHolonId.Should().Be(mine.Id);
    }

    // ---- throwaway in-memory world ------------------------------------------------------------------------------

    private sealed class World : IDisposable
    {
        private readonly Dictionary<Guid, (Type Type, string Json)> _store = new();
        private readonly Mock<IOASISStorageProvider> _provider = new();
        private static readonly JsonSerializerSettings Json = new() { ReferenceLoopHandling = ReferenceLoopHandling.Ignore, Converters = { new QuestConverter() } };

        public World()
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

            _provider.SetupAllProperties();
            _provider.Object.ProviderType = new EnumValue<ProviderType>(ProviderType.MongoDBOASIS);
            _provider.Object.ProviderCategory = new EnumValue<ProviderCategory>(ProviderCategory.Storage);
            _provider.Object.ProviderName = "starnet-ownership-test";
            _provider.Object.IsProviderActivated = true;
            _provider.Setup(x => x.ActivateProvider()).Returns(new OASISResult<bool>(true));
            _provider.Setup(x => x.ActivateProviderAsync()).ReturnsAsync(new OASISResult<bool>(true));
            // A create reads its caller's account.
            _provider.Setup(x => x.LoadAvatarAsync(It.IsAny<Guid>(), It.IsAny<int>()))
                .ReturnsAsync((Guid id, int v) => new OASISResult<IAvatar>(new Avatar { Id = id, Username = "caller" }));

            _provider.Setup(x => x.SaveHolon(It.IsAny<IHolon>(), It.IsAny<bool>(), It.IsAny<bool>(), It.IsAny<int>(), It.IsAny<bool>(), It.IsAny<bool>()))
                .Returns((IHolon h, bool a, bool b, int c, bool d, bool e) => new OASISResult<IHolon>(Save(h, a, b)));
            _provider.Setup(x => x.SaveHolonAsync(It.IsAny<IHolon>(), It.IsAny<bool>(), It.IsAny<bool>(), It.IsAny<int>(), It.IsAny<bool>(), It.IsAny<bool>()))
                .ReturnsAsync((IHolon h, bool a, bool b, int c, bool d, bool e) => new OASISResult<IHolon>(Save(h, a, b)));
            _provider.Setup(x => x.LoadHolon(It.IsAny<Guid>(), It.IsAny<bool>(), It.IsAny<bool>(), It.IsAny<int>(), It.IsAny<bool>(), It.IsAny<bool>(), It.IsAny<int>()))
                .Returns((Guid id, bool a, bool b, int c, bool d, bool e, int v) => LoadById(id));
            _provider.Setup(x => x.LoadHolonAsync(It.IsAny<Guid>(), It.IsAny<bool>(), It.IsAny<bool>(), It.IsAny<int>(), It.IsAny<bool>(), It.IsAny<bool>(), It.IsAny<int>()))
                .ReturnsAsync((Guid id, bool a, bool b, int c, bool d, bool e, int v) => LoadById(id));
            // Test holons have no stored children.
            _provider.Setup(x => x.LoadHolonsForParent(It.IsAny<Guid>(), It.IsAny<HolonType>(), It.IsAny<bool>(), It.IsAny<bool>(), It.IsAny<int>(), It.IsAny<int>(), It.IsAny<bool>(), It.IsAny<bool>(), It.IsAny<int>()))
                .Returns(() => new OASISResult<IEnumerable<IHolon>>(new List<IHolon>()));
            _provider.Setup(x => x.LoadHolonsForParentAsync(It.IsAny<Guid>(), It.IsAny<HolonType>(), It.IsAny<bool>(), It.IsAny<bool>(), It.IsAny<int>(), It.IsAny<int>(), It.IsAny<bool>(), It.IsAny<bool>(), It.IsAny<int>()))
                .ReturnsAsync(() => new OASISResult<IEnumerable<IHolon>>(new List<IHolon>()));
            _provider.Setup(x => x.LoadHolonsByMetaData(It.IsAny<string>(), It.IsAny<string>(), It.IsAny<HolonType>(), It.IsAny<bool>(), It.IsAny<bool>(), It.IsAny<int>(), It.IsAny<int>(), It.IsAny<bool>(), It.IsAny<bool>(), It.IsAny<int>()))
                .Returns((string k, string v, HolonType t, bool a, bool b, int c, int d, bool e, bool f, int g) => Query(t, new Dictionary<string, string> { [k] = v }));
            _provider.Setup(x => x.LoadHolonsByMetaDataAsync(It.IsAny<string>(), It.IsAny<string>(), It.IsAny<HolonType>(), It.IsAny<bool>(), It.IsAny<bool>(), It.IsAny<int>(), It.IsAny<int>(), It.IsAny<bool>(), It.IsAny<bool>(), It.IsAny<int>()))
                .ReturnsAsync((string k, string v, HolonType t, bool a, bool b, int c, int d, bool e, bool f, int g) => Query(t, new Dictionary<string, string> { [k] = v }));
            _provider.Setup(x => x.LoadHolonsByMetaData(It.IsAny<Dictionary<string, string>>(), It.IsAny<MetaKeyValuePairMatchMode>(), It.IsAny<HolonType>(), It.IsAny<bool>(), It.IsAny<bool>(), It.IsAny<int>(), It.IsAny<int>(), It.IsAny<bool>(), It.IsAny<bool>(), It.IsAny<int>()))
                .Returns((Dictionary<string, string> m, MetaKeyValuePairMatchMode mode, HolonType t, bool a, bool b, int c, int d, bool e, bool f, int g) => Query(t, m));
            _provider.Setup(x => x.LoadHolonsByMetaDataAsync(It.IsAny<Dictionary<string, string>>(), It.IsAny<MetaKeyValuePairMatchMode>(), It.IsAny<HolonType>(), It.IsAny<bool>(), It.IsAny<bool>(), It.IsAny<int>(), It.IsAny<int>(), It.IsAny<bool>(), It.IsAny<bool>(), It.IsAny<int>()))
                .ReturnsAsync((Dictionary<string, string> m, MetaKeyValuePairMatchMode mode, HolonType t, bool a, bool b, int c, int d, bool e, bool f, int g) => Query(t, m));
        }

        public OASISDNA Dna { get; }

        public HashSet<Guid> FailingIds { get; } = new();

        public QuestManager QuestsFor(Guid avatarId) { SignIn(avatarId); return new(_provider.Object, avatarId, new STARDNA(), Dna); }

        public Quest SeedQuest(Guid owner, string name, params IQuest[] quests)
        {
            var quest = new Quest { Id = Guid.NewGuid(), Name = name, CreatedByAvatarId = owner };
            foreach (var child in quests)
                quest.Quests.Add(child);
            // The sub-quest list is stored as a JSON string in the metadata, which is where a load reads it from.
            quest.MetaData["Quests"] = System.Text.Json.JsonSerializer.Serialize(quest.Quests);
            quest.MetaData["STARNETHolonId"] = quest.Id.ToString();
            quest.MetaData["VersionSequence"] = 1;
            quest.STARNETDNA = new STARNETDNA { Id = quest.Id, Name = name, CreatedByAvatarId = owner, VersionSequence = 1 };
            return Seed(quest);
        }

        private sealed class QuestConverter : CustomCreationConverter<IQuest>
        {
            public override IQuest Create(Type objectType) => new Quest();
        }

        public STARHolonManager ManagerFor(Guid avatarId) { SignIn(avatarId); return new(_provider.Object, avatarId, new STARDNA(), Dna); }

        // A save takes its avatar from the request, which the API middleware sets for every signed-in call.
        private static void SignIn(Guid avatarId) => NextGenSoftware.OASIS.API.Core.OASISRequestContext.CurrentAvatarId = avatarId;

        public bool Contains(Guid id) => _store.ContainsKey(id);
        public string Snapshot(Guid id) => _store[id].Json;
        public Holon Load(Guid id) => (Holon)JsonConvert.DeserializeObject(_store[id].Json, _store[id].Type, Json)!;

        private IHolon Put(IHolon holon)
        {
            if (holon.Id == Guid.Empty) holon.Id = Guid.NewGuid();
            _store[holon.Id] = (holon.GetType(), JsonConvert.SerializeObject(holon, Json));
            return holon;
        }

        // Like a real provider, a save that asks for children writes each nested holon as its own record.
        private IHolon Save(IHolon holon, bool saveChildren, bool recursive)
        {
            IHolon saved = Put(holon);
            if (saveChildren && holon.Children != null)
                foreach (IHolon child in holon.Children)
                    Save(child, recursive, recursive);
            return saved;
        }

        private OASISResult<IHolon> LoadById(Guid id) =>
            FailingIds.Contains(id) ? new OASISResult<IHolon> { IsError = true, Message = "The store did not answer." } :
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

        public void Dispose() => NextGenSoftware.OASIS.API.Core.OASISRequestContext.CurrentAvatarId = null;
    }
}
