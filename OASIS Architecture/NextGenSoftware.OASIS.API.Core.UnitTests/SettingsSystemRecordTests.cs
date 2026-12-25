using FluentAssertions;
using Moq;
using Newtonsoft.Json;
using NextGenSoftware.OASIS.API.Core.Enums;
using NextGenSoftware.OASIS.API.Core.Holons;
using NextGenSoftware.OASIS.API.Core.Interfaces;
using NextGenSoftware.OASIS.API.Core.Managers;
using NextGenSoftware.OASIS.API.Core.Serialization;
using NextGenSoftware.OASIS.API.DNA;
using NextGenSoftware.OASIS.Common;
using NextGenSoftware.Utilities;

namespace NextGenSoftware.OASIS.API.Core.UnitTests;

/// <summary>
/// Settings records sit at ids anyone can compute (MD5 of avatar and category), so only the system may write one and
/// every reader refuses a holon at such an id that the system did not write. Also: a caller save leaves the deletion
/// fields to the delete paths, and DeletedByAvatar is never loaded or serialized. Legacy HolonManager over a provider
/// that stores and returns copies, as a database does.
/// </summary>
public class SettingsSystemRecordTests
{
    private const string Karma = "karma";

    private sealed class Rig
    {
        public readonly Dictionary<Guid, string> Store = new();
        public HolonManager Holons = null!;
        public KarmaManager KarmaManager = null!;

        public IHolon? Stored(Guid id) => Store.TryGetValue(id, out var json) ? StoredRecordJson.Deserialize<Holon>(json) : null;
        public void Put(IHolon holon) => Store[holon.Id] = StoredRecordJson.Serialize(holon);
    }

    private static Rig CreateRig()
    {
        var rig = new Rig();
        var dna = new OASISDNA { OASIS = new NextGenSoftware.OASIS.API.DNA.OASIS {
            HyperDriveMode = HyperDriveModes.Legacy,
            StorageProviders = new StorageProviderSettings { LogSwitchingProviders = false } } };
        var provider = new Mock<IOASISStorageProvider>();
        provider.As<NextGenSoftware.OASIS.API.Core.Interfaces.IPrivateAccountStore>(); provider.SetupAllProperties();
        provider.Object.ProviderType = new EnumValue<ProviderType>(ProviderType.SQLLiteDBOASIS);
        provider.Object.ProviderCategory = new EnumValue<ProviderCategory>(ProviderCategory.Storage);
        provider.Object.ProviderName = "settings-controlled-store"; provider.Object.IsProviderActivated = true;
        provider.Setup(p => p.ActivateProvider()).Returns(new OASISResult<bool>(true));
        // No avatar holds any of these ids: a real store answers that with a coded not-found.
        OASISResult<NextGenSoftware.OASIS.API.Core.Interfaces.IAvatar> NoAvatar() => new() { IsError = true, ErrorCode = OASISResultErrorCodes.RecordNotFound };
        provider.Setup(x => x.LoadAvatar(It.IsAny<Guid>(), It.IsAny<int>())).Returns(() => NoAvatar());
        provider.Setup(x => x.LoadAvatarAsync(It.IsAny<Guid>(), It.IsAny<int>())).ReturnsAsync(() => NoAvatar());
        OASISResult<IHolon> Read(Guid id)
        {
            var found = rig.Stored(id);
            return found == null
                ? new OASISResult<IHolon> { IsError = true, ErrorCode = OASISResultErrorCodes.RecordNotFound }
                : new OASISResult<IHolon>(found) { IsLoaded = true };
        }
        OASISResult<IHolon> Write(IHolon holon)
        {
            rig.Put(holon);
            return new OASISResult<IHolon>(holon) { IsSaved = true, SavedCount = 1 };
        }
        provider.Setup(p => p.LoadHolon(It.IsAny<Guid>(), It.IsAny<bool>(), It.IsAny<bool>(), It.IsAny<int>(), It.IsAny<bool>(), It.IsAny<bool>(), It.IsAny<int>()))
            .Returns((Guid id, bool a, bool b, int c, bool d, bool e, int f) => Read(id));
        provider.Setup(p => p.LoadHolonAsync(It.IsAny<Guid>(), It.IsAny<bool>(), It.IsAny<bool>(), It.IsAny<int>(), It.IsAny<bool>(), It.IsAny<bool>(), It.IsAny<int>()))
            .ReturnsAsync((Guid id, bool a, bool b, int c, bool d, bool e, int f) => Read(id));
        provider.Setup(p => p.SaveHolon(It.IsAny<IHolon>(), It.IsAny<bool>(), It.IsAny<bool>(), It.IsAny<int>(), It.IsAny<bool>(), It.IsAny<bool>()))
            .Returns((IHolon h, bool a, bool b, int c, bool d, bool e) => Write(h));
        provider.Setup(p => p.SaveHolonAsync(It.IsAny<IHolon>(), It.IsAny<bool>(), It.IsAny<bool>(), It.IsAny<int>(), It.IsAny<bool>(), It.IsAny<bool>()))
            .ReturnsAsync((IHolon h, bool a, bool b, int c, bool d, bool e) => Write(h));
        var providers = new ProviderManager(null, dna) { IsAutoFailOverEnabled = false, IsAutoReplicationEnabled = false, IsAutoLoadBalanceEnabled = false };
        providers.RegisterProvider(provider.Object);
        providers.SetAndActivateCurrentStorageProvider(provider.Object).IsError.Should().BeFalse();
        rig.Holons = new HolonManager(null, dna, providers);
        rig.KarmaManager = new KarmaManager(provider.Object, dna, providers);
        return rig;
    }

    // MD5 of "settings:{avatar}:{category}", the id every settings reader loads.
    private static Guid SettingsId(Guid avatarId, string category)
    {
        using var md5 = System.Security.Cryptography.MD5.Create();
        return new Guid(md5.ComputeHash(System.Text.Encoding.UTF8.GetBytes($"settings:{avatarId}:{category}")));
    }

    private static Holon PlantedAt(Guid id, params (string Key, object Value)[] metadata)
    {
        var holon = new Holon { Id = id, Name = "planted" };
        foreach (var (key, value) in metadata) holon.MetaData[key] = value;
        return holon;
    }

    // 1 -----------------------------------------------------------------------------------------------------------

    [Fact]
    public async Task AnOrdinaryCallerCannotPlantAnotherAvatarsKarmaRecord()
    {
        var rig = CreateRig();
        var attacker = Guid.NewGuid(); var victim = Guid.NewGuid();

        var planted = await rig.Holons.SaveHolonForCallerAsync(
            PlantedAt(SettingsId(victim, Karma), ("totalKarma", 1L)), attacker, callerIsWizard: false);

        // The save of a not-yet-existing id is allowed (it is just a holon), but nothing the system reads trusts it.
        var read = await rig.KarmaManager.GetKarmaAsync(victim);
        read.IsError.Should().BeFalse(read.Message);
        read.Result.Should().Be(0, "the victim's karma record was never written by the system");
        planted.IsError.Should().BeFalse(planted.Message);
        var viaSettings = await rig.Holons.ReadAllSettingsAsync(victim, Karma);
        viaSettings.Result.Should().BeEmpty();
        rig.Holons.ReadAllSettings(victim, Karma).Result.Should().BeEmpty();
    }

    [Fact]
    public async Task TheSystemRecordsKarmaOverAPlantedRecordAndTheVictimThenReadsTheirOwn()
    {
        var rig = CreateRig();
        var attacker = Guid.NewGuid(); var victim = Guid.NewGuid();
        (await rig.Holons.SaveHolonForCallerAsync(PlantedAt(SettingsId(victim, Karma), ("totalKarma", 999L), ("history", "[]")),
            attacker, callerIsWizard: false)).IsError.Should().BeFalse();

        var added = await rig.KarmaManager.AddKarmaAsync(victim, 5, KarmaSourceType.Game, "real");

        added.IsError.Should().BeFalse(added.Message + added.Exception);
        (await rig.KarmaManager.GetKarmaAsync(victim)).Result.Should().Be(5);
        var stored = rig.Stored(SettingsId(victim, Karma))!;
        stored.MetaData[SystemHolonWrites.EntityTypeKey].Should().Be("settings");
    }

    // 2 -----------------------------------------------------------------------------------------------------------

    [Theory]
    [InlineData(false)] [InlineData(true)]
    public async Task APlantedGlobalLeaderboardRecordIsNotReadAndGetOrCreateReclaimsTheId(bool synchronous)
    {
        var rig = CreateRig();
        const string category = "leaderboard:Karma:Daily:20261221";
        var id = SettingsId(Guid.Empty, category);
        var attacker = Guid.NewGuid();
        (await rig.Holons.SaveHolonForCallerAsync(PlantedAt(id, ("entries", "[{\"fake\":true}]")), attacker, callerIsWizard: false))
            .IsError.Should().BeFalse();
        rig.Stored(id)!.CreatedByAvatarId.Should().Be(attacker);

        var read = synchronous ? rig.Holons.ReadAllSettings(Guid.Empty, category) : await rig.Holons.ReadAllSettingsAsync(Guid.Empty, category);
        read.IsError.Should().BeFalse();
        read.Result.Should().BeEmpty("the planted content must not be returned");

        var all = synchronous ? rig.Holons.GetAllSettings(Guid.Empty, category) : await rig.Holons.GetAllSettingsAsync(Guid.Empty, category);

        all.IsError.Should().BeFalse(all.Message);
        all.Result.Should().NotContainKey("entries");
        var reclaimed = rig.Stored(id)!;
        reclaimed.MetaData.Should().NotContainKey("entries");
        reclaimed.MetaData[SystemHolonWrites.EntityTypeKey].Should().Be("settings");
        reclaimed.MetaData[SystemHolonWrites.SettingsCategoryKey].Should().Be(category);
        // and the id now belongs to the system: the next save and read work normally
        (await rig.Holons.SaveSettingAsync(Guid.Empty, category, "entries", "[]")).IsError.Should().BeFalse();
        (await rig.Holons.ReadAllSettingsAsync(Guid.Empty, category)).Result.Should().ContainKey("entries");
    }

    [Fact]
    public async Task APlantedRecordIsNotReadFromTheWriteAuthorityEither()
    {
        var rig = CreateRig();
        var attacker = Guid.NewGuid(); var victim = Guid.NewGuid();
        (await rig.Holons.SaveHolonForCallerAsync(PlantedAt(SettingsId(victim, Karma), ("totalKarma", 1L)), attacker, callerIsWizard: false))
            .IsError.Should().BeFalse();

        var fromAuthority = await rig.Holons.ReadAllSettingsFromWriteAuthorityAsync(victim, Karma);

        fromAuthority.IsError.Should().BeFalse(fromAuthority.Message);
        fromAuthority.Result.Should().BeEmpty();
    }

    [Fact]
    public async Task AMarkerForAnotherAvatarOrCategoryIsNotTrusted()
    {
        var rig = CreateRig();
        var owner = Guid.NewGuid(); var other = Guid.NewGuid();
        // A system record that was copied onto another id (for example by a restore) must not be read as that id's.
        var wrongAvatar = SystemRecord(SettingsId(owner, Karma), other, Karma);
        var wrongCategory = SystemRecord(SettingsId(owner, "stats"), owner, Karma);
        rig.Put(wrongAvatar); rig.Put(wrongCategory);

        (await rig.Holons.ReadAllSettingsAsync(owner, Karma)).Result.Should().BeEmpty();
        (await rig.Holons.ReadAllSettingsAsync(owner, "stats")).Result.Should().BeEmpty();
    }

    private static Holon SystemRecord(Guid id, Guid markedAvatar, string markedCategory) => new()
    {
        Id = id, CreatedByAvatarId = markedAvatar,
        MetaData = new Dictionary<string, object> {
            [SystemHolonWrites.EntityTypeKey] = "settings", [SystemHolonWrites.SettingsAvatarIdKey] = markedAvatar.ToString(),
            [SystemHolonWrites.SettingsCategoryKey] = markedCategory, ["totalKarma"] = 77L }
    };

    // 3 -----------------------------------------------------------------------------------------------------------

    [Fact]
    public async Task AnOrdinarySaveCannotUpdateASystemSettingsRecord_NotEvenByItsOwnAvatar()
    {
        var rig = CreateRig();
        var owner = Guid.NewGuid(); var other = Guid.NewGuid();
        (await rig.Holons.SaveSettingAsync(owner, Karma, "totalKarma", 3L)).IsError.Should().BeFalse();
        var id = SettingsId(owner, Karma);

        // another avatar: the ownership rule refuses
        var byOther = await rig.Holons.SaveHolonForCallerAsync(PlantedAt(id, ("totalKarma", 1L)), other, callerIsWizard: false);
        // the owning avatar, who is the record's creator: it is a system record, so it is refused as well
        var byOwner = await rig.Holons.SaveHolonForCallerAsync(PlantedAt(id, ("totalKarma", 1_000_000L)), owner, callerIsWizard: false);
        // and a body that fakes the marker is refused outright
        var faked = await rig.Holons.SaveHolonForCallerAsync(
            PlantedAt(id, (SystemHolonWrites.EntityTypeKey, "settings"), ("totalKarma", 1L)), owner, callerIsWizard: false);
        var delete = await rig.Holons.DeleteHolonForCallerAsync(id, owner, callerIsWizard: false, softDelete: false);

        byOther.IsError.Should().BeTrue();
        byOwner.IsError.Should().BeTrue();
        byOwner.ErrorCode.Should().Be(CallerHolonWrites.ForbiddenCode);
        faked.IsError.Should().BeTrue();
        delete.IsError.Should().BeTrue();
        (await rig.Holons.ReadAllSettingsAsync(owner, Karma)).Result["totalKarma"].Should().Be(3L);
    }

    // 4 -----------------------------------------------------------------------------------------------------------

    [Theory]
    [InlineData(false)] [InlineData(true)]
    public async Task ALegacySettingsRecordIsStillReadAndGetsTheMarkerOnItsNextWrite(bool global)
    {
        var rig = CreateRig();
        var avatar = global ? Guid.Empty : Guid.NewGuid();
        const string category = "karma";
        // exactly what the old CreateSettingsHolon wrote: created as the avatar the manager saved it as, no marker
        var legacy = new Holon { Id = SettingsId(avatar, category), CreatedByAvatarId = avatar, Name = $"settings_avatar_{avatar}_{category}" };
        legacy.MetaData["totalKarma"] = 42L;
        rig.Put(legacy);

        var read = await rig.Holons.ReadAllSettingsAsync(avatar, category);
        read.Result["totalKarma"].Should().Be(42L);
        rig.Holons.ReadAllSettings(avatar, category).Result["totalKarma"].Should().Be(42L);
        if (!global) (await rig.KarmaManager.GetKarmaAsync(avatar)).Result.Should().Be(42L);
        rig.Stored(legacy.Id)!.MetaData.Should().NotContainKey(SystemHolonWrites.EntityTypeKey);

        (await rig.Holons.SaveSettingAsync(avatar, category, "other", "x")).IsError.Should().BeFalse();

        var after = rig.Stored(legacy.Id)!;
        after.MetaData[SystemHolonWrites.EntityTypeKey].Should().Be("settings");
        after.MetaData[SystemHolonWrites.SettingsAvatarIdKey].Should().Be(avatar.ToString());
        after.MetaData["totalKarma"].Should().Be(42L);
        (await rig.Holons.ReadAllSettingsAsync(avatar, category)).Result.Should().NotContainKey(SystemHolonWrites.EntityTypeKey);
    }

    [Fact]
    public async Task ASettingsMarkerIsNotReturnedAmongTheSettings()
    {
        var rig = CreateRig();
        var avatar = Guid.NewGuid();
        (await rig.Holons.SaveSettingsAsync(avatar, "custom", new Dictionary<string, object> { ["theme"] = "dark" })).IsError.Should().BeFalse();

        var all = await rig.Holons.GetAllSettingsAsync(avatar, "custom");
        var read = await rig.Holons.ReadAllSettingsAsync(avatar, "custom");

        all.Result["theme"].Should().Be("dark");
        all.Result.Keys.Should().NotContain(new[] { SystemHolonWrites.EntityTypeKey, SystemHolonWrites.SettingsAvatarIdKey, SystemHolonWrites.SettingsCategoryKey });
        read.Result.Keys.Should().NotContain(SystemHolonWrites.EntityTypeKey);
    }

    // 5 -----------------------------------------------------------------------------------------------------------

    [Fact]
    public async Task ACallerSaveStoresDeletionFieldsEmptyForANewHolonAndKeepsStoredOnesForAnExisting()
    {
        var rig = CreateRig();
        var caller = Guid.NewGuid(); var someoneElse = Guid.NewGuid();
        var forged = new Holon { Id = Guid.NewGuid(), Name = "mine", DeletedByAvatarId = someoneElse, DeletedDate = DateTime.UtcNow };

        var created = await rig.Holons.SaveHolonForCallerAsync(forged, caller, callerIsWizard: false);

        created.IsError.Should().BeFalse(created.Message);
        rig.Stored(forged.Id)!.DeletedByAvatarId.Should().Be(Guid.Empty);
        rig.Stored(forged.Id)!.DeletedDate.Should().Be(DateTime.MinValue);

        // an update that sets them again
        var edit = new Holon { Id = forged.Id, Name = "mine2", CreatedByAvatarId = caller, DeletedByAvatarId = someoneElse, DeletedDate = DateTime.UtcNow };
        (await rig.Holons.SaveHolonForCallerAsync(edit, caller, callerIsWizard: false)).IsError.Should().BeFalse();
        rig.Stored(forged.Id)!.DeletedByAvatarId.Should().Be(Guid.Empty);
        rig.Stored(forged.Id)!.DeletedDate.Should().Be(DateTime.MinValue);

        // an owner who was soft-deleted (by the delete path) cannot undelete by saving
        var deletedAt = new DateTime(2026, 12, 1, 0, 0, 0, DateTimeKind.Utc);
        var tombstone = rig.Stored(forged.Id)!; tombstone.DeletedDate = deletedAt; tombstone.DeletedByAvatarId = caller; rig.Put(tombstone);
        var undelete = new Holon { Id = forged.Id, Name = "back", CreatedByAvatarId = caller };
        (await rig.Holons.SaveHolonForCallerAsync(undelete, caller, callerIsWizard: false)).IsError.Should().BeFalse();
        rig.Stored(forged.Id)!.DeletedDate.Should().Be(deletedAt);
        rig.Stored(forged.Id)!.DeletedByAvatarId.Should().Be(caller);
    }

    [Fact]
    public async Task ACallerSaveOfAChildAlsoLeavesDeletionFieldsToTheDeletePaths()
    {
        var rig = CreateRig();
        var caller = Guid.NewGuid();
        var parent = new Holon { Id = Guid.NewGuid(), Name = "p" };
        var child = new Holon { Id = Guid.NewGuid(), Name = "c", DeletedByAvatarId = Guid.NewGuid(), DeletedDate = DateTime.UtcNow };
        parent.Children.Add(child);

        var saved = await rig.Holons.SaveHolonForCallerAsync(parent, caller, callerIsWizard: false);

        saved.IsError.Should().BeFalse(saved.Message);
        child.DeletedDate.Should().Be(DateTime.MinValue);
        child.DeletedByAvatarId.Should().Be(Guid.Empty);
    }

    [Fact]
    public void DeletedByAvatarIsNeverSerialized()
    {
        var victim = new Avatar { Id = Guid.NewGuid(), Email = "victim@example.com", Username = "victim" };
        var holon = new Holon { Id = Guid.NewGuid(), Name = "x", DeletedByAvatarId = victim.Id, DeletedByAvatar = victim };

        var newtonsoft = JsonConvert.SerializeObject(holon);
        var stj = System.Text.Json.JsonSerializer.Serialize(holon, holon.GetType());

        foreach (var json in new[] { newtonsoft, stj })
        {
            json.Should().NotContain("victim@example.com");
            json.ToLowerInvariant().Should().NotContain("\"deletedbyavatar\"");
            json.Should().Contain(victim.Id.ToString(), "the id itself stays");
        }
    }

    [Fact]
    public void DeletedByAvatarIdDoesNotTriggerAnAvatarLoad()
    {
        var holon = new Holon { Id = Guid.NewGuid(), DeletedByAvatarId = Guid.NewGuid() };

        holon.DeletedByAvatar.Should().BeNull();
        var mapped = JsonConvert.SerializeObject(holon);
        mapped.Should().NotContain("DeletedByAvatar\"");
    }

    // Setting names are the caller's ------------------------------------------------------------------------------

    [Theory]
    [InlineData(false, "Web6ChannelBindingKey", "chat:1")] [InlineData(true, "Web6ChannelBindingKey", "chat:1")]
    [InlineData(false, "a2aRecordId", "record")] [InlineData(true, "a2aRecordId", "record")]
    [InlineData(false, "oasisEntityType", "chatSession")] [InlineData(true, "oasisEntityType", "chatSession")]
    public async Task ASettingNameCannotTurnSettingsIntoAnotherManagersRecord(bool synchronous, string name, string value)
    {
        var rig = CreateRig();
        var avatar = Guid.NewGuid();
        var settings = new Dictionary<string, object> { [name] = value };

        // The conditional save needs a transactional store; it is covered against SQLite in SettingsRecordReclaimTests.
        var results = new[]
        {
            synchronous ? rig.Holons.SaveSetting(avatar, "subscription", name, value)
                : await rig.Holons.SaveSettingAsync(avatar, "subscription", name, value),
            synchronous ? rig.Holons.SaveSettings(avatar, "subscription", settings)
                : await rig.Holons.SaveSettingsAsync(avatar, "subscription", settings)
        };

        foreach (var saved in results)
        {
            saved.IsError.Should().BeTrue();
            saved.ErrorCode.Should().Be("SYSTEM_HOLON_WRITE_DENIED");
        }
        rig.Store.Values.Should().NotContain(json => json.Contains(value));
    }
}
