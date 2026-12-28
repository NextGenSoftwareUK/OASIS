using System;
using System.IO;
using System.Threading.Tasks;
using NextGenSoftware.OASIS.API.Core.Enums;
using NextGenSoftware.OASIS.API.Core.Holons;
using NextGenSoftware.OASIS.API.Core.Managers;
using NextGenSoftware.OASIS.API.DNA;

namespace NextGenSoftware.OASIS.OASISBootLoader.IntegrationTests;

/// <summary>A node on someone's own machine starts with only its local store reachable and saves to it. Runs on its own:
/// the boot loader is process-wide.</summary>
public sealed class OfflineNodeStartTests
{
    [Fact]
    [Trait("Category", "OfflineStart")]
    public async Task AnOfflineNodeStartsOnItsLocalStoreAndSaves()
    {
        var folder = new DirectoryInfo(AppContext.BaseDirectory);
        const string template = "OASIS Architecture/NextGenSoftware.OASIS.API.DNA/Default/OASIS_DNA.json";
        while (folder != null && !File.Exists(Path.Combine(folder.FullName, template))) folder = folder.Parent;
        Assert.NotNull(folder);
        var loaded = await OASISDNAManager.LoadDNAAsync(Path.Combine(folder!.FullName, template));
        Assert.False(loaded.IsError, loaded.Message);
        var dna = loaded.Result;
        var storage = dna.OASIS.StorageProviders;
        storage.AutoFailOverProviders = "MongoDBOASIS, SQLLiteDBOASIS";
        storage.AutoReplicationProviders = "SQLLiteDBOASIS";
        storage.AutoLoadBalanceProviders = "SQLLiteDBOASIS";
        // Nothing listens here: the server store is out of reach.
        storage.MongoDBOASIS.ConnectionString = "mongodb://127.0.0.1:1/?serverSelectionTimeoutMS=2000";
        var sqlite = Path.Combine(Directory.CreateTempSubdirectory("offline-").FullName, "local.db");
        storage.SQLLiteDBOASIS.ConnectionString = $"Data Source={sqlite};Pooling=False";

        await OASISBootLoader.BootOASISAsync(dna);
        var started = await OASISBootLoader.GetAndActivateDefaultStorageProviderAsync();
        Assert.NotNull(ProviderManager.Instance.CurrentStorageProvider);
        Assert.Equal(ProviderType.SQLLiteDBOASIS, ProviderManager.Instance.CurrentStorageProviderType.Value);

        var holons = new HolonManager(ProviderManager.Instance.CurrentStorageProvider);
        var saved = await holons.SaveHolonAsync(new Holon { Name = "made offline" }, Guid.NewGuid());
        Assert.False(saved.IsError, saved.Message);
        var back = await holons.LoadHolonAsync(saved.Result.Id);
        Assert.False(back.IsError, back.Message);
        Assert.Equal("made offline", back.Result.Name);
    }
}
