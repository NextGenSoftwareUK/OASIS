using FluentAssertions;
using Microsoft.Data.Sqlite;
using NextGenSoftware.OASIS.API.Core.Enums;
using NextGenSoftware.OASIS.API.Core.Holons;
using NextGenSoftware.OASIS.API.Core.Interfaces;
using NextGenSoftware.OASIS.API.Core.Managers;
using NextGenSoftware.OASIS.API.Core.Objects;
using NextGenSoftware.OASIS.API.DNA;
using Xunit;

namespace NextGenSoftware.OASIS.API.Providers.SQLLiteDBOASIS.IntegrationTests;

public partial class SQLLiteDBOASISIntegrationTests
{
    private async Task<(SQLLiteDBOASIS Provider, AvatarManager Manager)> LegacySqliteManager()
    {
        var provider = new SQLLiteDBOASIS(TestConnectionString);
        (await provider.ActivateProviderAsync()).IsError.Should().BeFalse();
        var dna = new OASISDNA { OASIS = new NextGenSoftware.OASIS.API.DNA.OASIS { HyperDriveMode = HyperDriveModes.Legacy,
            StorageProviders = new StorageProviderSettings { LogSwitchingProviders = false, ProviderMethodCallTimeOutSeconds = 30 } } };
        var providers = ProviderManager.Instance;
        providers.OASISDNA = dna;
        providers.IsAutoFailOverEnabled = false;
        providers.IsAutoLoadBalanceEnabled = false;
        providers.IsAutoReplicationEnabled = false;
        providers.RegisterProvider(provider);
        providers.SetAndActivateCurrentStorageProvider(provider);
        return (provider, new AvatarManager(provider, dna));
    }

    private void OwnedSql(string sql)
    {
        using var connection = new SqliteConnection(TestConnectionString);
        connection.Open();
        using var command = connection.CreateCommand();
        command.CommandText = sql;
        command.ExecuteNonQuery();
    }

    private static async Task<AvatarDetail> StoredDetail(SQLLiteDBOASIS provider, string name, bool withKey)
    {
        var id = Guid.NewGuid();
        var detail = new AvatarDetail { Id = id, Username = name, Email = name + "@example.invalid" };
        if (withKey) detail.Inventory = new List<IInventoryItem> { new InventoryItem { Id = Guid.NewGuid(), Name = "key", Quantity = 1 } };
        var saved = await provider.SaveAvatarDetailAsync(detail);
        saved.IsError.Should().BeFalse(saved.Message);
        return detail;
    }

    private static async Task<IList<IInventoryItem>> Inventory(SQLLiteDBOASIS provider, Guid id)
    {
        var loaded = await provider.LoadAvatarDetailAsync(id);
        loaded.IsError.Should().BeFalse(loaded.Message);
        return loaded.Result.Inventory ?? new List<IInventoryItem>();
    }

    [Fact]
    public async Task AnItemStaysWithTheSenderWhenTheReceiverCannotBeLoaded()
    {
        var (provider, manager) = await LegacySqliteManager();
        var sender = await StoredDetail(provider, "sender1", true);

        var sent = await manager.SendItemToAvatarAsync(sender.Id, Guid.NewGuid().ToString(), "key");

        sent.IsError.Should().BeTrue();
        (await Inventory(provider, sender.Id)).Should().ContainSingle(item => item.Name == "key");
        ProviderManager.Instance.UnRegisterProvider(provider);
        provider.Dispose();
    }

    [Fact]
    public async Task AnItemReturnsToTheSenderWhenTheReceiverCannotBeSaved()
    {
        var (provider, manager) = await LegacySqliteManager();
        var sender = await StoredDetail(provider, "sender2", true);
        var receiver = await StoredDetail(provider, "receiver2", false);
        OwnedSql($"CREATE TRIGGER owned_receiver_fault BEFORE UPDATE ON AvatarDetail WHEN lower(NEW.Id)='{receiver.Id}' BEGIN SELECT RAISE(ABORT,'owned receiver fault'); END");

        var sent = await manager.SendItemToAvatarAsync(sender.Id, receiver.Id.ToString(), "key");

        sent.IsError.Should().BeTrue();
        sent.Message.Should().Contain("returned to the sender");
        (await Inventory(provider, sender.Id)).Should().ContainSingle(item => item.Name == "key");
        (await Inventory(provider, receiver.Id)).Should().BeEmpty();
        ProviderManager.Instance.UnRegisterProvider(provider);
        provider.Dispose();
    }

    [Fact]
    public async Task KarmaNeverReplacesADetailThatCannotBeRead()
    {
        var (provider, manager) = await LegacySqliteManager();
        var detail = await StoredDetail(provider, "karma1", true);
        OwnedSql($"UPDATE AvatarDetail SET DimensionLevelIdsJson='unreadable' WHERE lower(Id)='{detail.Id}'");

        var record = await manager.AddKarmaToAvatarAsync(detail.Id, KarmaTypePositive.BeAHero, KarmaSourceType.Other, "owned", "unreadable");

        record.Should().BeNull();
        OwnedSql($"UPDATE AvatarDetail SET DimensionLevelIdsJson='{{}}' WHERE lower(Id)='{detail.Id}'");
        (await Inventory(provider, detail.Id)).Should().ContainSingle(item => item.Name == "key");
        ProviderManager.Instance.UnRegisterProvider(provider);
        provider.Dispose();
    }

    [Fact]
    public async Task KarmaCreatesADetailThatIsReallyMissing()
    {
        var (provider, manager) = await LegacySqliteManager();
        var id = Guid.NewGuid();

        var record = await manager.AddKarmaToAvatarAsync(id, KarmaTypePositive.BeAHero, KarmaSourceType.Other, "owned", "missing");

        record.Should().NotBeNull();
        (await provider.LoadAvatarDetailAsync(id)).Result.Should().NotBeNull();
        ProviderManager.Instance.UnRegisterProvider(provider);
        provider.Dispose();
    }
}
