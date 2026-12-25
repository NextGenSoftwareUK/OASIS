using FluentAssertions;
using NextGenSoftware.OASIS.API.Core.Enums;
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

    private static Guid SettingsId(Guid avatarId, string category)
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
                StorageProviders = new StorageProviderSettings { LogSwitchingProviders = false }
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

    [Theory]
    [InlineData(true, "Web6ChannelBindingKey")]
    [InlineData(false, "Web6ChannelBindingKey")]
    [InlineData(true, "a2aRecordId")]
    [InlineData(false, "a2aRecordId")]
    public Task ASettingNameCannotTurnSettingsIntoAnotherManagersRecord(bool conditional, string name) => WithStoreAsync(async (holons, provider) =>
    {
        var owner = Guid.NewGuid();

        var saved = await SettingsSaveAsync(holons, owner, conditional, new() { [name] = "planted" });

        saved.IsError.Should().BeTrue();
        saved.ErrorCode.Should().Be("SYSTEM_HOLON_WRITE_DENIED");
        (await provider.LoadHolonAsync(SettingsId(owner, Category))).Result?.MetaData.Should().NotContainKey(name);
    });
}
