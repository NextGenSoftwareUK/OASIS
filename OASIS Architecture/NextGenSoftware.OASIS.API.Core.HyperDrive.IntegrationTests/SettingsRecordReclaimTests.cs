using FluentAssertions;
using NextGenSoftware.OASIS.API.Core.Enums;
using NextGenSoftware.OASIS.API.Core.Helpers;
using NextGenSoftware.OASIS.API.Core.Holons;
using NextGenSoftware.OASIS.API.Core.Interfaces;
using NextGenSoftware.OASIS.API.Core.Managers;
using NextGenSoftware.OASIS.API.DNA;
using NextGenSoftware.OASIS.API.Providers.SQLLiteDBOASIS;
using NextGenSoftware.OASIS.Common;
using Xunit;

namespace NextGenSoftware.OASIS.API.Core.HyperDrive.IntegrationTests;

/// <summary>Settings records sit at ids anyone can compute. The system takes such an id back even when the holon planted
/// there carries permissions of its own, and no caller gets the same right. Real SQLite database.</summary>
public sealed class SettingsRecordReclaimTests
{
    private const string Category = "karma";

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public Task TheSystemTakesBackASettingsIdPlantedWithItsOwnPermissions(bool conditional) => WithStoreAsync(async (holons, provider) =>
    {
        var owner = Guid.NewGuid();
        var planter = Guid.NewGuid();
        Guid id = SettingsId(owner, Category);
        var planted = new Holon { Id = id, Name = "planted", CreatedByAvatarId = planter };
        planted.MetaData[HolonPermissions.MetadataKey] = Only(planter);

        var created = await CallerSaveAsync(holons, planted, planter);
        created.IsError.Should().BeFalse("a caller can create an ordinary holon at any unused id: " + created.Message);

        var saved = await SettingsSaveAsync(holons, owner, conditional, new() { ["points"] = 5 });

        saved.IsError.Should().BeFalse(saved.Message);
        var stored = (await provider.LoadHolonAsync(id)).Result;
        stored.MetaData.Should().ContainKey("points");
        stored.MetaData.Should().NotContainKey(HolonPermissions.MetadataKey);
    });

    /// <summary>Plant at the id anyone can work out, keep it with permissions, then delete it.</summary>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public Task PlantingAndDeletingAtTheOldIdStopsNothing(bool conditional) => WithStoreAsync(async (holons, provider) =>
    {
        var owner = Guid.NewGuid();
        var planter = Guid.NewGuid();
        var planted = new Holon { Id = UnkeyedSettingsId(owner, Category), Name = "planted", CreatedByAvatarId = planter };
        planted.MetaData[HolonPermissions.MetadataKey] = Only(planter);
        planted.MetaData["points"] = 1000;
        (await CallerSaveAsync(holons, planted, planter)).IsError.Should().BeFalse();
        var deleted = await holons.DeleteHolonAsync(planted.Id, planter, softDelete: true);
        deleted.IsError.Should().BeFalse(deleted.Message);

        var saved = await SettingsSaveAsync(holons, owner, conditional, new() { ["points"] = 5 });

        saved.IsError.Should().BeFalse(saved.Message);
        (await PointsAsync(holons, owner)).Should().Be("5");
    });

    [Fact]
    public Task ARecordSomeoneElsePutAtTheOldIdIsNotCarriedOver() => WithStoreAsync(async (holons, provider) =>
    {
        var owner = Guid.NewGuid();
        var planter = Guid.NewGuid();
        var planted = new Holon { Id = UnkeyedSettingsId(owner, Category), Name = "planted", CreatedByAvatarId = planter };
        planted.MetaData["points"] = 1000;
        (await CallerSaveAsync(holons, planted, planter)).IsError.Should().BeFalse();

        (await holons.ReadAllSettingsAsync(owner, Category)).Result.Should().BeEmpty();
    });

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public Task TheOwnersRecordFromTheOldIdIsCarriedOverAndLeftInPlace(bool readFirst) => WithStoreAsync(async (holons, provider) =>
    {
        var owner = Guid.NewGuid();
        var old = new Holon { Id = UnkeyedSettingsId(owner, Category), Name = "old", CreatedByAvatarId = owner };
        old.MetaData["points"] = 7;
        (await CallerSaveAsync(holons, old, owner)).IsError.Should().BeFalse();

        if (readFirst)
            (await PointsAsync(holons, owner)).Should().Be("7");
        else
            (await SettingsSaveAsync(holons, owner, false, new() { ["badge"] = "gold" })).IsError.Should().BeFalse();

        (await PointsAsync(holons, owner)).Should().Be("7");
        (await provider.LoadHolonAsync(SettingsId(owner, Category))).Result.MetaData.Should().ContainKey("points");
        var left = (await provider.LoadHolonAsync(old.Id)).Result;
        left.Name.Should().Be("old");
        left.MetaData.Should().NotContainKey("badge");
    });

    [Fact]
    public Task TheKeyCheckShowsAnotherKeyOrAMissingOne() => WithStoreAsync(async (holons, provider) =>
    {
        (await holons.EnsureRecordIdKeyAsync()).Result.Should().BeTrue();
        (await holons.EnsureRecordIdKeyAsync()).Result.Should().BeTrue("the same key is recognised");

        holons.OASISDNA.OASIS.Security.RecordIdKey = "";
        var missing = await holons.EnsureRecordIdKeyAsync();
        holons.OASISDNA.OASIS.Security.RecordIdKey.Should().BeEmpty("a new key must not replace a lost one");
        missing.Message.Should().Contain("lost");

        holons.OASISDNA.OASIS.Security.RecordIdKey = "another-servers-key";
        var other = await holons.EnsureRecordIdKeyAsync();
        other.Result.Should().BeFalse();
        other.Message.Should().Contain("different").And.NotContain("another-servers-key").And.NotContain(Key);
    });

    private static async Task<string?> PointsAsync(HolonManager holons, Guid owner)
    {
        var read = await holons.ReadAllSettingsAsync(owner, Category);
        read.IsError.Should().BeFalse(read.Message);
        return read.Result.TryGetValue("points", out var points) ? points?.ToString() : null;
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public Task AnOwnersOwnUnmarkedRecordStaysTheirs(bool conditional) => WithStoreAsync(async (holons, provider) =>
    {
        var owner = Guid.NewGuid();
        var own = new Holon { Id = SettingsId(owner, Category), Name = "own", CreatedByAvatarId = owner };
        own.MetaData[HolonPermissions.MetadataKey] = Only(owner);
        (await CallerSaveAsync(holons, own, owner)).IsError.Should().BeFalse();

        var saved = await SettingsSaveAsync(holons, owner, conditional, new() { ["points"] = 5 });

        saved.IsError.Should().BeFalse(saved.Message);
        (await provider.LoadHolonAsync(own.Id)).Result.MetaData.Should().ContainKey("points");
    });

    [Fact]
    public Task TakingAnIdBackCannotHandOutPermissions() => WithStoreAsync(async (holons, provider) =>
    {
        var owner = Guid.NewGuid();
        var planter = Guid.NewGuid();
        var planted = new Holon { Id = SettingsId(owner, Category), Name = "planted", CreatedByAvatarId = planter };
        planted.MetaData[HolonPermissions.MetadataKey] = Only(planter);
        (await CallerSaveAsync(holons, planted, planter)).IsError.Should().BeFalse();

        var saved = await SettingsSaveAsync(holons, owner, true,
            new() { ["points"] = 5, [HolonPermissions.MetadataKey] = Only(owner) });

        saved.IsError.Should().BeTrue();
        (await provider.LoadHolonAsync(planted.Id)).Result.MetaData[HolonPermissions.MetadataKey].ToString().Should().Be(Only(planter));
    });

    [Fact]
    public Task ACallerCannotWriteASettingsRecord() => WithStoreAsync(async (holons, provider) =>
    {
        var caller = Guid.NewGuid();
        var fake = new Holon { Id = SettingsId(Guid.NewGuid(), Category), CreatedByAvatarId = caller };
        fake.MetaData["oasisEntityType"] = "settings";

        var saved = await CallerSaveAsync(holons, fake, caller);

        saved.IsError.Should().BeTrue();
        (await provider.LoadHolonAsync(fake.Id)).Result.Should().BeNull();
    });

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public Task ACallerCannotChangePermissionsTheyDoNotManage(bool claimsToBeSettings) => WithStoreAsync(async (holons, provider) =>
    {
        var owner = Guid.NewGuid();
        var caller = Guid.NewGuid();
        var record = new Holon { Id = Guid.NewGuid(), Name = "mine", CreatedByAvatarId = owner };
        record.MetaData[HolonPermissions.MetadataKey] = Only(owner);
        (await CallerSaveAsync(holons, record, owner)).IsError.Should().BeFalse();

        var edit = (await provider.LoadHolonAsync(record.Id)).Result;
        edit.MetaData[HolonPermissions.MetadataKey] = Only(caller);
        if (claimsToBeSettings)
            edit.MetaData["oasisEntityType"] = "settings";

        var saved = await holons.SaveOwnedHolonAsync(edit, caller, new CosmicWriteOptions(Guid.NewGuid()));

        saved.IsError.Should().BeTrue();
        (await provider.LoadHolonAsync(record.Id)).Result.MetaData[HolonPermissions.MetadataKey].ToString().Should().Be(Only(owner));
    });

    private static async Task<OASISResult<bool>> SettingsSaveAsync(HolonManager holons, Guid owner, bool conditional,
        Dictionary<string, object> settings)
        => conditional
            ? await holons.SaveSettingsConditionallyAsync(owner, Category, _ => new OASISResult<Dictionary<string, object>>(settings))
            : await holons.SaveSettingsAsync(owner, Category, settings);

    // The save the public write endpoints use: it checks what the actor may do.
    private static Task<OASISResult<IHolon>> CallerSaveAsync(HolonManager holons, Holon holon, Guid actor)
        => holons.SaveOwnedHolonAsync(holon, actor,
            new CosmicWriteOptions(Guid.NewGuid(), new Dictionary<Guid, Guid?> { [holon.Id] = null }));

    private static string Only(Guid avatar) => HolonPermissionSet.Empty
        .With(b => b.SetGrant(HolonPermissionSet.Key(avatar), HolonPermission.All)).Encode().Result;

    private const string Key = "settings-reclaim-test-record-id-key";

    // Where the record is kept now, and where it was kept before: the old id anyone can still work out.
    private static Guid SettingsId(Guid avatarId, string category)
        => KeyedRecordId.Derive(Key, KeyedRecordId.SettingsPurpose, $"settings:{avatarId:D}:{category}");

    private static Guid UnkeyedSettingsId(Guid avatarId, string category)
    {
        using var md5 = System.Security.Cryptography.MD5.Create();
        return new Guid(md5.ComputeHash(System.Text.Encoding.UTF8.GetBytes($"settings:{avatarId}:{category}")));
    }

    private static async Task WithStoreAsync(Func<HolonManager, SQLLiteDBOASIS, Task> verify)
    {
        var folder = Directory.CreateTempSubdirectory("oasis-settings-reclaim-");
        SQLLiteDBOASIS? provider = null;
        try
        {
            provider = new SQLLiteDBOASIS($"Data Source={Path.Combine(folder.FullName, "holons.db")};Pooling=False");
            var activated = await provider.ActivateProviderAsync();
            activated.IsError.Should().BeFalse(activated.Message);
            var dna = new OASISDNA { OASIS = new NextGenSoftware.OASIS.API.DNA.OASIS
            {
                HyperDriveMode = HyperDriveModes.V2,
                StorageProviders = new StorageProviderSettings { LogSwitchingProviders = false },
                Security = new SecuritySettings { RecordIdKey = Key }
            } };
            var runtime = new ProviderManager(null, dna) { IsAutoFailOverEnabled = false, IsAutoLoadBalanceEnabled = false, IsAutoReplicationEnabled = false };
            runtime.RegisterProvider(provider);
            runtime.SetAndActivateCurrentStorageProvider(provider).IsError.Should().BeFalse();
            await verify(new HolonManager(provider, dna, runtime), provider);
            await provider.DeActivateProviderAsync();
        }
        finally
        {
            (provider as IDisposable)?.Dispose();
            folder.Delete(recursive: true);
        }
    }
}
