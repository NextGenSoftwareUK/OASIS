using System.Reflection;
using NextGenSoftware.OASIS.API.Core.Enums;
using NextGenSoftware.OASIS.API.Core.Interfaces;
using NextGenSoftware.OASIS.API.Core.Managers;
using NextGenSoftware.OASIS.API.DNA;
using NextGenSoftware.OASIS.API.Providers.LocalFileOASIS;
using NextGenSoftware.OASIS.API.Providers.MongoDBOASIS;
using NextGenSoftware.OASIS.API.Providers.SQLLiteDBOASIS;

namespace NextGenSoftware.OASIS.API.ONODE.Core.IntegrationTests;

/// <summary>A deleted clan is gone from load by id, load by name and lists, on each real provider.</summary>
public sealed class ClanDeleteTests
{
    [Theory]
    [InlineData("LocalFile", HyperDriveModes.Legacy)]
    [InlineData("LocalFile", HyperDriveModes.V2)]
    [InlineData("SQLite", HyperDriveModes.Legacy)]
    [InlineData("SQLite", HyperDriveModes.V2)]
    [InlineData("MongoDB", HyperDriveModes.Legacy)]
    [InlineData("MongoDB", HyperDriveModes.V2)]
    public async Task ADeletedClanIsGone(string providerName, string mode)
    {
        string folder = Directory.CreateTempSubdirectory("oasis-clan-delete-").FullName;
        var dna = new OASISDNA();
        dna.OASIS.HyperDriveMode = mode;
        dna.OASIS.StorageProviders = new StorageProviderSettings { ProviderMethodCallTimeOutSeconds = 30 };
        dna.OASIS.Security ??= new SecuritySettings();
        try
        {
            IOASISStorageProvider store = providerName switch
            {
                "LocalFile" => new LocalFileOASIS(storageDirectory: folder),
                "SQLite" => new SQLLiteDBOASIS("Data Source=" + Path.Combine(folder, "clans.db")),
                _ => new MongoDBOASIS(
                    Environment.GetEnvironmentVariable("MONGO_REPLICA_TEST_URI") is { Length: > 0 } uri ? uri
                        : throw new InvalidOperationException("MONGO_REPLICA_TEST_URI is required (a disposable local mongod)."),
                    "OASISAPI_DEV", dna)
            };
            var activated = await store.ActivateProviderAsync();
            Assert.False(activated.IsError, activated.Message);

            var providers = ProviderManager.Instance;
            providers.OASISDNA = dna;
            providers.IsAutoFailOverEnabled = providers.IsAutoReplicationEnabled = providers.IsAutoLoadBalanceEnabled = false;
            providers.UnRegisterProvider(store.ProviderType.Value);
            Assert.True(providers.RegisterProvider(store));
            Assert.False(providers.SetAndActivateCurrentStorageProvider(store).IsError);
            typeof(AvatarManager).GetField("_instance", BindingFlags.NonPublic | BindingFlags.Static)!.SetValue(null, null);
            typeof(ClanManager).GetField("_instance", BindingFlags.NonPublic | BindingFlags.Static)!.SetValue(null, null);

            var clans = ClanManager.Instance;
            var owner = Guid.NewGuid();
            var unknown = await new HolonManager(null, dna, providers).DeleteHolonAsync(Guid.NewGuid(), owner);
            Assert.True(unknown.IsError, "deleting a record that does not exist must report an error");
            string name = "Clan " + Guid.NewGuid().ToString("N");
            var created = await clans.CreateClanAsync(owner, name, "d", actingAvatarId: owner);
            Assert.False(created.IsError, created.Message);
            Guid id = created.Result.Id;
            Assert.NotNull((await clans.LoadClanAsync(id)).Result);

            var deleted = await clans.DeleteClanAsync(id, actingAvatarId: owner);
            Assert.False(deleted.IsError, deleted.Message);

            var gone = await clans.LoadClanAsync(id);
            Assert.Null(gone.Result);
            Assert.Equal(NextGenSoftware.OASIS.Common.OASISResultErrorCodes.RecordNotFound, gone.ErrorCode);
            Assert.Null((await clans.LoadClanByNameAsync(name)).Result);
            var listed = await clans.ListClansAsync(owner);
            Assert.False(listed.IsError, listed.Message);
            Assert.DoesNotContain(listed.Result, c => c.Id == id);
            Assert.True((await clans.GetClanMembersAsync(id)).IsError);
            Assert.True((await clans.DeleteClanAsync(id, actingAvatarId: owner)).IsError);
        }
        finally
        {
            try { Directory.Delete(folder, true); } catch (IOException) { /* SQLite may still hold the file */ }
        }
    }
}
